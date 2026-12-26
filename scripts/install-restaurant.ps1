#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply, [ValidateSet('C','D')][string]$DriveLetter='D',
    [switch]$Wizard, [switch]$SkipNightly, [switch]$SkipImages)
$ErrorActionPreference = 'Stop'
$sourceRoot = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\windows-kit.ps1"
. "$PSScriptRoot\restaurant-tasks.ps1"
. "$PSScriptRoot\production-release.ps1"
. "$PSScriptRoot\environment.ps1"
$config = Get-RmsEnvironment Production
$disk = $DriveLetter.ToUpperInvariant() + ':\'
$destination = $disk + 'RMS'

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
            throw "Docker $($args[0]) $($args[1]) failed (exit $($process.ExitCode)). Check Docker Desktop, image access and local logs."
        }
        $output = $stdout.GetAwaiter().GetResult().Trim()
        if ($output) { return $output -split '\r?\n' }
    } finally { $process.Dispose() }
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

function Start-RestaurantServices([string[]]$Compose,[string]$OwnerPassword) {
    Invoke-SetupDocker @Compose config --quiet | Out-Null
    Write-Host 'Starting new PostgreSQL database and applying migrations.'
    Invoke-SetupDocker @Compose up -d --no-build --pull never --wait --wait-timeout 120 db | Out-Null
    Invoke-SetupDocker @Compose run --rm --no-deps -T --pull never --entrypoint /app/efbundle api | Out-Null
    Write-Host 'Creating restaurant owner.'
    Invoke-SetupDocker @Compose run --rm --no-deps -T --pull never api --seed-owner | Out-Null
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
    $body = @{username='admin';password=$Password} | ConvertTo-Json -Compress
    $login = Invoke-RestMethod -Uri "$url/api/v1.0/authentication/login" -Method Post -ContentType 'application/json' -Body $body -MaximumRedirection 0 -TimeoutSec 15
    Assert-OwnerLogin $login
}

function Assert-OwnerLogin($login) {
    if (!$login.accessToken -or $login.employee.username -cne 'admin' -or $login.employee.role -cne 'Admin') {
        throw 'Restaurant owner Admin sign-in failed.'
    }
}

$mutex = [Threading.Mutex]::new($false,"Global\RMS-deploy-$($config.ProjectName)")
$held = $false
try {
    $held = $mutex.WaitOne(0)
    if (!$held) { throw 'Production maintenance in progress.' }
    if ($Wizard -and $Apply -and !$WhatIfPreference) { $admin = Read-AdminPassword }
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
    & "$destination\scripts\image-retention.ps1" -Environment Production -WhatIf
    Write-Host 'Registering selected maintenance tasks.'
    . "$destination\scripts\restaurant-tasks.ps1"
    Register-RestaurantTasks $destination -SkipNightly:$SkipNightly -SkipImages:$SkipImages
    Write-Host "Installation verified. Sign in at http://localhost:8080 as admin. Production $version."
} finally {
    $admin = $lines = $null
    if ($held) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
