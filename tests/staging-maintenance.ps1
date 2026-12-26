# Exercise the real command dispatcher with disposable inputs and no Docker access.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = Join-Path ([IO.Path]::GetTempPath()) ('RMS-care-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $root)
$writes = [Collections.Generic.List[string]]::new()
$fixture = @{stopped=$true;project='rms-staging';tag='1.0.8'}
function FakeDocker {
    $global:LASTEXITCODE = 0
    switch ($args[0]) {
        'context' { return 'npipe:////./pipe/dockerDesktopLinuxEngine' }
        'image' {
            if ($args[1] -eq 'inspect') { return ('sha256:' + ('f'*64)) }
            if ($args[1] -ne 'rm') { throw 'Unexpected image call.' }
            $writes.Add("$args")
        }
        'ps' {
            if ($args[1] -eq '-a') { return ('rms-recovery-' + 'a'*32 + '-db') }
            if ($fixture.shared) { 'b'*64 }
            return ('e'*64)
        }
        'exec' {
            if ($fixture.mismatch) { return (('0'*64)+'  checksum') }
            $leaf = Split-Path -Leaf $args[3]
            return ((Get-FileHash -LiteralPath "$root\backups\Staging\2026-12-26_17-15-19-067\$leaf").Hash.ToLowerInvariant()+'  checksum')
        }
        'volume' {
            if ($args[1] -eq 'rm') { $writes.Add("$args"); return }
            return (@{Name=$args[2];Driver='local';CreatedAt='today';Labels=@{purpose='rms-recovery-test'}} | ConvertTo-Json -Compress)
        }
        'container' {
            if ($args[1] -eq 'rm') { $writes.Add("$args"); return }
            if ($args[2] -like 'rms-recovery-*') {
                $prefix = $args[2] -replace '-db$',''
                return (@{Name="/$($args[2])";Id=('e'*64);HostConfig=@{NetworkMode='none'}
                    State=@{Running=$true};Config=@{Image='postgres:16-alpine';Labels=@{purpose='rms-recovery-test'}}
                    Mounts=@(@{Name="$prefix-data";Type="volume";Destination="/var/lib/postgresql/data"},@{Name="$prefix-uploads";Type="volume";Destination="/restored"})
                } | ConvertTo-Json -Depth 6 -Compress)
            }
            if ($args[1] -ne 'inspect' -or $args[2] -notmatch '^rms-staging-(db|api|client)-1$') { throw 'Wrong container.' }
            $svc = $Matches[1]
            $id = @{db='a';api='b';client='c'}[$svc] * 64
            $image = if ($svc -eq 'db') { 'postgres:16-alpine' } else { "rms-$svc-staging" + ':1.0.10' }
            $running = !$fixture.stopped
            $status = if ($running) { 'running' } else { 'exited' }
            return (@{
                Id=$id; Name="/$($args[2])"; Config=@{Image=$image;Labels=@{
                    'com.docker.compose.project'=$fixture.project;'com.docker.compose.service'=$svc
                }}
                State=@{Running=$running;Status=$status;Health=@{Status='healthy'}}
                Mounts=@(@{Name='db';Type='volume';Destination='/var/lib/postgresql/data'},
                    @{Name='uploads';Type='volume';Destination='/app/wwwroot/uploads'})
            } | ConvertTo-Json -Depth 6 -Compress)
        }
        'start' { $fixture.stopped=$false; $writes.Add("$args") }
        'restart' { $writes.Add("$args") }
        default { throw "Unexpected Docker operation." }
    }
}
function FakeWeb { return @{StatusCode=200} }
function Get-Approval([string]$Mode) {
    $output = & "$root\test.ps1" -Action $Mode
    $token = @($output | Where-Object { $_ -match '^RMS\|Review [A-F0-9]{64}$' })
    if ($token.Count -ne 1) { throw "Missing review for $Mode." }
    return $token[0].Split(' ')[1]
}
try {
    $src = Get-Content -LiteralPath "$repo\scripts\staging-maintenance.ps1" -Raw
    $src = $src.Replace('docker.exe','FakeDocker').Replace('Invoke-WebRequest','FakeWeb').Replace('Global\RMS-deploy-',('Local\Test-' + [guid]::NewGuid()))
    $src = $src.Replace('D:\RMS-Logs\Staging\pending.json',"$root\pending.json").Replace('D:\RMS-Backups',"$root\backups")
    Set-Content -LiteralPath "$root\test.ps1" -Value $src
    Set-Content "$root\version" 'RMS_VERSION=1.0.10'
    Set-Content "$root\environment.ps1" 'function Get-RmsEnvironment { if ($args[0] -ne "Staging") {throw "Unexpected environment"}; @{EnvFile="$root\version";BackupRoot="$root\backups\Staging";DatabaseVolume="db";UploadsVolume="uploads"} }'
    Set-Content "$root\image-retention.ps1" 'param($Environment); if ($Environment -ne "Staging") {throw "Wrong scope"}; Write-Host "Candidate rms-api-staging:$($fixture.tag)"; Write-Host "Candidate rms-api:1.0.3"; Write-Host "Candidate ghcr.io/test"'
    $token = Get-Approval Recover
    if ($writes.Count) { throw 'Preview changed state.' }
    & "$root\test.ps1" -Action Recover -Approval $token
    if ($writes.Count -ne 3 -or $writes[0] -ne ('start ' + 'a'*64)) { throw 'Recovery order.' }
    $writes.Clear()
    & "$root\test.ps1" -Action Restart -Approval (Get-Approval Restart)
    if ($writes.Count -ne 2 -or $writes[0] -ne ('restart ' + 'b'*64) -or $writes[1] -ne ('restart ' + 'c'*64)) { throw 'Restart touched database.' }
    $writes.Clear()
    $fixture.project='other'
    try { $null = Get-Approval Backup; throw 'Accepted wrong project.' }
    catch { if ($_.Exception.Message -ne 'Unexpected Staging identity.') { throw } }
    $fixture.project='rms-staging'
    $token = Get-Approval Images
    $fixture.tag='1.0.7'
    try { & "$root\test.ps1" -Action Images -Approval $token; throw 'Stale plan accepted.' }
    catch { if ($_.Exception.Message -ne 'Plan changed.') { throw } }
    if ($writes.Count) { throw 'Stale plan changed state.' }
    & "$root\test.ps1" -Action Images -Approval (Get-Approval Images)
    if ($writes.Count -ne 1 -or $writes[0] -ne 'image rm --no-prune rms-api-staging:1.0.7') { throw 'Unexpected deletion.' }
    $writes.Clear()
    Set-Content "$root\restore.ps1" @'
[CmdletBinding(SupportsShouldProcess)]
param($Environment,$BackupId)
if ($Environment -ne 'Staging') { throw 'Wrong environment.' }
if ($WhatIfPreference) { return }
$prefix = 'rms-recovery-' + ('a'*32)
Write-Host "Recovery resources retained for review: $prefix-db, $prefix-data, $prefix-uploads"
Write-Host 'Recovery verified: 13 tables, 9 migrations, 12 files.'
'@
    $folder = "$root\backups\Staging\2026-12-26_17-15-19-067"
    [void](New-Item -ItemType Directory -Path $folder -Force)
    Set-Content -LiteralPath "$folder\database.dump" -Value 'dummy'
    Set-Content -LiteralPath "$folder\uploads.tar.gz" -Value 'archive'
    $params = @{Action='Verify';BackupId='2026-12-26_17-15-19-067'}
    $review = & "$root\test.ps1" @params | Where-Object { $_ -like 'RMS|Review *' }
    & "$root\test.ps1" @params -Approval $review.Split(' ')[1]
    if ($writes.Count -ne 2 -or $writes[0] -ne ('container rm -f ' + 'e'*64) -or
        $writes[1] -notmatch '^volume rm rms-recovery-a{32}-data rms-recovery-a{32}-uploads$') { throw 'Sandbox cleanup failed.' }
    $writes.Clear()
    $kept = & "$root\test.ps1" @params -KeepSandbox | Where-Object { $_ -like 'RMS|Review *' }
    $result = & "$root\test.ps1" @params -KeepSandbox -Approval $kept.Split(' ')[1]
    if ($writes.Count -or $result -like 'RMS|Plan *' -or !($result -like 'RMS|Kept *')) { throw 'Retain sandbox or duplicate progress failed.' }
    $params.Action = 'Sandboxes'
    $matchesFound = & "$root\test.ps1" @params
    if (!($matchesFound -like 'RMS|Match *')) { throw 'Missing sandbox.' }
    $params.Action = 'RemoveSandbox'
    $params.SandboxId = 'rms-recovery-' + 'a'*32
    $approval = (& "$root\test.ps1" @params | Where-Object { $_ -like 'RMS|Review *' }).Split(' ')[1]
    foreach ($risk in 'shared','mismatch') {
        $fixture[$risk] = $true
        try { & "$root\test.ps1" @params -Approval $approval; throw 'Unsafe removal accepted.' }
        catch { if ($_.Exception.Message -notmatch '^Sandbox (storage changed|archives differ)') { throw } }
        $fixture[$risk] = $false
    }
    if ($writes.Count) { throw 'Unverified sandbox touched.' }
    & "$root\test.ps1" @params -Approval $approval
    if ($writes.Count -ne 2) { throw 'Explicit sandbox cleanup failed.' }
    $writes.Clear()
    Set-Content "$root\staging-retention.ps1" 'param([switch]$BackupsOnly,[switch]$Apply); if (!$BackupsOnly) {throw "Wrong scope"}; Write-Host "Expired Staging backup: D:\RMS-Backups\Staging\$($fixture.expired)"; if ($Apply) {$writes.Add($fixture.expired)}'
    $fixture.expired='2026-12-20_12-00-00-000'
    $approval = Get-Approval Backups
    $fixture.expired='2026-12-21_12-00-00-000'
    try { & "$root\test.ps1" -Action Backups -Approval $approval; throw 'Changed backups accepted.' }
    catch { if ($_.Exception.Message -ne 'Plan changed.') { throw } }
    if ($writes.Count) { throw 'Stale backup plan changed state.' }
    & "$root\test.ps1" -Action Backups -Approval (Get-Approval Backups)
    if ($writes.Count -ne 1 -or $writes[0] -ne $fixture.expired) { throw 'Backup scope mismatch.' }
    Write-Host 'Staging maintenance simulations passed.'
} finally {
    if ((Split-Path -Parent $root) -eq ([IO.Path]::GetTempPath()).TrimEnd('\') -and
        (Split-Path -Leaf $root) -match '^RMS-care-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
