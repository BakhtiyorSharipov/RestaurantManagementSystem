#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply, [string]$RestoreFolder, [string]$ReceiptHash, [ValidateSet('C','D')][string]$DriveLetter='D',
    [ValidateSet('Resume','Remove')][string]$Recovery, [switch]$Wizard, [switch]$NativeTasks, [ValidatePattern('\A[A-F0-9]{64}\z')][string]$SchedulePin, [switch]$SkipNightly, [switch]$SkipImages)
$ErrorActionPreference = 'Stop'
$sourceRoot = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\windows-kit.ps1"
. "$PSScriptRoot\restaurant-tasks.ps1"
. "$PSScriptRoot\production-release.ps1"
. "$PSScriptRoot\environment.ps1"
$config = Get-RmsEnvironment Production
$disk = $DriveLetter.ToUpperInvariant() + ':\'
$destination = $disk + 'RMS'

function Test-DownloadRetry([string]$Message) {
    if ($Message -match 'unauthorized|forbidden|denied|manifest unknown|not found|digest mismatch|x509|toomanyrequests|rate limit') { return $false }
    return $Message -match 'connection reset|unexpected EOF|i/o timeout|TLS handshake timeout|temporary failure in name resolution|context deadline exceeded|\b(500|502|503|504)\b'
}

function Invoke-SetupDocker {
    # Windows PowerShell treats redirected Compose progress as errors under Stop.
    # Consume both streams privately and use the actual exit code.
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = (Get-Command docker.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    $info.WorkingDirectory = $sourceRoot
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.RedirectStandardInput = $true
    $info.Arguments = ($args | ForEach-Object {
        if ($_ -match '"|[\r\n]') { throw 'Unexpected Docker argument.' }
        '"' + $_ + '"'
    }) -join ' '
    $download = $args[0] -eq 'pull' -or (($args -join ' ') -like 'buildx imagetools inspect *')
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        $process = [Diagnostics.Process]::Start($info)
        try {
            if ($args[-1] -ceq '--seed-owner') {
                $process.StandardInput.WriteLine($OwnerPassword)
            }
            $process.StandardInput.Close()
            $stdout = $process.StandardOutput.ReadToEndAsync()
            $stderr = $process.StandardError.ReadToEndAsync()
            $timeout = if ($args[0] -eq 'pull') { 1800000 } else { 300000 }
            if (!$process.WaitForExit($timeout)) {
                $process.Kill()
                throw "Docker $($args[0]) timed out. Inspect Docker for unfinished work."
            }
            if ($process.ExitCode) {
                if ($download -and $attempt -lt 3 -and (Test-DownloadRetry $stderr.GetAwaiter().GetResult())) {
                    Write-Host "RMS-CHECK:retry-$attempt"
                    Start-Sleep -Seconds (5 * $attempt)
                    continue
                }
                throw "Docker $($args[0]) $($args[1]) failed (exit $($process.ExitCode)). Check Docker Desktop, image access and local logs."
            }
            $output = $stdout.GetAwaiter().GetResult().Trim()
            if ($output) { return $output -split '\r?\n' }
            return
        } finally { $process.Dispose() }
    }
}

function Assert-NewServer {
    Write-Host 'RMS-CHECK:local'
    if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Use Windows PowerShell 5.1 (powershell.exe).' }
    foreach ($path in 'C:\RMS','C:\RMS-Backups','C:\RMS-Logs','D:\RMS','D:\RMS-Backups','D:\RMS-Logs',"$sourceRoot\.env","$sourceRoot\.env.staging") {
        if (Test-Path -LiteralPath $path) { throw "Existing installation or data at $path. Use the update workflow." }
    }
    foreach ($drive in @('C:\',$disk) | Select-Object -Unique) {
        $info = [IO.DriveInfo]::new($drive)
        if (!$info.IsReady -or $info.AvailableFreeSpace -lt 10GB -or $info.DriveType -ne 'Fixed' -or
            ($drive -eq $disk -and $info.DriveFormat -ne 'NTFS')) { throw "Check local drive $drive and 10 GiB minimum free space." }
    }
    foreach ($file in Get-KitFiles $sourceRoot) {
        if (!(Test-Path -LiteralPath "$sourceRoot\$file" -PathType Leaf)) { throw "Missing kit file $file." }
    }
    if (Get-ScheduledTask -TaskPath '\' | Where-Object { $_.TaskName -like 'RMS-*' }) { throw 'Existing RMS scheduled task.' }
    if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains 8080) {
        throw 'TCP port 8080 already in use.'
    }
    $keys = [regex]::Matches([IO.File]::ReadAllText("$sourceRoot\docker-compose.yml"),'\$\{(\w+)\}')
    foreach ($key in $keys) {
        if (Test-Path -LiteralPath "Env:$($key.Groups[1].Value)") { throw 'Remove inherited Compose variable overrides before setup.' }
    }
    if ($env:DOCKER_HOST -or $env:DOCKER_CONTEXT -or (Get-ChildItem Env:COMPOSE_*)) { throw 'Use a clean local Docker session.' }
    Write-Host 'RMS-CHECK:cli'
    $null = Get-Command docker.exe -CommandType Application -ErrorAction Stop
    Write-Host 'RMS-CHECK:context'
    $endpoint = Invoke-SetupDocker context inspect --format '{{.Endpoints.docker.Host}}'
    Write-Host 'RMS-CHECK:engine'
    if ($endpoint -cnotmatch '\Anpipe:////\./pipe/(docker_engine|dockerDesktopLinuxEngine)\z' -or
        (Invoke-SetupDocker version --format '{{.Server.Os}}/{{.Server.Arch}}') -cne 'linux/amd64') {
        throw 'Use local Docker Desktop with Linux x64 containers.'
    }
    Write-Host 'RMS-CHECK:compose'
    if ((Invoke-SetupDocker compose version --short) -notmatch '^v?(\d+)\.(\d+)' -or
        [version]"$($Matches[1]).$($Matches[2])" -lt [version]'2.20') { throw 'Use Docker Compose 2.20 or newer.' }
    Write-Host 'RMS-CHECK:buildx'
    Invoke-SetupDocker buildx version | Out-Null
    Write-Host 'RMS-CHECK:inventory'
    Assert-EmptyDocker
}

function Assert-EmptyDocker {
    if ((Invoke-SetupDocker ps -a --format '{{.Names}}') -match '^rms-' -or
        (Invoke-SetupDocker volume ls -q) -match '^(restaurantmanagementsystem_|rms-)' -or
        (Invoke-SetupDocker network ls --format '{{.Name}}') -match '^restaurantmanagementsystem_' -or
        (Invoke-SetupDocker image ls --format '{{.Repository}}') -match '^rms-(api|client)$') {
        throw 'Existing restaurant Docker resources detected. Setup will not replace them.'
    }
}

function New-RestaurantSecret {
    $bytes = New-Object byte[] 32
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [BitConverter]::ToString($bytes).Replace('-','')
}

function Read-AdminPassword {
    if ($Wizard) {
        $secret = [Console]::ReadLine()
        if (!$secret -or $secret -cnotmatch '\A[A-Za-z0-9._!@%+-]{14,64}\z') { throw 'Invalid owner password.' }
        return $secret
    }
    $first = Read-Host 'New admin password (14-64 characters, letters, digits or ._!@%+-)' -AsSecureString
    $second = Read-Host 'Repeat admin password' -AsSecureString
    try {
        $password = [Net.NetworkCredential]::new('admin',$first).Password
        if ($password -cnotmatch '\A[A-Za-z0-9._!@%+-]{14,64}\z' -or
            $password -cne [Net.NetworkCredential]::new('admin',$second).Password) {
            throw 'Passwords must match and use the permitted length and characters.'
        }
        return $password
    } finally { $first.Dispose(); $second.Dispose() }
}

function New-PrivateDirectory([string]$Path) {
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    $acl.SetAccessRuleProtection($true,$false)
    foreach ($sid in [Security.Principal.WindowsIdentity]::GetCurrent().User,
        [Security.Principal.SecurityIdentifier]::new('S-1-5-18'),
        [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')) {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
            $sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    }
    if (Test-Path -LiteralPath $Path) { throw "Directory already exists: $Path" }
    [void][IO.Directory]::CreateDirectory($Path,$acl)
    if (!(Get-Acl -LiteralPath $Path).AreAccessRulesProtected) { throw "Check permissions on $Path." }
}


function Test-PortableSource([string]$Folder,[string]$Digest) {
    if ($Folder -cnotmatch '\A[A-Za-z]:\\' -or $Folder -match '[\r\n"]' -or
        [IO.Path]::GetFullPath($Folder) -cne $Folder -or $Digest -cnotmatch '\A[A-F0-9]{64}\z') {
        throw 'Select a local backup receipt.'
    }
    $parent = [IO.DirectoryInfo]::new($Folder)
    while ($parent) { Assert-RmsDirectory $parent.FullName; $parent = $parent.Parent }
    if ((Read-PortableBackup $Folder) -cne $Digest) { throw 'Selected backup changed.' }
    $names = Get-Content -LiteralPath "$Folder\images.txt" | ForEach-Object { ($_.Trim() -split '\s+')[0] }
    foreach ($name in 'rms-db','rms-api','rms-client') {
        if ($names -cnotcontains $name) { throw 'Missing Production metadata.' }
    }
}

function Restore-NewRestaurant([string[]]$Compose,$Release) {
    Write-Host 'RMS-CHECK:restore'
    Test-PortableSource $RestoreFolder $ReceiptHash
    $receiptBytes = [IO.File]::ReadAllBytes("$RestoreFolder\rms-backup.json")
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        if ([BitConverter]::ToString($sha.ComputeHash($receiptBytes)).Replace('-','') -cne $ReceiptHash) {
            throw 'Backup receipt changed during restore.'
        }
    } finally { $sha.Dispose() }
    $receipt = [Text.Encoding]::UTF8.GetString($receiptBytes).TrimStart([char]0xFEFF) | ConvertFrom-Json
    # Let Compose create and label the new uploads volume without starting the API.
    Invoke-SetupDocker @Compose run --rm --no-deps -T --pull never --entrypoint /bin/true api | Out-Null
    $volume = 'restaurantmanagementsystem_restaurant_uploads'
    if ((Invoke-SetupDocker volume ls -q) -cnotcontains $volume) { throw 'Missing uploads volume.' }
    $helper = Invoke-SetupDocker create --network none --mount "type=volume,source=$volume,target=/restore" alpine:3.21 sleep 3600
    if ($helper -cnotmatch '\A[a-f0-9]{64}\z') { throw 'Invalid restore helper.' }
    try {
        Invoke-SetupDocker start $helper | Out-Null
        Invoke-SetupDocker cp "$RestoreFolder\uploads.tar.gz" "$helper`:/tmp/files.tgz"
        $hash = Invoke-SetupDocker exec $helper sha256sum /tmp/files.tgz
        if (($hash -split ' ')[0] -ne $receipt.hashes.'uploads.tar.gz') { throw 'Archive transfer failed.' }
        Invoke-SetupDocker exec $helper gzip -t /tmp/files.tgz
        $listing = @(Invoke-SetupDocker exec $helper tar -tvzf /tmp/files.tgz)
        $paths = @(Invoke-SetupDocker exec $helper tar -tzf /tmp/files.tgz)
        if (!$paths.Count -or $paths.Count -ne $listing.Count -or ($listing -match '^[^-d]') -or
            ($paths -notmatch '^\./[a-zA-Z0-9_./-]*$') -or ($paths -match '(^|/)\.\.(/|$)') -or
            (Invoke-SetupDocker exec $helper ls -A /restore)) { throw 'Unexpected upload archive or volume.' }
        Invoke-SetupDocker exec $helper tar -xzf /tmp/files.tgz -C /restore
        for ($i=0; $i -lt $paths.Count; $i++) {
            if ($listing[$i].StartsWith('d')) { continue }
            $path = $paths[$i]
            $expected = Invoke-SetupDocker exec $helper sh -c 'set -o pipefail; tar -xOzf /tmp/files.tgz -- $1 | sha256sum' sh $path
            $actual = Invoke-SetupDocker exec $helper sha256sum "/restore/$path"
            if (!$expected -or ($expected -split ' ')[0] -cne ($actual -split ' ')[0]) { throw 'Upload verification failed.' }
        }
    } finally { Invoke-SetupDocker rm -f $helper | Out-Null }

    $db = Invoke-SetupDocker @Compose ps --no-trunc -q db
    if ($db -cnotmatch '\A[a-f0-9]{64}\z') { throw 'Expected one new database.' }
    $tmp = "/tmp/rms-$([guid]::NewGuid().ToString('N')).dump"
    try {
        Invoke-SetupDocker cp "$RestoreFolder\database.dump" "$db`:$tmp"
        $hash = Invoke-SetupDocker exec $db sha256sum $tmp
        if (($hash -split ' ')[0] -ne $receipt.hashes.'database.dump') { throw 'Database transfer failed.' }
        Invoke-SetupDocker exec $db pg_restore --exit-on-error --single-transaction --no-owner --no-privileges -U rms -d restaurant $tmp
    } finally { Invoke-SetupDocker exec $db rm -f $tmp }
    $history = @('SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1' |
        docker.exe exec -i $db psql -XqAt -v ON_ERROR_STOP=1 -U rms -d restaurant)
    if ($LASTEXITCODE -or !$history.Count -or $history.Count -gt $Release.migrations.Count -or
        ($history -join ',') -cne ($Release.migrations[0..($history.Count-1)] -join ',')) {
        throw 'Unknown or newer database schema.'
    }
    $tables = @(Invoke-SetupDocker exec $db psql -XqAt -U rms -d restaurant -c "SELECT tablename FROM pg_tables WHERE schemaname='public'")
    foreach ($table in 'categories','employees','expense_categories','expenses','order_items','order_item_options',
        'order_number_counters','orders','payments','product_options','products','restaurant_settings') {
        if ($tables -cnotcontains $table) { throw 'Missing restaurant table.' }
    }
}
function Start-RestaurantServices([string[]]$Compose,[string]$OwnerPassword) {
    Invoke-SetupDocker @Compose config --quiet | Out-Null
    Write-Host 'Starting new PostgreSQL database and applying migrations.'
    Invoke-SetupDocker @Compose up -d --no-build --pull never --wait --wait-timeout 120 db | Out-Null
    if ($RestoreFolder) { Restore-NewRestaurant $Compose $release }
    Invoke-SetupDocker @Compose run --rm --no-deps -T --pull never --entrypoint /app/efbundle api | Out-Null
    if (!$RestoreFolder) {
        Write-Host 'Creating restaurant owner.'
        Invoke-SetupDocker @Compose run --rm --no-deps -T --pull never api --seed-owner | Out-Null
    }
    Write-Host 'Starting API and frontend.'
    Invoke-SetupDocker @Compose up -d --no-build --pull never --wait --wait-timeout 180 | Out-Null
}

function Get-InstallImages($Release,[switch]$Pull) {
    foreach ($service in 'api','client') {
        $ref = $Release.references.$service
        if ($Pull) {
            Write-Host "Downloading $service for $($Release.version)."
            Invoke-SetupDocker pull --platform linux/amd64 $ref | Out-Null
            $local = (Invoke-SetupDocker image inspect $ref | ConvertFrom-Json)[0]
            Assert-ReleaseMetadata $local $service $Release.commit
            if ($local.RepoDigests -cnotcontains $ref) { throw "Digest mismatch for $service." }
        } else {
            Write-Host "RMS-CHECK:registry-$service"
            $remote = Invoke-SetupDocker buildx imagetools inspect $ref --format '{{json .Image}}' | ConvertFrom-Json
            if ($remote.'linux/amd64') { $remote = $remote.'linux/amd64' }
            Assert-ReleaseMetadata $remote $service $Release.commit
        }
    }
}

function Test-RestaurantServices($Release,[string]$Password) {
    foreach ($service in 'api','client') {
        $id = Invoke-SetupDocker inspect --format '{{.Image}}' "rms-$service"
        if (!$id -or $id -cne (Invoke-SetupDocker image inspect --format '{{.Id}}' $Release.references.$service)) {
            throw "Unexpected running $service image."
        }
    }
    $sql = 'SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1'
    $history = $sql | docker.exe exec -i rms-db psql -XqAt -v ON_ERROR_STOP=1 -U rms -d restaurant
    if ($LASTEXITCODE -or !$history -or (Compare-Object $Release.migrations $history -CaseSensitive)) {
        throw 'Unexpected migration history.'
    }
    $url = 'http://127.0.0.1:8080'
    # Compose only waits for the frontend container to start. Give nginx time to listen.
    for ($attempt = 1; $attempt -le 15; $attempt++) {
        try {
            $response = Invoke-WebRequest -Uri $url -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 3
            if ($response.StatusCode -eq 200) { break }
        } catch {
            if ($attempt -eq 15) { throw 'Frontend unavailable.' }
        }
        Start-Sleep -Seconds 1
    }
    if ($attempt -gt 15) { throw 'Frontend unavailable.' }
    if ($Recovery -or $RestoreFolder) {
        # Verify an Admin exists without resetting or sending any password.
        $owner = 'SELECT 1 FROM public.employees WHERE "Role"=1 LIMIT 1' |
            docker.exe exec -i rms-db psql -XqAt -v ON_ERROR_STOP=1 -U rms -d restaurant
        if ($LASTEXITCODE -or $owner -ne '1') { throw 'Missing restaurant Admin.' }
        return
    }
    $body = @{username='admin';password=$Password} | ConvertTo-Json -Compress
    $login = Invoke-RestMethod -Uri "$url/api/v1.0/authentication/login" -Method Post -ContentType 'application/json' -Body $body -MaximumRedirection 0 -TimeoutSec 15
    Assert-OwnerLogin $login
}

function Assert-OwnerLogin($login) {
    if (!$login.accessToken -or $login.employee.username -cne 'admin' -or $login.employee.role -cne 'Admin') {
        throw 'Restaurant owner Admin sign-in failed.'
    }
}

function Get-OwnedTasks([string]$Root) {
    foreach ($task in Get-ScheduledTask -TaskPath '\' | Where-Object { $_.TaskName -in 'RMS-Production-Backup','RMS-Image-Retention' }) {
        $action = $task.Actions[0]
        if ($task.Actions.Count -ne 1 -or $action.WorkingDirectory -ine $Root -or
            $task.State -in 'Running','Queued') { throw 'Unexpected task ownership or busy task.' }
        if ($NativeTasks -and $SchedulePin -and $action.Execute -ieq "$Root\Manager\RMS-Agent.exe") {
            $command = if ($task.TaskName -eq 'RMS-Production-Backup') { '--nightly' } else { '--retention' }
            if ($action.Arguments -cne "$command $SchedulePin") { throw 'Unexpected Agent action.' }
            $task
            continue
        }
        if ($action.Execute -ine "$PSHOME\powershell.exe" -or
            $action.Arguments -notmatch '-EncodedCommand ([A-Za-z0-9+/=]+)$') { throw 'Unexpected task ownership or busy task.' }
        $body = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($Matches[1]))
        if ($body -notmatch "(?m)^\x24config = '(.+)' \| ConvertFrom-Json") { throw 'Missing task pins.' }
        $pins = $Matches[1] | ConvertFrom-Json
        $script = if ($task.TaskName -eq 'RMS-Production-Backup') { 'nightly-backup.ps1' } else { 'image-retention.ps1 -Environment Production' }
        if ($pins.root -ine $Root -or !$body.Contains(".\scripts\$script -Apply")) { throw 'Unexpected task.' }
        foreach ($file in Get-KitFiles $Root) {
            if ($pins.hashes.$file -ne (Get-FileHash -LiteralPath "$Root\$file").Hash) { throw 'Unexpected task pins.' }
        }
        $task
    }
}

function Get-OwnedContainers([string]$Root) {
    $project = 'restaurantmanagementsystem'
    foreach ($service in 'client','api','db') {
        $item = (Invoke-SetupDocker inspect --type container "rms-$service" | Out-String | ConvertFrom-Json)[0]
        $labels = $item.Config.Labels
        if ($item.Id -cnotmatch '^[0-9a-f]{64}$' -or $item.Name -cne "/rms-$service" -or
            $labels.'com.docker.compose.project' -cne $project -or
            $labels.'com.docker.compose.service' -cne $service -or
            $labels.'com.docker.compose.project.working_dir' -ine $Root -or
            !$item.State.Running) { throw "Unexpected or stopped $service." }
        if ($service -ne 'client') {
            $key = if ($service -eq 'db') { 'postgres_data' } else { 'restaurant_uploads' }
            $name = $project + '_' + $key
            $volume = (Invoke-SetupDocker volume inspect $name | Out-String | ConvertFrom-Json)[0]
            if ($volume.Labels.'com.docker.compose.project' -cne $project -or
                $volume.Labels.'com.docker.compose.volume' -cne $key -or
                $item.Mounts.Name -cnotcontains $name -or $item.State.Health.Status -cne 'healthy') {
                throw "Unexpected $service storage or health."
            }
        }
        $item.Id
    }
}

function Complete-RestaurantTasks([string]$Root,[object[]]$Tasks) {
    $skipBackup = $SkipNightly -or ($Tasks.TaskName -contains 'RMS-Production-Backup')
    $skipRetention = $SkipImages -or ($Tasks.TaskName -contains 'RMS-Image-Retention')
    Register-RestaurantTasks $Root -SkipNightly:$skipBackup -SkipImages:$skipRetention
}

function Backup-BeforeRemoval([string]$Root,[string]$ClientId) {
    try {
        Invoke-SetupDocker stop $ClientId | Out-Null
        & "$Root\scripts\backup.ps1" -Environment Production
    } catch {
        Invoke-SetupDocker start $ClientId | Out-Null
        throw
    }
}

function Assert-RemovalNetwork($Network,[string[]]$Ids) {
    if ($Network.Labels.'com.docker.compose.project' -cne 'restaurantmanagementsystem' -or
        $Network.Id -cnotmatch '^[0-9a-f]{64}$' -or !$Network.Containers -or $Ids.Count -ne 3 -or
        (Compare-Object $Ids @($Network.Containers.PSObject.Properties.Name))) { throw 'Unexpected network members.' }
}

function Remove-ArchivedBinaries([string]$Root) {
    # Keep configuration, backups and unrecognized files. Never recursively delete a directory.
    $files = @(Get-KitFiles $Root)
    foreach ($name in 'RMS-Manager.exe','RMS-Manager.exe.previous','RMS-Manager-Update.exe',
        'RMS-Agent.exe','RMS-Agent.exe.previous','RMS-Agent.exe.sha256',
        'maintenance.ps1','maintenance.ps1.previous','RMS-Manager.exe.sha256') {
        $files += "Manager\$name"
    }
    foreach ($file in $files) {
        $path = $Root
        foreach ($part in $file.Split('\')) {
            if (!$part -or $part -in '.','..' -or $part -match '[:/]') { throw 'Invalid kit path.' }
            $path = Join-Path $path $part
            if ((Test-Path -LiteralPath $path) -and
                ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Redirected archive path.'
            }
        }
        if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
    }
}

function Invoke-RestaurantRecovery([string]$Action) {
    Write-Host 'Checking installation ownership.'
    if ($destination -notin 'D:\RMS','C:\RMS' -or $env:DOCKER_HOST -or $env:DOCKER_CONTEXT -or
        (Get-ChildItem Env:COMPOSE_*) -or (Test-Path "$destination-Logs\Production\pending-release.json") -or
        (Invoke-SetupDocker context inspect --format '{{.Endpoints.docker.Host}}') -cnotmatch '\Anpipe:////\./pipe/(docker_engine|dockerDesktopLinuxEngine)\z') {
        throw 'Check installation and local Docker context.'
    }
    $ids = @(Get-OwnedContainers $destination)
    $tasks = @(Get-OwnedTasks $destination)
    $entries = @(Select-String -LiteralPath "$destination\.env" -Pattern '^\s*(export\s+)?RMS_VERSION\s*=')
    if ($entries.Count -ne 1 -or $entries[0].Line -cnotmatch '^RMS_VERSION=(\d+\.\d+\.\d+)$') { throw 'Unexpected release version.' }
    $version = $Matches[1]
    $path = "$destination\scripts\restaurant-release.json"
    $original = (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json).version
    if ($original -ne $version) { $path = "$PSScriptRoot\restaurant-release.json" }
    $release = Read-ProductionReceipt $path $version '0.0.0'
    Test-RestaurantServices $release ''
    if ($Action -eq 'Resume') {
        Write-Host 'Creating initial backup.'
        try { & "$destination\scripts\nightly-backup.ps1" -Apply }
        catch {
            # Installed 1.0.20 scripts predate the bounded readiness retries.
            if ($original -ne '1.0.20' -or $_.Exception.Message -ne 'Docker engine unavailable.') { throw }
            Start-Sleep -Seconds 5
            & "$destination\scripts\nightly-backup.ps1" -Apply
        }
        Write-Host 'Checking image retention.'
        & "$destination\scripts\image-retention.ps1" -Environment Production -WhatIf
        Write-Host 'Registering selected maintenance tasks.'
        if (!$NativeTasks) { Complete-RestaurantTasks $destination $tasks }
    } elseif ($Action -eq 'Remove') {
        if (Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object Name -eq 'RMS-Restaurant-LAN-8080') {
            throw 'Remove the LAN rule from Manager first.'
        }
        $network = (Invoke-SetupDocker network inspect restaurantmanagementsystem_default | Out-String | ConvertFrom-Json)[0]
        Assert-RemovalNetwork $network $ids
        $tags = @()
        $digests = @()
        $versions = @($version)
        if ($original -ne $version) { $versions += $original }
        $localTags = @(Invoke-SetupDocker image ls --format '{{.Repository}}:{{.Tag}}')
        foreach ($candidate in $versions) {
          $record = if ($candidate -eq $version) { $release } else { Read-ProductionReceipt "$destination\scripts\restaurant-release.json" $original '0.0.0' }
          foreach ($service in 'api','client') {
            $tag = "rms-$service" + ":$candidate"
            if ($candidate -ne $version -and $localTags -cnotcontains $tag) { continue }
            if ((Invoke-SetupDocker image inspect --format '{{.Id}}' $tag) -cne
                (Invoke-SetupDocker image inspect --format '{{.Id}}' $record.references.$service)) { throw 'Unexpected image tags.' }
            $tags += $tag
            $digests += $record.references.$service
          }
        }
        if ($localTags | Where-Object { $_ -cmatch '^rms-(api|client):' -and $_ -cnotin $tags }) {
            throw 'Unrecognized RMS tags. Review image retention first.'
        }
        $archive = "$destination-Removed-" + (Get-Date -Format 'yyyyMMdd-HHmmss')
        New-PrivateDirectory $archive
        Write-Host 'Creating initial backup.'
        # Quiesce writers before capturing the final backup. The database stays up.
        Backup-BeforeRemoval $destination $ids[0]
        Write-Host 'Removing restaurant resources.'
        foreach ($task in $tasks) { Unregister-ScheduledTask -InputObject $task -Confirm:$false }
        Invoke-SetupDocker stop $ids[1] $ids[2] | Out-Null
        Invoke-SetupDocker rm $ids[0] $ids[1] $ids[2] | Out-Null
        Invoke-SetupDocker network rm $network.Id | Out-Null
        foreach ($tag in $tags) { Invoke-SetupDocker image rm --no-prune $tag | Out-Null }
        # Digest references can also belong to retained Staging or other applications.
        foreach ($ref in ($digests | Select-Object -Unique)) {
            try {
                $local = (Invoke-SetupDocker image inspect $ref | Out-String | ConvertFrom-Json)[0]
                if (!$local.RepoTags -and !(Invoke-SetupDocker ps -aq --filter "ancestor=$ref")) {
                    Invoke-SetupDocker image rm --no-prune $ref | Out-Null
                }
            } catch { Write-Warning 'Shared or unavailable registry reference retained.' }
        }
        [IO.Directory]::Move("$destination-Backups","$archive\Backups")
        [IO.Directory]::Move("$destination-Logs","$archive\Logs")
        [IO.Directory]::Move($destination,"$archive\Installation")
        Invoke-SetupDocker volume rm restaurantmanagementsystem_postgres_data restaurantmanagementsystem_restaurant_uploads | Out-Null
        Remove-ArchivedBinaries "$archive\Installation"
    } else { throw 'Unknown action.' }
    Write-Host 'RMS-RECOVERY-OK'
}

$mutex = [Threading.Mutex]::new($false,"Global\RMS-deploy-$($config.ProjectName)")
$held = $false
try {
    $held = $mutex.WaitOne(0)
    if (!$held) { throw 'Production maintenance in progress.' }
    if ($Recovery) {
        if (!$Wizard -or !$Apply -or !$PSCmdlet.ShouldProcess($destination,$Recovery)) { return }
        if ([Console]::ReadLine() -cne "$Recovery $destination") { throw 'Missing confirmation.' }
        Invoke-RestaurantRecovery $Recovery
        return
    }
    if ($RestoreFolder) {
        if (!$Wizard) { throw 'Use verified Setup for disaster recovery.' }
        Write-Host 'RMS-CHECK:source'
        . "$PSScriptRoot\backup-policy.ps1"
        Test-PortableSource $RestoreFolder $ReceiptHash
        if ($Apply -and !$WhatIfPreference -and [Console]::ReadLine() -cne "Restore $ReceiptHash") { throw 'Missing restore confirmation.' }
    } elseif ($Wizard -and $Apply -and !$WhatIfPreference) { $admin = Read-AdminPassword }
    Assert-NewServer
    Write-Host 'RMS-CHECK:manifest'
    $path = "$PSScriptRoot\restaurant-release.json"
    $version = (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json).version
    $release = Read-ProductionReceipt $path $version '0.0.0'
    Get-InstallImages $release
    Write-Host "Fresh Production $version -> $destination, port 8080. New database, uploads and owner (Admin)."
    Write-Host 'Initial backup enabled.'
    if (!$SkipNightly) { Write-Host 'Nightly backups at 02:00.' }
    if (!$SkipImages) { Write-Host 'Image retention at 03:00.' }
    if (!$Apply -or !$PSCmdlet.ShouldProcess($destination,'Install restaurant and enable daily tasks')) { return }
    if (!$Wizard) { $admin = Read-AdminPassword }
    Get-InstallImages $release -Pull
    foreach ($image in 'postgres:16-alpine','alpine:3.21') {
        if (!(Invoke-SetupDocker image ls -q $image)) { Invoke-SetupDocker pull $image | Out-Null }
    }
    Assert-NewServer
    Write-Host 'RMS-CHECK:folders'
    foreach ($dir in $destination,"$destination-Logs","$destination-Backups") { New-PrivateDirectory $dir }
    Copy-RestaurantKit $sourceRoot $destination
    $lines = @("RMS_VERSION=$version",'POSTGRES_DB=restaurant','POSTGRES_USER=rms',
        "POSTGRES_PASSWORD=$(New-RestaurantSecret)",'JWT_ISSUER=RMS','JWT_AUDIENCE=RMSClient',
        "JWT_SECRET=$(New-RestaurantSecret)",'INITIAL_ADMIN_USERNAME=admin',
        'INITIAL_ADMIN_PASSWORD=','INITIAL_ADMIN_FULL_NAME=Restaurant Owner')
    $lines | Out-File -LiteralPath "$destination\.env" -NoClobber -Encoding ascii
    foreach ($service in 'api','client') {
        Invoke-SetupDocker tag $release.references.$service "rms-$($service):$version" | Out-Null
    }
    $compose = @('compose','--project-name',$config.ProjectName,'--env-file',"$destination\.env",'-f',"$destination\docker-compose.yml")
    Start-RestaurantServices $compose $admin
    Write-Host 'Verifying restaurant owner and services.'
    Test-RestaurantServices $release $admin
    Write-Host 'Creating initial backup.'
    & "$destination\scripts\nightly-backup.ps1" -Apply
    Write-Host 'Checking image retention.'
    & "$destination\scripts\image-retention.ps1" -Environment Production -WhatIf
    Write-Host 'Registering selected maintenance tasks.'
    . "$destination\scripts\restaurant-tasks.ps1"
    if (!$NativeTasks) { Register-RestaurantTasks $destination -SkipNightly:$SkipNightly -SkipImages:$SkipImages }
    Write-Host "Installation verified. Sign in at http://localhost:8080 as admin. Production $version."
} finally {
    $admin = $lines = $null
    if ($held) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
