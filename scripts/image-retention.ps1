<#
.SYNOPSIS
Preview local RMS image retention. Only -Apply permits removal.
No backup, build cache, volume, registry or container deletion.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][ValidateSet('Production','Staging','Both')][string]$Environment,
    [switch]$Apply,
    [switch]$Scheduled
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
. "$PSScriptRoot\image-policy.ps1"

function Invoke-RetentionDocker {
    $output = & docker.exe --host $endpoint @args
    if ($LASTEXITCODE) { throw "Docker $($args[0]) $($args[1]) failed (exit $LASTEXITCODE). Retention stopped." }
    return $output
}

function Get-RmsImageInventory {
    $inventory = @{Tags=@{}; Digests=@{}; Used=@{}}
    $rows = Invoke-RetentionDocker image ls --no-trunc --digests --format '{{json .}}'
    foreach ($line in $rows) {
        $row = $line | ConvertFrom-Json
        if ($row.ID -cnotmatch '\Asha256:[a-f0-9]{64}\z') { throw 'Expected full Docker image IDs.' }
        if ($row.Tag -and $row.Tag -ne '<none>') {
            $inventory.Tags["$($row.Repository):$($row.Tag)"] = $row.ID
        } elseif ($row.Digest -cmatch '\Asha256:[a-f0-9]{64}\z') {
            $inventory.Digests["$($row.Repository)@$($row.Digest)"] = $row.ID
        }
    }
    $containers = @(Invoke-RetentionDocker ps -aq --no-trunc)
    if (!$containers.Count) { throw 'No containers found.' }
    $images = @(Invoke-RetentionDocker container inspect --format '{{.Image}}' @containers)
    if ($images.Count -ne $containers.Count) { throw 'Incomplete Docker container inventory.' }
    foreach ($id in $images) { $inventory.Used[$id] = $true }
    return $inventory
}

function Get-RmsRetentionState($Config, $Inventory) {
    $name = $Config.Name
    $root = "D:\RMS-Logs\$name"
    $marker = if ($name -eq 'Production') { 'pending-release.json' } else { 'pending.json' }
    if (Test-Path -LiteralPath "$root\$marker") { throw "Incomplete $name deployment." }
    $lines = @(Get-Content -LiteralPath $Config.EnvFile | Where-Object { $_ -match '^RMS_VERSION=' })
    if ($lines.Count -ne 1) { throw "Ambiguous $name version." }
    $current = $lines[0].Substring(12).Trim()
    foreach ($service in 'api','client','db') {
        $container = $Config[$service + 'Container']
        $info = (Invoke-RetentionDocker container inspect $container | ConvertFrom-Json)[0]
        if (!$info.State.Running -or $info.Config.Labels.'com.docker.compose.project' -cne $Config.ProjectName -or
            $info.Config.Labels.'com.docker.compose.service' -cne $service -or
            ($service -ne 'client' -and $info.State.Health.Status -cne 'healthy')) {
            throw "Unexpected or unhealthy $container."
        }
        if ($service -ne 'db') {
            $tag = "$($Config[$service + 'Image']):$current"
            if ($info.Config.Image -cne $tag -or $Inventory.Tags[$tag] -cne $info.Image) {
                throw "Running image does not match $tag."
            }
        }
    }
    $response = Invoke-WebRequest -UseBasicParsing -Uri $Config.FrontendUrl -TimeoutSec 10 -MaximumRedirection 0
    if ($response.StatusCode -ne 200) { throw "Unhealthy $name frontend." }
    $records = @{}
    if (Test-Path -LiteralPath $root) {
        foreach ($dir in 'D:\RMS-Logs',$root) {
            if ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected log folder.' }
        }
        foreach ($file in Get-ChildItem -LiteralPath $root -Filter 'release-*.json' -File) {
            if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected receipt.' }
            $r = Get-Content -Raw -LiteralPath $file.FullName | ConvertFrom-Json
            if ($r -is [array] -or $r.version -isnot [string] -or $r.version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+\z' -or
                $file.Name -cne "release-$($r.version).json" -or $r.commit -cnotmatch '\A[a-f0-9]{40}\z' -or
                ($name -eq 'Production' -and $r.environment -cne 'Production') -or
                ($r.environment -and $r.environment -cne $name)) { throw "Unexpected receipt: $($file.Name)" }
            foreach ($svc in 'api','client') {
                if ($r.images.$svc -isnot [string] -or $r.images.$svc -cnotmatch '\Asha256:[a-f0-9]{64}\z') {
                    throw "Invalid $svc ID in $($file.Name)."
                }
            }
            $records[$r.version] = $r
        }
    }
    return @{Environment=$name; Current=$current; Records=$records}
}

function Invoke-RetentionPass {
    $locks = @()
    try {
        $endpoint = docker.exe context inspect --format '{{.Endpoints.docker.Host}}'
        if ($LASTEXITCODE -or $endpoint -isnot [string] -or
            $endpoint -cnotmatch '\Anpipe:////\./pipe/(docker_engine|dockerDesktopLinuxEngine)\z' -or
            ($env:DOCKER_HOST -and $env:DOCKER_HOST -cne $endpoint)) {
            throw 'Image retention requires the local Windows Docker Desktop engine.'
        }
        # Always acquire in backup-task order. A GHCR reference can be shared.
        foreach ($name in 'Production','Staging') {
            $config = Get-RmsEnvironment $name
            $lock = [Threading.Mutex]::new($false,"Global\RMS-deploy-$($config.ProjectName)")
            if (!$lock.WaitOne(0)) { $lock.Dispose(); throw "$name maintenance active. Retry later." }
            $locks += $lock
            $marker = if ($name -eq 'Production') { 'pending-release.json' } else { 'pending.json' }
            if (Test-Path -LiteralPath "D:\RMS-Logs\$name\$marker") { throw "Incomplete $name deployment." }
        }
        $inventory = Get-RmsImageInventory
        $states = @(foreach ($name in 'Production','Staging') {
            if ($Environment -eq 'Both' -or $Environment -eq $name) {
                Get-RmsRetentionState (Get-RmsEnvironment $name) $inventory
            }
        })
        $plan = @(Get-RmsImagePlan $states $inventory $outcomes)
        Write-Host "Eligible local references: $($plan.Count)"
        foreach ($item in $plan) {
            $ref = $item.Reference
            Write-Host "Candidate $ref"
            if (!$Apply -or !$PSCmdlet.ShouldProcess($ref,'Remove expired local Docker reference')) { continue }
            $now = Get-RmsImageInventory
            if (!(Test-RmsImageCandidate $item $now)) { continue }
            $null = Invoke-RetentionDocker image rm --no-prune $ref
            $stats.Removed++
            Write-Host "Removed $ref"
        }
    } finally {
        foreach ($lock in $locks) { $lock.ReleaseMutex(); $lock.Dispose() }
    }
}

function Write-RetentionReport([string]$Failure) {
    foreach ($name in 'Production','Staging') {
        if ($Environment -notin 'Both',$name) { continue }
        $dir = "D:\RMS-Logs\$name"
        if (!(Test-Path -LiteralPath $dir -PathType Container)) { continue }
        $file = "$dir\image-retention-status.json"
        foreach ($path in 'D:\RMS-Logs',$dir,$file) {
            if ((Test-Path -LiteralPath $path) -and
                ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Redirected retention report path.'
            }
        }
        $status = if ($Failure) { $Failure } else { $outcomes[$name] }
        [ordered]@{status=$status; scope=$Environment; removed=$stats.Removed; attempts=$stats.Attempts;
            checkedUtc=[datetime]::UtcNow.ToString('o')} | ConvertTo-Json |
            Set-Content -LiteralPath $file -Encoding UTF8
    }
}

$stats = @{Removed=0;Attempts=0}
$outcomes = @{}
$automatic = $Scheduled -and $Apply -and !$WhatIfPreference
try {
    Invoke-RetentionAttempts -Scheduled:$automatic -Run {
        $stats.Attempts++
        $outcomes.Clear()
        Invoke-RetentionPass
    }
} catch {
    if ($automatic) {
        $code = switch -Regex ($_.Exception.Message) {
            'maintenance active' { 'Busy'; break }
            '^Docker |^Image retention requires' { 'Docker'; break }
            '^Incomplete .* deployment' { 'Pending'; break }
            default { 'Failed' }
        }
        Write-RetentionReport $code
    }
    throw
}
if ($automatic) { Write-RetentionReport '' }
