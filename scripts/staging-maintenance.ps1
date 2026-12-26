# Developer Manager only. No environment, path, command or container arguments from the UI.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Inspect','Backup','Verify','Images','Backups','Recover','Restart','Sandboxes','RemoveSandbox')][string]$Action,
    [ValidatePattern('\A[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{2}-[0-9]{2}-[0-9]{2}-[0-9]{3}\z')][string]$BackupId,
    [ValidatePattern('\Arms-recovery-[a-f0-9]{32}\z')][string]$SandboxId,
    [switch]$KeepSandbox,
    [ValidatePattern('\A[A-F0-9]{64}\z')][string]$Approval
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
$target = Get-RmsEnvironment Staging
function Report([string]$Message) { Write-Output "RMS|$Message" }
function DockerRead {
    $result = & docker.exe @args
    if ($LASTEXITCODE) { throw 'Docker command failed.' }
    return $result
}
function Check-Folder([string]$Path) {
    if ((Get-Item -Force -LiteralPath $Path).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Redirected storage.'
    }
}
function Read-Service([string]$Service) {
    $name = "rms-staging-$Service-1"
    $item = (DockerRead container inspect $name | ConvertFrom-Json)[0]
    $labels = $item.Config.Labels
    $expected = if ($Service -eq 'db') { 'postgres:16-alpine' } else { "rms-$Service-staging" + ":$version" }
    if ($item.Id -cnotmatch '\A[a-f0-9]{64}\z' -or $item.Name -cne "/$name" -or
        $labels.'com.docker.compose.project' -cne 'rms-staging' -or
        $labels.'com.docker.compose.service' -cne $Service -or $item.Config.Image -cne $expected) {
        throw 'Unexpected Staging identity.'
    }
    if ($Service -ne 'client') {
        $volume = if ($Service -eq 'db') { $target.DatabaseVolume } else { $target.UploadsVolume }
        $dest = if ($Service -eq 'db') { '/var/lib/postgresql/data' } else { '/app/wwwroot/uploads' }
        if (@($item.Mounts | Where-Object { $_.Type -ceq 'volume' -and $_.Name -ceq $volume -and $_.Destination -ceq $dest }).Count -ne 1) {
            throw 'Unexpected Staging storage.'
        }
    }
    return $item
}
function Wait-ServiceReady([string]$Service,[string]$Id) {
    $until = [datetime]::UtcNow.AddSeconds(100)
    do {
        $item = Read-Service $Service
        if ($item.Id -cne $Id) { throw 'Container changed.' }
        if ($item.State.Status -eq 'running') {
            if ($Service -eq 'client') {
                try {
                    if ((Invoke-WebRequest -Uri 'http://127.0.0.1:8081/' -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 3).StatusCode -eq 200) { return }
                } catch { }
            } elseif ($item.State.Health.Status -eq 'healthy') { return }
        }
        Start-Sleep -Seconds 2
    } while ([datetime]::UtcNow -lt $until)
    throw 'Readiness timeout.'
}
function Show-Storage {
    foreach ($row in (DockerRead system df --format '{{.Type}}|{{.Size}}|{{.Reclaimable}}')) {
        if ($row -cmatch '^([a-zA-Z ]+)\|([0-9.a-zA-Z ]+)\|([0-9.a-zA-Z ()%]+)$') {
            Report "Engine  $($Matches[1])   $($Matches[2])   reclaimable $($Matches[3])"
        }
    }
    foreach ($row in (DockerRead image ls --format '{{.Repository}}:{{.Tag}}|{{.Size}}|{{.ID}}')) {
        if ($row -cmatch '^(rms-(api|client)-staging:[0-9]+\.[0-9]+\.[0-9]+)\|([0-9.a-zA-Z ]+)\|([a-f0-9]+)$') {
            Report "Image   $($Matches[1])   $($Matches[3])   $($Matches[4])"
        }
    }
}
function Invoke-RecoveryTest {
    # Only remove resources created by this successful test, using their exact UUID and labels.
    $sandbox = ''
    $success = $false
    & "$PSScriptRoot\restore.ps1" -Environment Staging -BackupId $BackupId 6>&1 | ForEach-Object {
        $line = "$_"
        if ($line -cmatch '^Recovery resources retained for review: (rms-recovery-[a-f0-9]{32})-db, \1-data, \1-uploads$') {
            $sandbox = $Matches[1]
            Report "Sandbox $sandbox"
        }
        if ($line -cmatch '^Recovery verified: \d+ tables, \d+ migrations, \d+ files\.$') {
            $success = $true
            Report $line
        }
        if ($line -match '^\[[1-5]/5\]') { Report $line }
    }
    if (!$success -or !$sandbox) { throw 'Recovery incomplete.' }
    if ($KeepSandbox) { Report "Kept $sandbox for review."; return }
    $verified = @(Get-SandboxIdentity $sandbox)
    Remove-TestSandbox $sandbox $verified
}

function Get-SandboxIdentity([string]$Prefix) {
    if ($Prefix -cnotmatch '\Arms-recovery-[a-f0-9]{32}\z') { throw 'Sandbox name invalid.' }
    $db = (DockerRead container inspect "$Prefix-db" | ConvertFrom-Json)[0]
    if ($db.Config.Labels.purpose -cne 'rms-recovery-test' -or $db.HostConfig.NetworkMode -cne 'none' -or
        $db.Config.Image -cne 'postgres:16-alpine' -or !$db.State.Running -or
        $db.Id -cnotmatch '\A[a-f0-9]{64}\z' -or $db.Name -cne "/$Prefix-db" -or
        @($db.Mounts).Count -ne 2) { throw 'Sandbox changed.' }
    $identity = @($db.Id)
    foreach ($v in "$Prefix-data","$Prefix-uploads") {
        $dest = if ($v -ceq "$Prefix-data") { '/var/lib/postgresql/data' } else { '/restored' }
        $disk = (DockerRead volume inspect $v | ConvertFrom-Json)[0]
        $owners = @(DockerRead ps -aq --no-trunc --filter "volume=$v")
        if ($disk.Name -cne $v -or $disk.Labels.purpose -cne 'rms-recovery-test' -or
            $disk.Driver -cne 'local' -or $disk.Options -or $owners.Count -ne 1 -or $owners[0] -cne $db.Id -or
            @($db.Mounts | Where-Object { $_.Type -ceq 'volume' -and $_.Name -ceq $v -and $_.Destination -ceq $dest }).Count -ne 1) {
            throw 'Sandbox storage changed.'
        }
        $identity += $disk.CreatedAt
    }
    foreach ($file in 'database.dump','uploads.tar.gz') {
        $line = DockerRead exec $db.Id sha256sum "/backup/$file"
        if ($line -isnot [string] -or $line -cnotmatch '^([a-f0-9]{64})\s+' -or $Matches[1] -ne $archiveHashes[$file]) {
            throw 'Sandbox archives differ.'
        }
        $identity += $archiveHashes[$file]
    }
    return $identity
}

function Remove-TestSandbox([string]$Prefix,[string[]]$Expected) {
    $now = @(Get-SandboxIdentity $Prefix)
    if (($now -join '|') -cne ($Expected -join '|')) { throw 'Sandbox changed.' }
    DockerRead container rm -f $now[0] | Out-Null
    DockerRead volume rm "$Prefix-data" "$Prefix-uploads" | Out-Null
    Report "Removed verified sandbox $Prefix"
}

$locks = @()
try {
    if (!(Get-Command Get-FileHash -ErrorAction SilentlyContinue)) { throw 'Hash module unavailable.' }
    if ((DockerRead context inspect --format '{{.Endpoints.docker.Host}}') -cne 'npipe:////./pipe/dockerDesktopLinuxEngine') {
        throw 'Local Docker Desktop required.'
    }
    if ($Action -eq 'Inspect') { Show-Storage; return }
    # Same lock order as image-retention.ps1. The nested previews run on this thread.
    $projects = @('rms-staging')
    if ($Action -eq 'Images') { $projects = @('restaurantmanagementsystem','rms-staging') }
    foreach ($project in $projects) {
        $lock = [Threading.Mutex]::new($false,"Global\RMS-deploy-$project")
        if (!$lock.WaitOne(0)) { $lock.Dispose(); throw 'Maintenance active.' }
        $locks += $lock
    }
    if (Test-Path -LiteralPath 'D:\RMS-Logs\Staging\pending.json') { throw 'Pending deployment.' }
    $lines = @(Get-Content -LiteralPath $target.EnvFile | Where-Object { $_ -match '^RMS_VERSION=' })
    if ($lines.Count -ne 1 -or $lines[0] -cnotmatch '^RMS_VERSION=([0-9]+\.[0-9]+\.[0-9]+)$') { throw 'Version missing.' }
    $version = $Matches[1]
    $plan = @()
    $identity = @($Action,$version)
    $containers = @{}
    $tagIds = @{}
    if ($Action -in 'Verify','Backup','Backups','Sandboxes','RemoveSandbox') {
        foreach ($path in 'D:\RMS-Backups',$target.BackupRoot) {
            if (Test-Path -LiteralPath $path) { Check-Folder $path }
        }
    }
    if ($Action -in 'Recover','Restart','Backup') {
        foreach ($service in 'db','api','client') {
            $item = Read-Service $service
            $containers[$service] = $item.Id
            $identity += $item.Id,$item.State.Status
            if ($Action -eq 'Recover') {
                if ($item.State.Status -in 'exited','created') { $plan += "Start stopped Staging $service" }
                elseif ($item.State.Status -ne 'running') { throw 'Unexpected container state.' }
            } elseif (!$item.State.Running) { throw 'Recover stopped services first.' }
        }
        if ($Action -eq 'Restart') { $plan += 'Restart Staging API and frontend only. Brief downtime.' }
        if ($Action -eq 'Backup') { $plan += 'Create and validate a Staging database and uploads backup.' }
    }
    if ($Action -eq 'Images') {
        $output = & "$PSScriptRoot\image-retention.ps1" -Environment Staging 6>&1
        foreach ($line in $output) {
            if ("$line" -cmatch '^Candidate (rms-(api|client)-staging:[0-9]+\.[0-9]+\.[0-9]+)$') {
                $tag = $Matches[1]
                $id = DockerRead image inspect --format '{{.Id}}' $tag
                if ($id -cnotmatch '^sha256:[a-f0-9]{64}$') { throw 'Image changed.' }
                $identity += $id
                $tagIds[$tag] = $id
                $plan += $tag
            }
            if ("$line" -match '^Staging keep [0-9.]+ and [0-9.]+') { Report "$line" }
        }
    }
    if ($Action -eq 'Backups') {
        $output = & "$PSScriptRoot\staging-retention.ps1" -BackupsOnly 6>&1
        foreach ($line in $output) {
            if ("$line" -cmatch '^Expired Staging backup: D:\\RMS-Backups\\Staging\\([0-9]{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3})$') {
                $plan += $Matches[1]
            }
        }
    }
    if ($Action -in 'Verify','Sandboxes','RemoveSandbox') {
        if (!$BackupId) { throw 'Choose a backup.' }
        & "$PSScriptRoot\restore.ps1" -Environment Staging -BackupId $BackupId -WhatIf 6>&1 | Out-Null
        $archiveHashes = @{}
        foreach ($file in 'database.dump','uploads.tar.gz') {
            $archiveHashes[$file] = (Get-FileHash -LiteralPath (Join-Path $target.BackupRoot "$BackupId\$file") -Algorithm SHA256).Hash
            $identity += $archiveHashes[$file]
        }
        if ($Action -eq 'Sandboxes') {
            $names = @(DockerRead ps -a --filter 'label=purpose=rms-recovery-test' --format '{{.Names}}')
            $skipped = 0
            foreach ($name in $names) {
                if ($name -cnotmatch '^(rms-recovery-[a-f0-9]{32})-db$') { continue }
                $prefix = $Matches[1]
                try { $null = Get-SandboxIdentity $prefix; Report "Match $prefix" }
                catch { $skipped++ }
            }
            if ($skipped) { Report "Skipped $skipped stopped, unmatched or unverified sandbox(es)." }
            return
        }
        if ($Action -eq 'RemoveSandbox') {
            $verified = @(Get-SandboxIdentity $SandboxId)
            $identity += $verified
            $plan += "$SandboxId-db","$SandboxId-data","$SandboxId-uploads"
        } elseif ($KeepSandbox) {
            $plan += "Test $BackupId offline. Keep the sandbox for review."
        } else { $plan += "Test $BackupId offline. Remove only this test sandbox after success." }
    }
    if (!$plan.Count) { Report 'Nothing eligible. No changes.'; return }
    if (!$Approval) { foreach ($entry in $plan) { Report "Plan $entry" } }
    $hash = [Security.Cryptography.SHA256]::Create()
    try {
        $token = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes(
            (($identity + $plan) -join '|')))).Replace('-','')
    } finally { $hash.Dispose() }
    if (!$Approval) { Report "Review $token"; return }
    if ($Approval -cne $token) { throw 'Plan changed.' }
    switch ($Action) {
        'Backup' {
            & "$PSScriptRoot\backup.ps1" -Environment Staging 6>&1 | ForEach-Object {
                if ("$_" -match '^(\[[1-5]/5\]|Location: D:\\RMS-Backups\\Staging\\)') { Report "$_" }
            }
            Report 'Backup validated.'
        }
        'Verify' { Invoke-RecoveryTest }
        'RemoveSandbox' { Remove-TestSandbox $SandboxId $verified }
        'Images' {
            foreach ($tag in $plan) {
                if ((DockerRead image inspect --format '{{.Id}}' $tag) -cne $tagIds[$tag]) { throw 'Image changed.' }
                DockerRead image rm --no-prune $tag | Out-Null
                Report "Removed $tag"
            }
        }
        'Backups' {
            & "$PSScriptRoot\staging-retention.ps1" -BackupsOnly -Apply 6>&1 | Out-Null
            Report 'Expired managed Staging backups removed.'
        }
        default {
            foreach ($service in 'db','api','client') {
                $id = $containers[$service]
                if ($Action -eq 'Recover' -and $plan -contains "Start stopped Staging $service") {
                    Report "Starting Staging $service"
                    DockerRead start $id | Out-Null
                } elseif ($Action -eq 'Restart' -and $service -ne 'db') {
                    Report "Restarting Staging $service"
                    DockerRead restart $id | Out-Null
                }
                Wait-ServiceReady $service $id
                Report "Ready $service"
            }
        }
    }
} catch {
    $reason = switch -Regex ($_.Exception.Message) {
        'Hash module|Get-FileHash' { 'Windows PowerShell hashing is unavailable. Check Microsoft.PowerShell.Utility.'; break }
        'backup metadata|Invalid backup file|Choose a backup|regular directory' { 'Select a complete local Staging backup with all three files.'; break }
        'checksum|SHA-256|archive failed' { 'Archive validation failed. Keep the partial backup and inspect disk space.'; break }
        'migration' { 'Migration mismatch. Use the checkout matching this backup.'; break }
        'Docker command failed|Local Docker Desktop' { 'Check the desktop-linux engine and Staging containers.'; break }
        'Redirected|Unexpected backup' { 'Unsafe backup path or contents. Inspect the backup directory.'; break }
        'missing protected|missing or changed protected|unhealthy' { 'Check Staging health and rollback images before cleanup.'; break }
        '^Plan changed|^Image changed' { 'Plan changed. Preview again.'; break }
        '^Maintenance active|^Pending deployment' { 'Deployment active or incomplete. Check Activity.'; break }
        '^Unexpected Staging|^Container changed' { 'Container identity or mounted volume differs. Inspect Staging.'; break }
        '^Readiness timeout' { 'Service did not become healthy. Inspect Staging and refresh.'; break }
        '^Recover stopped' { 'Use Recover services first.'; break }
        '^Sandbox|^Recovery incomplete' { 'Check the isolated recovery resources before retrying.'; break }
        default { 'Check Docker Desktop, Staging files and available disk space.' }
    }
    Report "Stopped. $reason"
    throw
} finally {
    foreach ($lock in $locks) { $lock.ReleaseMutex(); $lock.Dispose() }
}
