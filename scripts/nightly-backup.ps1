<#
.SYNOPSIS
Preview by default. -Apply creates one validated Production backup per local
calendar day. -WithRetention also expires managed backup files after success.
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply, [switch]$WithRetention)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
. "$PSScriptRoot\backup-policy.ps1"
$config = Get-RmsEnvironment Production
$root = $config.BackupRoot
$today = Get-Date -Format 'yyyy-MM-dd'
$live = $Apply -and !$WhatIfPreference
$mutex = [Threading.Mutex]::new($false,"Global\RMS-deploy-$($config.ProjectName)")
$held = $false
$logging = $false
try {
    $held = $mutex.WaitOne(0)
    if (!$held) { throw 'Production deployment or nightly backup in progress.' }
    if ($live) {
        $logs = 'D:\RMS-Logs\Production'
        [void][IO.Directory]::CreateDirectory($logs)
        Start-Transcript -Path "$logs\backup-$today.log" -Append | Out-Null
        $logging = $true
    }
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
        Write-Host "Validated nightly backup already exists for $today."
    } else {
        Write-Host "Nightly Production backup to $root"
        if ($live -and $PSCmdlet.ShouldProcess($root,'Back up Production database and uploads')) {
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
} catch {
    Write-Host "Nightly maintenance failed: $($_.Exception.Message)"
    throw
} finally {
    if ($held) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
    if ($logging) { Stop-Transcript | Out-Null }
}
