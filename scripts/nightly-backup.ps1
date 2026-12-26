<#
.SYNOPSIS
Preview by default. -Apply creates one validated Production backup per local
calendar day. -WithRetention also expires managed backup files after success.
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply, [switch]$WithRetention,
    [ValidatePattern('^([01][0-9]|2[0-3]):[0-5][0-9]$')][string]$ScheduledAt)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
. "$PSScriptRoot\backup-policy.ps1"
$config = Get-RmsEnvironment Production
$root = $config.BackupRoot
$now = Get-Date
$today = $now.ToString('yyyy-MM-dd',[Globalization.CultureInfo]::InvariantCulture)
$live = $Apply -and !$WhatIfPreference
$logs = 'D:\RMS-Logs\Production'
$completion = Join-Path $logs 'nightly-complete.txt'
$mode = if ($WithRetention) { 'retention' } else { 'backup' }
if ($live -and $ScheduledAt) {
    # Yesterday's repetition may fire after midnight. Never take today's backup early.
    if ($now.TimeOfDay -lt [TimeSpan]::ParseExact($ScheduledAt,'hh\:mm',[Globalization.CultureInfo]::InvariantCulture)) { return }
    # A success hint avoids rehashing large archives or rerunning retention every 15 minutes.
    # Only a scheduled no-op uses it. It never authorizes rotation or a database operation.
    if (Test-Path -LiteralPath $completion -PathType Leaf) {
        $hint = Get-Item -LiteralPath $completion -Force
        if ($hint.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected completion file.' }
        if ($hint.Length -lt 128 -and [IO.File]::ReadAllText($completion) -cmatch "^($($today)_\d\d-\d\d-\d\d-\d{3}) $mode$") {
            $folder = Join-Path $root $Matches[1]
            $missing = @('database.dump','uploads.tar.gz','images.txt','rms-backup.json' | Where-Object {
                !(Test-Path -LiteralPath (Join-Path $folder $_) -PathType Leaf)
            })
            if (!$missing.Count) { return }
        }
    }
}
$mutex = [Threading.Mutex]::new($false,"Global\RMS-deploy-$($config.ProjectName)")
$held = $false
$logging = $false
try {
    $held = $mutex.WaitOne(0)
    if (!$held) { throw 'Production deployment or nightly backup in progress.' }
    if ($live) {
        [void][IO.Directory]::CreateDirectory($logs)
        Assert-RmsDirectory $logs
        Start-Transcript -Path "$logs\backup-$today.log" -Append | Out-Null
        $logging = $true
    }
    if (Test-Path -LiteralPath "$logs\pending-release.json") { throw 'Production release pending. Review before backup.' }
    foreach ($path in $config.EnvFile,$config.ComposeFile,"$PSScriptRoot\backup.ps1") {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing prerequisite: $path" }
    }
    foreach ($dir in (Split-Path -Parent $root),$root) {
        if (Test-Path -LiteralPath $dir) { Assert-RmsDirectory $dir }
    }
    $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($root))
    if ($drive.AvailableFreeSpace -lt 10GB) { throw 'Less than 10 GiB free on the backup drive.' }
    $existing = @(Get-RmsProductionBackups -Root $root -Day $today | Where-Object {
        $_.Kind -eq 'Nightly' -and $_.Id.StartsWith($today + '_')
    })
    if ($existing.Count) {
        $folder = $existing[0].Folder
        Write-Host "Validated nightly backup already exists for $today."
    } else {
        Write-Host "Nightly Production backup to $root"
        if ($live -and $PSCmdlet.ShouldProcess($root,'Back up Production database and uploads')) {
            Assert-NightlyReady $config
            $output = & "$PSHOME\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (
                Join-Path $PSScriptRoot 'backup.ps1'
            ) -Environment Production
            $code = $LASTEXITCODE
            $output | ForEach-Object { Write-Host $_ }
            $locations = @($output | Where-Object { $_ -cmatch '^Location: ' })
            if ($code -or $locations.Count -ne 1) { throw "Nightly backup failed (exit $code). Retention skipped." }
            $folder = $locations[0].Substring(10).Trim()
            New-RmsBackupReceipt -Root $root -Folder $folder -Kind Nightly
            Write-Host "Nightly backup recorded: $folder"
        } elseif ($live) { return }
    }
    if ($WithRetention) {
        Invoke-RmsProductionRetention -Root $root -Apply:$live
        & "$PSScriptRoot\staging-retention.ps1" -BackupsOnly -Apply:$live
    }
    if ($live -and $ScheduledAt) {
        # Leave completion unset on USB failure. The next check reuses today's local backup.
        try { Invoke-ExternalBackup -Mode Nightly -Source $folder }
        catch { throw 'USB backup incomplete. Local backup retained. Check the drive and verify copies.' }
        $id = [IO.Path]::GetFileName($folder)
        if (!$id.StartsWith($today + '_')) { throw 'Backup date changed. Review before retrying.' }
        if (Test-Path -LiteralPath $completion) {
            if ((Get-Item -LiteralPath $completion -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Redirected completion file.'
            }
        }
        [IO.File]::WriteAllText($completion,"$id $mode")
    }
} catch {
    Write-Host "Nightly maintenance failed: $($_.Exception.Message)"
    throw
} finally {
    if ($held) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
    if ($logging) { Stop-Transcript | Out-Null }
}
