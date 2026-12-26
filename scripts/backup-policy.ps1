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
    param([string]$Root, [string]$Folder, [ValidateSet('Nightly','PreRelease')][string]$Kind)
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
            $receipt.id -cne $dir.Name -or $receipt.kind -cnotin 'Nightly','PreRelease') {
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
