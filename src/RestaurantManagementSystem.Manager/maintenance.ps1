# Run from the selected installation. Never accept arbitrary commands or container names.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Status','Backup','Enable','Disable','Recover','Restart','Rollback','Logs')][string]$Action,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Previous
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = (Get-Location).ProviderPath
$scripts = Join-Path $root 'scripts'
$logs = if ($root -ieq 'C:\RMS') { 'C:\RMS-Logs\Production' } else { 'D:\RMS-Logs\Production' }
$taskName = 'RMS-Production-Backup'

function Get-CurrentVersion {
    $lines = @(Get-Content -LiteralPath "$root\.env" | Where-Object { $_ -match '^\s*(export\s+)?RMS_VERSION\s*=' })
    if ($lines.Count -ne 1 -or $lines[0] -cnotmatch '^RMS_VERSION=(\d+\.\d+\.\d+)$') { throw 'Configuration' }
    return $Matches[1]
}

function Get-BackupTask {
    $task = Get-ScheduledTask -TaskPath '\' -TaskName $taskName -ErrorAction Stop
    if (@($task.Actions).Count -ne 1 -or $task.Actions[0].WorkingDirectory -ne $root -or
        $task.Actions[0].Execute -ne "$PSHOME\powershell.exe" -or
        $task.Actions[0].Arguments -notmatch '-EncodedCommand ([a-zA-Z0-9+/=]+)$') { throw 'Task' }
    # Inspect, never execute, the existing per-installation launcher.
    $code = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($Matches[1]))
    if (!$code.Contains('& .\scripts\nightly-backup.ps1 -Apply') -or
        $code -notmatch "(?m)^\x24config = '(.+)' \| ConvertFrom-Json") { throw 'Task' }
    $pins = $Matches[1].Replace("''","'") | ConvertFrom-Json
    if ($pins.root -ne $root -or !$pins.hashes.'scripts\nightly-backup.ps1') { throw 'Task' }
    return $task
}

function Get-ServiceInfo([string]$Name) {
    $json = docker.exe inspect --type container "rms-$Name" 2>$null
    if ($LASTEXITCODE) { throw 'Container' }
    $c = ($json | ConvertFrom-Json)[0]
    $labels = $c.Config.Labels
    if ($labels.'com.docker.compose.project' -cne 'restaurantmanagementsystem' -or
        $labels.'com.docker.compose.service' -cne $Name -or
        $c.Id -cnotmatch '^[a-f0-9]{64}$' -or
        ($Name -ne 'db' -and $c.Config.Image -cne "rms-$Name`:$Version")) { throw 'Identity' }
    if ($Name -ne 'client') {
        $path = if ($Name -eq 'api') { '/app/wwwroot/uploads' } else { '/var/lib/postgresql/data' }
        $expected = if ($Name -eq 'api') { $config.UploadsVolume } else { $config.DatabaseVolume }
        $mounts = @($c.Mounts | Where-Object { $_.Destination -ceq $path })
        if ($mounts.Count -ne 1 -or $mounts[0].Type -ne 'volume' -or $mounts[0].Name -cne $expected) { throw 'Volume' }
    }
    return $c
}

function Get-Health($Container,[string]$Name) {
    if (!$Container.State.Running) { return 'Stopped' }
    if ($Name -eq 'client') {
        try {
            $response = Invoke-WebRequest -UseBasicParsing -TimeoutSec 4 -MaximumRedirection 0 -Uri 'http://localhost:8080/'
            if ($response.StatusCode -eq 200) { return 'Healthy' }
        } catch {}
        return 'Unreachable'
    }
    switch ($Container.State.Health.Status) {
        'healthy' { return 'Healthy' }
        'starting' { return 'Starting' }
        'unhealthy' { return 'Unhealthy' }
        default { return 'Unknown' }
    }
}

function Get-History {
    if (!(Test-Path -LiteralPath $config.BackupRoot)) { return }
    Assert-RmsDirectory (Split-Path -Parent $config.BackupRoot)
    Assert-RmsDirectory $config.BackupRoot
    $dirs = Get-ChildItem -LiteralPath $config.BackupRoot -Directory |
        Where-Object { $_.Name -cmatch '^\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}$' } |
        Sort-Object Name -Descending
    foreach ($dir in $dirs) {
        $kind = 'Incomplete'
        $size = 0
        try {
            Assert-RmsDirectory $dir.FullName
            foreach ($file in 'database.dump','uploads.tar.gz','images.txt') {
                $entry = Get-Item -LiteralPath (Join-Path $dir.FullName $file)
                if (!$entry.Length -or $entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid' }
                $size += $entry.Length
            }
            $receipt = Join-Path $dir.FullName 'rms-backup.json'
            if (Test-Path -LiteralPath $receipt) {
                $item = Get-Item -LiteralPath $receipt
                if ($item.Length -gt 8192 -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid' }
                $meta = Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
                if ($meta -is [array] -or $meta.schema -ne 1 -or $meta.environment -cne 'Production' -or
                    $meta.id -cne $dir.Name -or $meta.kind -cnotin 'PreRelease','Nightly','Manual') { throw 'Invalid' }
                foreach ($name in 'database.dump','uploads.tar.gz','images.txt') {
                    if ($meta.hashes.$name -notmatch '^[a-f0-9]{64}$') { throw 'Invalid' }
                }
                $kind = $meta.kind
            } else { $kind = 'Manual / untracked' }
        } catch { $kind = 'Incomplete' }
        [ordered]@{ Date=($dir.Name.Substring(0,10) + ' ' + $dir.Name.Substring(11,8).Replace('-',':'))
            Kind=$kind; Size=('{0:N2} MiB' -f ($size / 1MB)) }
    }
}

function Get-NightlyIssue([string]$Event) {
    switch -Regex ($Event) {
        'USB' { return 'Check the external backup drive and verify copies in Backup history.' }
        'Docker engine unavailable' { return 'Docker is unavailable. Check Docker Desktop and the signed-in account.' }
        'rms-db (unavailable|not healthy)' { return 'The Production database is missing or not healthy.' }
        'rms-api (unavailable|not healthy)' { return 'The Production API is missing or not healthy.' }
        'Production release pending' { return 'A Production release needs review before backup.' }
        'Less than 10 GiB' { return 'The backup drive needs at least 10 GiB free.' }
        'checksum mismatch|Invalid backup receipt|Unexpected backup contents' { return 'Backup validation failed. Preserve the files and investigate.' }
        'Nightly backup failed' { return 'Backup failed. Check Docker, container health and the local backup log.' }
        default { return 'Nightly maintenance failed. Review the local log and scheduled task.' }
    }
}

function Get-ImageRetentionSummary {
    $task = Get-ScheduledTask -TaskPath '\' -TaskName 'RMS-Image-Retention' -ErrorAction SilentlyContinue
    if (!$task) { return 'Not scheduled' }
    if ($task.Actions[0].WorkingDirectory -ine $root) { return 'Check task installation folder' }
    if ($task.State -eq 'Disabled') { return 'Disabled' }
    if ($task.State -eq 'Running') { return 'Running or waiting to retry' }
    $info = Get-ScheduledTaskInfo -InputObject $task -ErrorAction Stop
    if ($info.LastTaskResult -eq 267011) { return 'Enabled, first run pending' }
    $file = Get-Item -LiteralPath "$logs\image-retention-status.json" -ErrorAction SilentlyContinue
    if (!$file -or $file.LastWriteTime -lt $info.LastRunTime.AddSeconds(-2)) {
        if ($info.LastTaskResult) { return 'Last run failed. Review task history and approved script hashes.' }
        return 'No recent Production report. Check task scope and registration.'
    }
    if ($file.Length -gt 4096 -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Report' }
    $report = Get-Content -Raw -LiteralPath $file.FullName | ConvertFrom-Json
    $summary = switch ($report.status) {
        'Verified' { "Current and previous protected. Removed $([int]$report.removed) references across this run." }
        'MissingPrevious' { 'Skipped. Rollback images missing. Keep remaining images until the next verified update.' }
        'NoReceipt' { 'Skipped. No verified release receipt.' }
        'NoPrevious' { 'First release. No previous version yet.' }
        'Busy' { 'Maintenance busy. Check next retry.' }
        'Docker' { 'Docker failed. Check Desktop and retention logs.' }
        'Pending' { 'Paused for an incomplete deployment.' }
        default { 'Check retention logs and image identities.' }
    }
    $state = if ($info.LastTaskResult) { 'Failed' } else { 'Checked' }
    return "$state $($file.LastWriteTime.ToString('yyyy-MM-dd HH:mm'))   $summary"
}

function Get-Dashboard {
    $data = [ordered]@{ Docker='Offline'; Api='Unknown'; Client='Unknown'; Db='Unknown'
        Schedule='Unavailable'; Next='Check task registration'; Previous=''; Backups=@(); Pending=$false }
    try {
        $null = docker.exe info --format '{{.ServerVersion}}' 2>$null
        if (!$LASTEXITCODE) { $data.Docker='Running' }
    } catch {}
    if ($data.Docker -eq 'Running') {
        foreach ($name in 'api','client','db') {
            try { $data[$name] = Get-Health (Get-ServiceInfo $name) $name } catch { $data[$name]='Check setup' }
        }
    }
    try {
        $task = Get-BackupTask
        $info = Get-ScheduledTaskInfo -InputObject $task
        $data.Schedule = if ($task.State -eq 'Disabled') { 'Disabled' } elseif ($task.State -eq 'Running') { 'Running' } else { 'Enabled' }
        $data.Next = if ($data.Schedule -eq 'Disabled') { 'No scheduled run' } else { "Next check $($info.NextRunTime.ToString('g'))" }
        if ($info.LastTaskResult -ne 0 -and $task.State -ne 'Running') {
            if ($info.LastTaskResult -eq 267011) { $data.Next += '   |   No runs yet' }
            else {
                $data.BackupFailed = $true
                $data.BackupWarning = Get-NightlyIssue ''
                if ($info.LastRunTime) {
                    $day = $info.LastRunTime.ToString('yyyy-MM-dd',[Globalization.CultureInfo]::InvariantCulture)
                    $log = Get-Item -LiteralPath "$logs\backup-$day.log" -ErrorAction SilentlyContinue
                    if ($log -and $log.LastWriteTime -ge $info.LastRunTime -and !($log.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                        $failure = Get-Content -LiteralPath $log.FullName -Tail 60 |
                            Where-Object { $_ -like 'Nightly maintenance failed*' } | Select-Object -Last 1
                        $data.BackupWarning = Get-NightlyIssue $failure
                    }
                }
            }
        }
    } catch {}
    $data.Pending = Test-Path -LiteralPath "$logs\pending-release.json"
    try {
        $record = Read-RollbackSource Production $Version
        if ($data.Docker -eq 'Running' -and $record.migrationsBefore -and $record.migrationsBefore -ceq $record.migrationsAfter) {
            foreach ($service in 'api','client') {
                $tag = "rms-$service" + ':' + $record.previous
                $id = docker.exe image inspect --format '{{.Id}}' $tag 2>$null
                if ($LASTEXITCODE -or $id -cnotmatch '^sha256:[a-f0-9]{64}$' -or $id -cne $record.previousImages.$service) {
                    throw 'Previous image unavailable'
                }
            }
            $data.Previous=$record.previous
        }
    } catch {}
    try {
        $data.Backups = @(Get-History)
        $latest = $data.Backups | Where-Object { $_.Kind -eq 'Nightly' } | Select-Object -First 1
        $data.LastNightly = if ($latest) { "Last nightly backup   $($latest.Date)" } else { 'No nightly backup recorded' }
    } catch { $data.HistoryError=$true; $data.LastNightly='Backup history unavailable' }
    try { $data.Retention = Get-ImageRetentionSummary } catch { $data.Retention = 'Status unavailable. Check Windows Task Scheduler.' }
    return $data
}

function Get-LogAlert([string]$Line) {
    if ($Line -notmatch '^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)') { return }
    $timestamp = $Matches[1]
    if ($Line -match 'HTTP/[0-9.]+" (5\d\d) ') { return "$timestamp UTC   HTTP $($Matches[1])" }
    if ($Line -match '(?i)(?:^\S+\s+|\[|\s)(fail|error|fatal|panic|warn|warning|exception|critical)(?:\]|:|\s)') {
        return "$timestamp UTC   $($Matches[1].ToUpperInvariant())"
    }
}

function Get-Diagnostics {
    # Only return known event types, never arbitrary log lines, request data or stack traces.
    try {
        Get-ChildItem -LiteralPath $logs -File | Sort-Object LastWriteTime -Descending | ForEach-Object {
            if ($_.Name -cmatch '^(release|rollback)-(\d+\.\d+\.\d+)\.json$') {
                "$($_.LastWriteTime.ToString('g'))   $($Matches[1]) record   $($Matches[2])"
            } elseif ($_.Name -eq 'pending-release.json') { 'Pending deployment - inspect before continuing' }
            elseif ($_.Name -cmatch '^backup-\d{4}-\d\d-\d\d\.log$' -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                $tail = Get-Content -LiteralPath $_.FullName -Tail 60
                $event = $tail | Where-Object { $_ -match '^(Nightly maintenance failed|Nightly backup recorded|Validated nightly backup already exists)' } | Select-Object -Last 1
                if ($event -like 'Nightly maintenance failed*') {
                    "$($_.LastWriteTime.ToString('g'))   $(Get-NightlyIssue $event)"
                } elseif ($event) { "$($_.LastWriteTime.ToString('g'))   Nightly backup recorded" }
            }
        }
    } catch { 'Deployment records unavailable' }
    foreach ($name in 'api','client','db') {
        try {
            $container = Get-ServiceInfo $name
            # Windows PowerShell maps Docker stderr to ErrorRecord, including normal database logs.
            $ErrorActionPreference = 'Continue'
            $lines = @(docker.exe logs --timestamps --tail 200 $container.Id 2>&1)
            $ErrorActionPreference = 'Stop'
            if ($LASTEXITCODE) { throw 'Logs' }
            $events = @(foreach ($line in $lines) {
                $alert = Get-LogAlert "$line"
                if ($alert) { "$name   $alert" }
            })
            if ($events.Count) { $events | Select-Object -Last 20 } else { "$name - no matching errors in the last 200 lines" }
        } catch { "$name - logs unavailable" }
        finally { $ErrorActionPreference = 'Stop' }
    }
}

function Start-StoppedServices {
    # Validate the entire stack before starting even the first container.
    $services = @{}
    foreach ($name in 'db','api','client') {
        $item = Get-ServiceInfo $name
        if ($item.State.Status -notin 'running','exited','created','restarting' -or
            $item.Config.Labels.'com.docker.compose.project.working_dir' -ine $root -or
            ($name -eq 'db' -and $item.Config.Image -cne 'postgres:16-alpine')) { throw 'Unsafe target' }
        $services[$name] = $item.Id
    }
    foreach ($name in 'db','api','client') {
        $deadline = [datetime]::UtcNow.AddSeconds(65)
        $started = $false
        while ($true) {
            $item = Get-ServiceInfo $name
            if ($item.Id -cne $services[$name]) { throw 'Container changed' }
            if ($item.State.Status -in 'exited','created') {
                if ($started) { throw 'Service exited' }
                $null = docker.exe start $item.Id
                if ($LASTEXITCODE) { throw 'Start failed' }
                $started = $true
            } elseif ($item.State.Status -eq 'running' -and (Get-Health $item $name) -eq 'Healthy') {
                break
            }
            if ([datetime]::UtcNow -ge $deadline) { throw 'Health timeout' }
            Start-Sleep -Seconds 2
        }
    }
    foreach ($name in 'db','api','client') {
        $item = Get-ServiceInfo $name
        if ($item.Id -cne $services[$name] -or (Get-Health $item $name) -ne 'Healthy') { throw 'Check health' }
    }
}

function Restart-Applications {
    if ((Get-Health (Get-ServiceInfo db) db) -ne 'Healthy') { throw 'Database' }
    $api = Get-ServiceInfo api
    $client = Get-ServiceInfo client
    $null = docker.exe restart $api.Id $client.Id
    if ($LASTEXITCODE) { throw 'Restart' }
    for ($i=0; $i -lt 30; $i++) {
        if ((Get-Health (Get-ServiceInfo api) api) -eq 'Healthy' -and
            (Get-Health (Get-ServiceInfo client) client) -eq 'Healthy') { return }
        Start-Sleep -Seconds 2
    }
    throw 'Health'
}

function Invoke-Maintenance {
    if ((Get-CurrentVersion) -cne $Version) { throw 'Version' }
    if ($Action -eq 'Status') { return Get-Dashboard }
    if ($Action -eq 'Logs') { return @{ Events=@(Get-Diagnostics) } }
    if ($Action -eq 'Rollback') {
        # The deployer owns the mutex, preflight, confirmation, backup and switch.
        $record = Read-RollbackSource Production $Version
        if (!$Previous -or $Previous -cne $record.previous) { throw 'Target' }
        $result = @(& "$scripts\deploy.ps1" -Environment Production -Version $Previous -ManualRollback -UseExistingImages -ManagerRollbackFrom $Version -PassThru)
        if ($result -contains 'Cancelled') { return @{ Result='Cancelled' } }
        if ($result[-1].Version -cne $Previous -or (Get-CurrentVersion) -cne $Previous) { throw 'Rollback' }
        return @{ Result='Rollback' }
    }
    $mutex = [Threading.Mutex]::new($false,"Global\RMS-deploy-$($config.ProjectName)")
    $held = $false
    try {
        $held = $mutex.WaitOne(0)
        if (!$held -or (Get-CurrentVersion) -cne $Version -or (Test-Path -LiteralPath "$logs\pending-release.json")) { throw 'Busy' }
        switch ($Action) {
            'Backup' {
                $null = Get-ServiceInfo db
                $null = Get-ServiceInfo api
                $output = @(& "$scripts\backup.ps1" -Environment Production 6>&1)
                $paths = @($output | ForEach-Object { if ("$_" -match '^Location: (.+)$') { $Matches[1] } })
                if ($paths.Count -ne 1 -or [IO.Path]::GetDirectoryName($paths[0]) -cne $config.BackupRoot) { throw 'Location' }
                # Older installed kits do not understand Manual receipts.
                if (Get-Command Read-PortableBackup -CommandType Function -ErrorAction SilentlyContinue) {
                    New-RmsBackupReceipt -Root $config.BackupRoot -Folder $paths[0] -Kind Manual
                } else { $null = Get-RmsBackupHashes $paths[0] }
            }
            'Recover' { Start-StoppedServices }
            'Restart' { Restart-Applications }
            { $_ -in 'Enable','Disable' } {
                $task = Get-BackupTask
                if ($task.State -eq 'Running') { throw 'Running' }
                if ($Action -eq 'Enable') { $null = Enable-ScheduledTask -InputObject $task }
                else { $null = Disable-ScheduledTask -InputObject $task }
                if (((Get-BackupTask).State -eq 'Disabled') -ne ($Action -eq 'Disable')) { throw 'Schedule' }
            }
            default { throw 'Action' }
        }
        return @{ Result=$Action }
    } finally {
        if ($held) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}

try {
    . "$scripts\environment.ps1"
    . "$scripts\backup-policy.ps1"
    . "$scripts\rollback-policy.ps1"
    $config = Get-RmsEnvironment Production
    if ($config.ProjectPath -ne $root -or $config.ProjectName -cne 'restaurantmanagementsystem') { throw 'Root' }
    $payload = Invoke-Maintenance
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    Write-Output ('RMS-DATA ' + ($payload | ConvertTo-Json -Depth 5 -Compress))
} catch {
    # Never forward raw exception text or the command line to the dashboard.
    $code = switch -Exact ($_.Exception.Message) {
        'Busy' { 'Busy' }
        'Version' { 'Version' }
        'Container' { 'Container' }
        'Volume' { 'Volume' }
        'Identity' { 'Identity' }
        'Unsafe target' { 'Identity' }
        'Container changed' { 'Identity' }
        'Service exited' { 'Exited' }
        'Start failed' { 'Start' }
        'Health timeout' { 'Health' }
        'Check health' { 'Health' }
        default { 'Unknown' }
    }
    Write-Output "RMS-FAILED $code"
    exit 1
}
