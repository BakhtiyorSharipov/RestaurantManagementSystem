# No Docker engine, credentials, database or Production environment required.
$ErrorActionPreference = 'Stop'
$scripts = Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts'
. "$scripts\production-release.ps1"
$path = [IO.Path]::GetTempFileName()
$sha = 'a' * 40
$fixtureIds = @{api=('sha256:' + ('b' * 64));client=('sha256:' + ('c' * 64))}
$refs = @{api="ghcr.io/bakhtiyorsharipov/rms-api@$($fixtureIds.api)"
          client="ghcr.io/bakhtiyorsharipov/rms-client@$($fixtureIds.client)"}
$state = @{tags=@{};pulls=0;badRevision=$false;badDigest=$false}
function Assert-Rejected([scriptblock]$Action,[string]$Expected) {
    try { & $Action | Out-Null }
    catch { if ($_.Exception.Message -like $Expected) { return }; throw }
    throw "Expected rejection: $Expected"
}
function Get-ImageIds($Tag) { return $state.tags }
function Invoke-DeployProcess($Step,$Arguments,$Tag,$Seconds,[switch]$ProgressUpdates) {
    $service = if ("$Arguments" -match 'rms-client') { 'client' } else { 'api' }
    $ref = $refs[$service]
    $revision = if ($state.badRevision -and $service -eq 'client') { 'f' * 40 } else { $sha }
    $meta = @{os='linux';architecture='amd64';config=@{Labels=@{
        'org.opencontainers.image.source'='https://github.com/BakhtiyorSharipov/RestaurantManagementSystem'
        'org.opencontainers.image.revision'=$revision
    }}}
    switch ($Arguments[0]) {
        'buildx' {
            if ($Arguments[3] -cne $ref) { throw 'Unpinned manifest.' }
            return (@{'linux/amd64'=$meta} | ConvertTo-Json -Depth 8)
        }
        'pull' {
            if (!$ProgressUpdates -or $Arguments[3] -cne $ref) { throw 'Unexpected pull.' }
            $state.pulls++
        }
        'image' {
            $meta.Id = $fixtureIds[$service]
            $meta.RepoDigests = @($ref)
            if ($state.badDigest -and $service -eq 'client') { $meta.RepoDigests = @('wrong') }
            return (ConvertTo-Json -InputObject @($meta) -Depth 8)
        }
        'tag' {
            if ($state.pulls -lt 2 -or $Arguments[1] -cne $ref -or $Arguments[2] -cne "rms-${service}:1.0.4") {
                throw 'Premature or incorrect tag.'
            }
            $state.tags[$service] = $fixtureIds[$service]
        }
        default { throw "Unexpected command $Step" }
    }
}
try {
    $fixture = @{version='1.0.4';commit=$sha;references=$refs}
    $fixture | ConvertTo-Json | Set-Content -LiteralPath $path
    $record = Read-ProductionReceipt $path '1.0.4' '1.0.1'
    Assert-Rejected { Read-ProductionReceipt $path '1.0.4' '1.0.5' } '*newer version*'
    Assert-Rejected { Read-ProductionReceipt $path '1.0.5' '1.0.1' } '*version or commit*'
    $fixture.references = @{api='external.invalid/api:latest';client=$refs.client}
    $fixture | ConvertTo-Json | Set-Content -LiteralPath $path
    Assert-Rejected { Read-ProductionReceipt $path '1.0.4' '1.0.1' } '*registry reference*'
    $state.badRevision = $true
    Assert-Rejected { Get-ProductionPlan $record @{} } '*platform, source or commit*'
    $state.badRevision = $false
    Assert-Rejected { Get-ProductionPlan $record @{api='different'} } '*overwrite*'
    $plan = Get-ProductionPlan $record @{}
    if ($state.pulls -or $state.tags.Count) { throw 'Preview mutated Docker.' }
    $state.badDigest = $true
    Assert-Rejected { Prepare-ProductionImages $record $plan } '*digest differs*'
    if ($state.tags.Count) { throw 'Mismatched images tagged.' }
    $state.badDigest = $false
    $state.pulls = 0
    $result = Prepare-ProductionImages $record $plan
    if ($state.tags.Count -ne 2 -or $result.api -ne $fixtureIds.api -or $result.client -ne $fixtureIds.client) { throw 'Wrong image pair.' }
    # Exercise the real command with a stub in place of deploy.ps1. Never call the live deployer.
    $testRoot = Join-Path ([IO.Path]::GetTempPath()) ('rms-release-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($testRoot)
    try {
        Copy-Item -LiteralPath "$scripts\update.ps1" -Destination $testRoot
        @'
[CmdletBinding(SupportsShouldProcess)]
param($Environment,$Version,$ProductionReceipt)
if ($Environment -cne 'Production' -or $Version -ne '1.0.4' -or !$ProductionReceipt) { throw 'Wrong release arguments.' }
if ($WhatIfPreference) { return 'preview' }
return 'request interactive approval'
'@ | Set-Content -LiteralPath "$testRoot\deploy.ps1"
        $command = Join-Path $testRoot 'update.ps1'
        if ((& $command -Version 1.0.4) -ne 'preview') { throw 'Missing default preview.' }
        if ((& $command -Version 1.0.4 -Apply -WhatIf) -ne 'preview') { throw 'Ignored WhatIf.' }
        if ((& $command -Version 1.0.4 -ReleaseFile $path -Apply) -ne 'request interactive approval') {
            throw 'Could not request deployment.'
        }
    } finally {
        [IO.File]::Delete("$testRoot\deploy.ps1")
        [IO.File]::Delete("$testRoot\update.ps1")
        [IO.Directory]::Delete($testRoot,$false)
    }
    Write-Host 'Production release input, identity, collision and preparation tests passed.'
} finally {
    [IO.File]::Delete($path)
}
