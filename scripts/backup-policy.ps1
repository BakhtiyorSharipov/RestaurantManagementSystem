# Bound Docker readiness checks so a stalled engine cannot hold the deployment mutex indefinitely.
function Invoke-NightlyProbe([string]$Arguments, [string]$Problem) {
    # Only retry read-only Docker readiness calls, never database writes or migrations.
    foreach ($delay in 0,3,8) {
        if ($delay) { Start-Sleep -Seconds $delay }
        try { return Invoke-NightlyAttempt $Arguments $Problem }
        catch {
            if ($delay -eq 8) { throw }
            Write-Host 'Retrying Docker readiness check.'
        }
    }
}

function Invoke-NightlyAttempt([string]$Arguments, [string]$Problem) {
    $info = [Diagnostics.ProcessStartInfo]::new('docker.exe',$Arguments)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    try {
        [void]$process.Start()
        $output = $process.StandardOutput.ReadToEndAsync()
        $errors = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit(30000)) {
            if (!$process.HasExited) { $process.Kill() }
            throw 'ProbeTimeout'
        }
        if ($process.ExitCode -ne 0) { throw 'Unavailable' }
        return $output.GetAwaiter().GetResult().Trim()
    } catch {
        if ($_.Exception.Message -eq 'ProbeTimeout') { throw "$Problem Docker probe timed out after 30 seconds." }
        throw $Problem
    }
    finally { $process.Dispose() }
}

function Assert-NightlyReady($Config) {
    $null = Invoke-NightlyProbe 'info --format "{{.ServerVersion}}"' 'Docker engine unavailable.'
    foreach ($name in $Config.DbContainer,$Config.ApiContainer) {
        if ($name -cnotin 'rms-db','rms-api') { throw 'Unexpected Production container.' }
        $state = Invoke-NightlyProbe ('inspect --type container --format "{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{end}}" ' + $name) "$name unavailable."
        if ($state -cne 'running healthy') { throw "$name not healthy." }
    }
}

# Only validated Production backups with a receipt are eligible for automatic expiry.
function Assert-RmsDirectory([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular directory: $Path"
    }
}

function Get-RmsBackupHashes([string]$Folder, [switch]$WithReceipt) {
    Assert-RmsDirectory $Folder
    $names = @('database.dump','uploads.tar.gz','images.txt')
    if ($WithReceipt) { $names += 'rms-backup.json' }
    $items = @(Get-ChildItem -LiteralPath $Folder -Force -ErrorAction Stop)
    if ($items.Count -ne $names.Count) { throw "Unexpected backup contents: $Folder" }
    $hashes = @{}
    foreach ($item in $items) {
        if ($item.Name -cnotin $names -or $item.PSIsContainer -or !$item.Length -or
            ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unsafe or incomplete backup: $Folder"
        }
        if ($item.Name -ne 'rms-backup.json') {
            $stream = [IO.File]::OpenRead($item.FullName)
            $sha = [Security.Cryptography.SHA256]::Create()
            try { $hashes[$item.Name] = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
            finally { $stream.Dispose(); $sha.Dispose() }
        }
    }
    return $hashes
}

function New-RmsBackupReceipt {
    param([string]$Root, [string]$Folder, [ValidateSet('Nightly','PreRelease','Manual')][string]$Kind)
    $id = [IO.Path]::GetFileName($Folder)
    if ($id -cnotmatch '^[0-9]{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}$' -or
        [IO.Path]::GetDirectoryName($Folder) -cne $Root) { throw 'Invalid Production backup location.' }
    Assert-RmsDirectory (Split-Path -Parent $Root)
    Assert-RmsDirectory $Root
    $hashes = Get-RmsBackupHashes $Folder
    $receipt = @{schema=1; environment='Production'; id=$id; kind=$Kind; hashes=$hashes}
    $receipt | ConvertTo-Json | Out-File -FilePath (Join-Path $Folder 'rms-backup.json') -Encoding utf8 -NoClobber -ErrorAction Stop
}

function Get-RmsProductionBackups([string]$Root, [string]$Day) {
    if (!(Test-Path -LiteralPath $Root)) { return }
    Assert-RmsDirectory (Split-Path -Parent $Root)
    Assert-RmsDirectory $Root
    foreach ($dir in Get-ChildItem -LiteralPath $Root -Directory -Force -ErrorAction Stop) {
        if ($Day -and !$dir.Name.StartsWith($Day + '_')) { continue }
        if ($dir.Name -notmatch '^[0-9]{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}$') { continue }
        Assert-RmsDirectory $dir.FullName
        $file = Join-Path $dir.FullName 'rms-backup.json'
        if (!(Test-Path -LiteralPath $file)) { continue }
        $hashes = Get-RmsBackupHashes $dir.FullName -WithReceipt
        $receipt = Get-Content -Raw -LiteralPath $file -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
        if ($receipt -is [array] -or $receipt.schema -ne 1 -or $receipt.environment -cne 'Production' -or
            $receipt.id -cne $dir.Name -or $receipt.kind -cnotin 'Nightly','PreRelease','Manual') {
            throw "Invalid backup receipt: $file"
        }
        foreach ($name in $hashes.Keys) {
            if ($hashes[$name] -cne $receipt.hashes.$name) { throw "Backup checksum mismatch: $file ($name)" }
        }
        [pscustomobject]@{Id=$dir.Name; Kind=$receipt.kind; Folder=$dir.FullName}
    }
}

function Invoke-RmsProductionRetention {
    [CmdletBinding(SupportsShouldProcess)]
    param([string]$Root, [switch]$Apply)
    # Complete verification of both groups before selecting any directory for removal.
    $all = @(Get-RmsProductionBackups $Root | Sort-Object Id -Descending)
    $limits = @{Nightly=5; PreRelease=3}
    foreach ($kind in 'Nightly','PreRelease') {
        $group = @($all | Where-Object Kind -eq $kind)
        Write-Host "Production $kind backups: $($group.Count), keep $($limits[$kind])."
        foreach ($old in ($group | Select-Object -Skip $limits[$kind])) {
            $dir = $old.Folder
            Write-Host "Expired $kind backup: $dir"
            if (!$Apply -or !$PSCmdlet.ShouldProcess($dir,'Remove expired managed Production backup')) { continue }
            Assert-RmsDirectory (Split-Path -Parent $Root)
            Assert-RmsDirectory $Root
            Get-RmsBackupHashes $dir -WithReceipt | Out-Null
            foreach ($name in 'database.dump','uploads.tar.gz','images.txt','rms-backup.json') {
                Remove-Item -LiteralPath (Join-Path $dir $name) -ErrorAction Stop
            }
            [IO.Directory]::Delete($dir,$false)
        }
    }
}

# A portable backup is data only. Never execute scripts from the selected media.
function Read-PortableBackup([string]$Folder) {
    $id = Split-Path $Folder -Leaf
    if ($id -cnotmatch '\A[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{2}-[0-9]{2}-[0-9]{2}-[0-9]{3}\z') { throw 'Invalid backup ID.' }
    $hashes = Get-RmsBackupHashes $Folder -WithReceipt
    $receipt = Get-Content -Raw -LiteralPath "$Folder\rms-backup.json" -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if ($receipt -is [array] -or $receipt.schema -ne 1 -or $receipt.environment -cne 'Production' -or
        $receipt.id -cne $id -or $receipt.kind -cnotin 'Nightly','PreRelease','Manual') { throw 'Invalid Production receipt.' }
    foreach ($key in $hashes.Keys) {
        if ($hashes[$key] -cne $receipt.hashes.$key) { throw 'Backup checksum mismatch.' }
    }
    return (Get-FileHash -LiteralPath "$Folder\rms-backup.json" -Algorithm SHA256).Hash
}

function Get-UsbFolder($State) {
    return "$($State.letter):\RMS-$($State.site)"
}

function Get-ExternalDisk([string]$Letter) {
    if ($Letter -cnotmatch '\A[A-Z]\z') { throw 'Choose a drive letter.' }
    $partition = Get-Partition -DriveLetter $Letter -ErrorAction Stop
    $disk = $partition | Get-Disk -ErrorAction Stop
    $volume = Get-Volume -DriveLetter $Letter -ErrorAction Stop
    if ($disk.BusType -ne 'USB' -or $disk.IsSystem -or $disk.IsBoot -or $volume.FileSystem -ne 'NTFS' -or
        !$volume.UniqueId -or $disk.Number -eq (Get-Partition -DriveLetter $script:externalHome[0] -ErrorAction Stop).DiskNumber) {
        throw 'Choose an unlocked, separate NTFS USB drive.'
    }
    return $volume.UniqueId
}

function Copy-PortableBackup($Source,$Target) {
    $original = Read-PortableBackup $Source
    if (!(Test-Path -LiteralPath $Target)) {
        $partial = "$Target.partial-$([guid]::NewGuid().ToString('N'))"
        [void][IO.Directory]::CreateDirectory($partial)
        Assert-RmsDirectory $partial
        foreach ($name in 'database.dump','uploads.tar.gz','images.txt','rms-backup.json') {
            [IO.File]::Copy("$Source\$name","$partial\$name",$false)
        }
        # The temporary folder has a suffix. Check every byte before publishing the final ID.
        $null = Get-RmsBackupHashes $partial -WithReceipt
        foreach ($name in 'database.dump','uploads.tar.gz','images.txt','rms-backup.json') {
            if ((Get-FileHash -LiteralPath "$partial\$name").Hash -cne (Get-FileHash -LiteralPath "$Source\$name").Hash) {
                throw 'USB copy verification failed.'
            }
        }
        [IO.Directory]::Move($partial,$Target)
    }
    if ((Read-PortableBackup $Target) -cne $original) { throw 'Existing USB copy differs.' }
    return $original
}

function Invoke-ExternalBackup {
    param([ValidateSet('Status','Configure','Copy','Verify','Disable','Nightly')][string]$Mode,
        [string]$Letter, [switch]$Offline, [string]$Source)
    $ErrorActionPreference = 'Stop'
    $script:externalHome = 'D:\RMS'
    $logs = "$script:externalHome-Logs\Production"
    $root = "$script:externalHome-Backups\Production"
    $slot = if ($Offline) { 'offline' } else { 'nightly' }
    $limit = if ($Offline) { 4 } else { 14 }
    $expired = @()
    $file = "$logs\usb-$slot.json"
    if ($Mode -ne 'Configure' -and !(Test-Path -LiteralPath $file)) {
        if ($Mode -eq 'Nightly') { return }
        if ($Mode -eq 'Status') { return 'Not configured' }
        throw 'Configure a USB drive first.'
    }
    Assert-RmsDirectory (Split-Path $logs)
    Assert-RmsDirectory $logs
    if (Test-Path -LiteralPath $file) {
        if ((Get-Item -Force -LiteralPath $file).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Invalid settings.' }
        $state = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        if ($state -is [array] -or $state.enabled -isnot [bool] -or $state.copies -isnot [array] -or
            $state.copies.Count -gt $limit -or $state.letter -cnotmatch '\A[A-Z]\z' -or $state.site -cnotmatch '\A[a-f0-9]{32}\z' -or !$state.volume) { throw 'Invalid USB settings.' }
    } else { $state = $null }
    if ($Mode -eq 'Configure') {
        $volume = Get-ExternalDisk $Letter
        $other = if ($Offline) { "$logs\usb-nightly.json" } else { "$logs\usb-offline.json" }
        if (Test-Path -LiteralPath $other) {
            $peer = Get-Content -Raw -LiteralPath $other | ConvertFrom-Json
            if ($peer.enabled -and $volume -eq $peer.volume) { throw 'Use separate USB volumes.' }
        }
        if (!$state -or $state.volume -ne $volume) {
            $state = [pscustomobject]@{site=[guid]::NewGuid().ToString('N');volume=$volume;letter=$Letter;copies=@();enabled=$true}
        }
        $state.letter = $Letter
        $state.enabled = $true
    } elseif ($Mode -eq 'Disable') { $state.enabled = $false }
    elseif (!$state.enabled) {
        if ($Mode -eq 'Nightly') { return }
        if ($Mode -eq 'Status') { return 'Disabled' }
        throw 'USB copies disabled.'
    }
    if ($Mode -ne 'Disable') {
        $last = @($state.copies | Sort-Object id -Descending | Select-Object -First 1)
        $summary = "$($state.letter):\RMS-$($state.site) | Latest: $(if ($last.Count) {$last[0].id} else {'none'})"
        try {
            if ((Get-ExternalDisk $state.letter) -ne $state.volume) { throw 'Drive changed.' }
        } catch {
            if ($Mode -eq 'Status') { return "Unavailable | $summary" }
            throw 'Expected USB volume unavailable. Reconnect the correct drive.'
        }
        $dest = Get-UsbFolder $state
        if ($Mode -eq 'Configure' -and !$last.Count -and !(Test-Path -LiteralPath $dest)) {
            [void][IO.Directory]::CreateDirectory($dest)
        }
        Assert-RmsDirectory $dest
        if ($Mode -eq 'Status') { return "Connected | $summary" }
        if ($Mode -eq 'Verify') {
            if (!$last.Count) { throw 'No copies yet.' }
        }
        foreach ($entry in $state.copies) {
            if ($entry.id -cnotmatch '\A[0-9_-]{23}\z' -or (Read-PortableBackup "$dest\$($entry.id)") -cne $entry.hash) {
                throw 'USB history verification failed.'
            }
        }
        if ($Mode -eq 'Verify') { return "Verified $($state.copies.Count) copies | $summary" }
        if ($Mode -in 'Copy','Nightly') {
            if ($Mode -eq 'Copy') {
                $latest = Get-RmsProductionBackups $root | Sort-Object Id -Descending | Select-Object -First 1
                if (!$latest) { throw 'No managed local backup.' }
                $Source = $latest.Folder
            }
            if ((Split-Path -Parent $Source) -ine $root) { throw 'Invalid copy source.' }
            $id = Split-Path $Source -Leaf
            $hash = Copy-PortableBackup $Source "$dest\$id"
            $history = @($state.copies | Where-Object id -ne $id) + @([pscustomobject]@{id=$id;hash=$hash})
            $history = @($history | Sort-Object id -Descending)
            $expired = @($history | Select-Object -Skip $limit)
            if ($expired.id -contains $id) { throw 'Refusing to expire the new copy.' }
            $state.copies = @($history | Select-Object -First $limit)
        }
    }
    $tmp = "$file.$([guid]::NewGuid().ToString('N'))"
    [IO.File]::WriteAllText($tmp,($state | ConvertTo-Json -Depth 5))
    if ([IO.File]::Exists($file)) { [IO.File]::Replace($tmp,$file,"$tmp.previous"); [IO.File]::Delete("$tmp.previous") }
    else { [IO.File]::Move($tmp,$file) }
    # Persist the verified replacement first. Interrupted rotation can only leave extra files.
    foreach ($old in $expired) {
        if ($old.id -eq $id -or (Get-ExternalDisk $state.letter) -ne $state.volume) { throw 'Unexpected USB rotation.' }
        Assert-RmsDirectory $dest
        $folder = "$dest\$($old.id)"
        if ((Read-PortableBackup $folder) -cne $old.hash) { throw 'USB rotation blocked.' }
        foreach ($name in 'database.dump','uploads.tar.gz','images.txt','rms-backup.json') {
            [IO.File]::Delete("$folder\$name")
        }
        [IO.Directory]::Delete($folder,$false)
    }
    if ($Mode -eq 'Disable') { return 'Disabled. Existing USB files preserved.' }
    if ($Mode -eq 'Configure') { return "Configured | $summary" }
    return "Verified $id on $dest"
}
