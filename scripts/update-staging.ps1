<#
.SYNOPSIS
Check the latest successful master build and deploy only to Staging.
Preview by default. -Apply permits changes. -Resume acknowledges a previous
failed attempt after manual inspection of migrations, containers and backups.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [switch]$Apply,
    [switch]$Resume,
    [ValidateRange(1,120)][int]$PullTimeoutMinutes = 30
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
$target = Get-RmsEnvironment Staging
$repo = 'BakhtiyorSharipov/RestaurantManagementSystem'
$apiRoot = "https://api.github.com/repos/$repo"
$logRoot = 'D:\RMS-Logs\Staging'
$pending = Join-Path $logRoot 'pending.json'
$live = $Apply -and !$WhatIfPreference

function Get-ReadyCommit {
    $run = (Invoke-RestMethod -UseBasicParsing -TimeoutSec 25 -Uri (
        "$apiRoot/actions/workflows/ci.yml/runs?branch=master&event=push&per_page=1"
    )).workflow_runs | Select-Object -First 1
    if (!$run -or $run.head_branch -cne 'master' -or $run.event -cne 'push' -or
        $run.head_sha -cnotmatch '^[a-f0-9]{40}$' -or $run.head_repository.full_name -cne $repo) {
        throw 'Unexpected GitHub CI response.'
    }
    if ($run.conclusion -ne 'success' -or $run.status -ne 'completed') {
        Write-Host "No update. Master CI is $($run.status) $($run.conclusion)."
        return
    }
    $head = Invoke-RestMethod -UseBasicParsing -TimeoutSec 25 -Uri "$apiRoot/commits/master"
    if ($head.sha -cne $run.head_sha) { Write-Host 'Waiting for CI on current master.'; return }
    return $run.head_sha
}

function Invoke-StagingDocker {
    $output = & docker.exe @args
    if ($LASTEXITCODE -ne 0) { throw "Docker $($args[0]) failed (exit $LASTEXITCODE)." }
    return $output
}

function Invoke-MonitoredPulls {
    param([System.Collections.IDictionary]$Requests, [int]$TimeoutSeconds)
    $workers = @()
    try {
        foreach ($service in $Requests.Keys) {
            $info = $Requests[$service]
            $info.UseShellExecute = $false
            $info.CreateNoWindow = $true
            $info.RedirectStandardOutput = $true
            $info.RedirectStandardError = $true
            Write-Host "Pulling Staging $service (limit $TimeoutSeconds seconds)..."
            $process = [Diagnostics.Process]::Start($info)
            $worker = @{Name=$service; Process=$process; Timer=[Diagnostics.Stopwatch]::StartNew()
                Heartbeat=15; Layers=@{}; Completed=0; Done=$false}
            $workers += $worker
            # Drain both streams immediately. Never print raw registry errors or signed URLs.
            $worker.Errors = $process.StandardError.ReadToEndAsync()
            $worker.Line = $process.StandardOutput.ReadLineAsync()
        }
        do {
            $waiting = $false
            foreach ($worker in $workers) {
                if ($worker.Done) { continue }
                $service = $worker.Name
                $process = $worker.Process
                $elapsed = [int][Math]::Floor($worker.Timer.Elapsed.TotalSeconds)
                if ($elapsed -ge $TimeoutSeconds) {
                    throw "Staging $service pull timed out after $TimeoutSeconds seconds. Check Docker before retrying."
                }
                while ($worker.Line -and $worker.Line.IsCompleted) {
                    $message = $worker.Line.GetAwaiter().GetResult()
                    if ($null -eq $message) { $worker.Line = $null; break }
                    if ($message -match '^([a-f0-9]{12,64}): (.+)$') {
                        $id = $Matches[1]
                        $state = $Matches[2]
                        if ($state -match '^(Pull complete|Already exists)') {
                            $worker.Layers.Remove($id)
                            $worker.Completed++
                        } elseif ($state -match '^Pulling fs layer' -or $worker.Layers.ContainsKey($id)) {
                            # Docker also reports config downloads that never emit a Pull complete event.
                            $worker.Layers[$id] = $state
                        }
                    }
                    if ($message) { Write-Host "[$service] $message" }
                    $worker.Line = $process.StandardOutput.ReadLineAsync()
                }
                if ($worker.Line -or !$process.HasExited) {
                    $waiting = $true
                    if ($elapsed -ge $worker.Heartbeat) {
                        $remaining = ($worker.Layers.Keys | Sort-Object) -join ', '
                        if (!$remaining) { $remaining = 'waiting for Docker' }
                        Write-Host "[$service] Elapsed $elapsed seconds. Completed layers: $($worker.Completed). Pending: $remaining"
                        $worker.Heartbeat = $elapsed + 15
                    }
                    continue
                }
                if ($process.ExitCode -ne 0) {
                    $details = $worker.Errors.GetAwaiter().GetResult()
                    $hint = if ($details -match 'denied|unauthorized') { 'Check GHCR access.' }
                            elseif ($details -match 'timeout|network|connection') { 'Check the network connection.' }
                            else { 'Check Docker Desktop and available space.' }
                    throw "Staging $service pull failed (exit $($process.ExitCode)). $hint"
                }
                $worker.Done = $true
                Write-Host "[$service] Pull completed in $([math]::Round($worker.Timer.Elapsed.TotalSeconds,1)) seconds."
            }
            if ($waiting) { Start-Sleep -Milliseconds 150 }
        } while ($waiting)
    } finally {
        # A failed pair must not leave the sibling CLI running or change either release tag.
        foreach ($worker in $workers) {
            $process = $worker.Process
            try {
                if (!$process.HasExited) { $process.Kill(); [void]$process.WaitForExit(5000) }
            } finally { $process.Dispose() }
        }
    }
}

function Get-PinnedReference([string]$Service, [string]$Commit) {
    $image = "ghcr.io/bakhtiyorsharipov/rms-$Service"
    $info = Invoke-StagingDocker buildx imagetools inspect "${image}:sha-$Commit"
    $digests = @($info | Where-Object { $_ -cmatch '^Digest:\s+sha256:[0-9a-f]{64}\s*$' })
    if ($digests.Count -ne 1 -or !($info -match 'Platform:\s+linux/amd64\b')) {
        throw "Missing or ambiguous $Service manifest."
    }
    return "$image@$($digests[0] -replace '^Digest:\s+','' -replace '\s+$','')"
}

function Get-NextVersion([string]$Version) {
    if ($Version -notmatch '^([0-9]+\.[0-9]+)\.([0-9]+)$') { throw 'Invalid Staging version.' }
    return "$($Matches[1]).$([int]$Matches[2] + 1)"
}

# Do not immediately reinstall a build the operator rolled back. Keep the
# original receipts and allocate a fresh version for a later master commit.
function Get-StagingTargetVersion([string]$CurrentVersion,[string]$Commit) {
    $nextVersion = Get-NextVersion $CurrentVersion
    while (Test-Path -LiteralPath "$logRoot\release-$nextVersion.json") {
        $path = "$logRoot\rollback-$nextVersion.json"
        if (!(Test-Path -LiteralPath $path)) { throw "Unreconciled release $nextVersion." }
        $rollback = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
        $rejected = Get-Content -Raw -LiteralPath "$logRoot\release-$nextVersion.json" | ConvertFrom-Json
        if ($rollback.environment -cne 'Staging' -or $rollback.from -cne $nextVersion -or
            $rollback.to -cne $CurrentVersion -or $rejected.previous -cne $CurrentVersion -or
            $rejected.version -cne $nextVersion -or $rollback.rejectedCommit -cne $rejected.commit -or
            $rollback.rejectedCommit -cnotmatch '\A[a-f0-9]{40}\z') { throw 'Inconsistent rollback record.' }
        if ($rollback.rejectedCommit -ceq $Commit) {
            Write-Host "Skipping rolled-back commit $Commit."
            return
        }
        $nextVersion = Get-NextVersion $nextVersion
    }
    return $nextVersion
}

function Assert-StagingSpace {
    foreach ($drive in @($env:SystemDrive,'D:') | Select-Object -Unique) {
        if ([IO.DriveInfo]::new($drive).AvailableFreeSpace -lt 10GB) { throw "Low space on $drive" }
    }
}

function Invoke-StagingRelease([string]$Version, [switch]$Preview) {
    $deploy = Join-Path $PSScriptRoot 'deploy.ps1'
    if ($Preview) {
        & $deploy -Environment Staging -Version $Version -WhatIf -PreviewRegistryImages
    } else {
        & $deploy -Environment Staging -Version $Version -UseExistingImages -PassThru
    }
}

function Invoke-StagingUpdate {
    if ((Test-Path -LiteralPath $pending) -and !$Resume) {
        throw "Previous attempt incomplete. Inspect $pending and deployment state before -Resume."
    }
    $sha = Get-ReadyCommit
    if (!$sha) { return }
    $lines = @(Get-Content -LiteralPath $target.EnvFile | Where-Object { $_ -match '^RMS_VERSION=' })
    if ($lines.Count -ne 1) { throw 'Expected one Staging version.' }
    $current = $lines[0].Substring(12).Trim()
    $next = Get-StagingTargetVersion $current $sha
    if (!$next) { return }
    if (Test-Path -LiteralPath $pending) {
        $attempt = Get-Content -Raw -LiteralPath $pending | ConvertFrom-Json
        if ($attempt.commit -cne $sha -or $attempt.version -cne $next -or $attempt.previous -cne $current) {
            throw 'Pending attempt differs from the proposed release. Reconcile manually.'
        }
    }
    $services = @('api','client')
    $refs = @{}
    $tags = @{}
    $existing = @{}
    $already = 0
    foreach ($service in $services) {
        $base = $target[$service + 'Image']
        $container = $target[$service + 'Container']
        $running = Invoke-StagingDocker inspect --format '{{.Config.Image}}' $container
        if ($running -cne "${base}:$current") { throw "Unexpected running $service version." }
        $labels = Invoke-StagingDocker inspect --format '{{json .Config.Labels}}' $container | ConvertFrom-Json
        if ($labels.'com.docker.compose.project' -cne 'rms-staging') { throw 'Unexpected project.' }
        if ($labels.'org.opencontainers.image.revision' -ceq $sha) { $already++ }
        $tags[$service] = "${base}:$next"
        $existing[$service] = Invoke-StagingDocker image ls --no-trunc -q $tags[$service]
    }
    if ($already -eq 2) {
        if (Test-Path -LiteralPath $pending) { throw 'Release running with pending marker. Inspect before reconciling manually.' }
        Write-Host "Staging $current already runs $sha."
        return
    }
    if ($already) { throw 'Mixed Staging revisions. Inspect manually.' }
    Assert-StagingSpace
    foreach ($service in $services) {
        $refs[$service] = Get-PinnedReference $service $sha
        if ($attempt -and $attempt.references.$service -cne $refs[$service]) {
            throw "The $service digest changed since the failed attempt."
        }
        Write-Host "$($refs[$service]) -> $($tags[$service])"
        if ($existing[$service] -and !$Resume) { throw "Local tag already exists: $($tags[$service])" }
    }
    Write-Host "Staging $current -> $next from master $sha"
    if (!$existing.api -and !$existing.client) {
        Invoke-StagingRelease $next -Preview
    }
    if (!$live -or !$PSCmdlet.ShouldProcess('rms-staging',"Pull and deploy $next")) { return }
    if (Test-Path -LiteralPath "$logRoot\release-$next.json") { throw 'Release number already recorded.' }
    $requests = [ordered]@{}
    foreach ($service in $services) {
        $requests[$service] = [Diagnostics.ProcessStartInfo]::new('docker.exe',"pull --platform linux/amd64 $($refs[$service])")
    }
    $pullTimer = [Diagnostics.Stopwatch]::StartNew()
    Invoke-MonitoredPulls $requests ($PullTimeoutMinutes * 60)
    Write-Host "Both pulls completed in $([math]::Round($pullTimer.Elapsed.TotalSeconds,1)) seconds total."
    $ids = @{}
    foreach ($service in $services) {
        $ref = $refs[$service]
        $meta = Invoke-StagingDocker image inspect $ref | ConvertFrom-Json
        $labels = $meta.Config.Labels
        if ($meta.Id -cnotmatch '^sha256:[0-9a-f]{64}$' -or
            $labels.'org.opencontainers.image.revision' -cne $sha -or
            $labels.'org.opencontainers.image.source' -cne "https://github.com/$repo" -or
            $meta.Os -ne 'linux' -or $meta.Architecture -ne 'amd64') { throw "Unexpected $service image." }
        $ids[$service] = $meta.Id
    }
    if ((Get-ReadyCommit) -cne $sha) { throw 'Master changed during download. Try again later.' }
    $record = [ordered]@{commit=$sha; version=$next; previous=$current; references=$refs; images=$ids}
    $record | ConvertTo-Json | Set-Content -LiteralPath $pending -Encoding UTF8
    foreach ($service in $services) {
        $tag = $tags[$service]
        $id = Invoke-StagingDocker image ls --no-trunc -q $tag
        if ($id -and $id -cne $ids[$service]) { throw "Refusing to replace $tag." }
        if (!$id) { Invoke-StagingDocker tag $refs[$service] $tag }
    }
    $result = Invoke-StagingRelease $next
    if ($result.Version -ne $next -or !$result.Backup) { throw 'Missing deployment receipt.' }
    $record['environment'] = 'Staging'
    $record['previousImages'] = $result.PreviousImages
    $record['migrationsBefore'] = $result.MigrationsBefore
    $record['migrationsAfter'] = $result.MigrationsAfter
    $record['backup'] = $result.Backup
    $record | ConvertTo-Json | Set-Content -LiteralPath $pending -Encoding UTF8
    [IO.File]::Move($pending,(Join-Path $logRoot "release-$next.json"))
    $script:requestRetention = $true
}

$script:requestRetention = $false
$mutex = [Threading.Mutex]::new($false,'Global\RMS-deploy-rms-staging')
$held = $false
$logging = $false
try {
    $held = $mutex.WaitOne(0)
    if (!$held) { throw 'Staging deployment already running.' }
    if ($live) {
        [IO.Directory]::CreateDirectory($logRoot) | Out-Null
        Start-Transcript -Path (Join-Path $logRoot "$(Get-Date -Format yyyy-MM-dd).log") -Append | Out-Null
        $logging = $true
    }
    Invoke-StagingUpdate
} finally {
    if ($held) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
    if ($logging) { Stop-Transcript | Out-Null }
}
if ($live -and $script:requestRetention) {
    try {
        . "$PSScriptRoot\image-policy.ps1"
        Request-RmsRetention Staging $target.ProjectPath
    } catch { Write-Warning 'Staging verified. Could not request image retention. Check the scheduled task.' }
}
