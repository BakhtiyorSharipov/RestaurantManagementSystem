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
        'volume' {
            if ($args[1] -eq 'rm') { $writes.Add("$args"); return }
            return (@{Name=$args[2];Labels=@{purpose='rms-recovery-test'}} | ConvertTo-Json -Compress)
        }
        'container' {
            if ($args[1] -eq 'rm') { $writes.Add("$args"); return }
            if ($args[2] -like 'rms-recovery-*') {
                $prefix = $args[2] -replace '-db$',''
                return (@{Name="/$($args[2])";Id=('e'*64);HostConfig=@{NetworkMode='none'}
                    Config=@{Labels=@{purpose='rms-recovery-test'}}
                    Mounts=@(@{Name="$prefix-data"},@{Name="$prefix-uploads"})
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
    $params = @{Action='Verify';BackupId='2026-12-26_17-15-19-067'}
    $review = & "$root\test.ps1" @params | Where-Object { $_ -like 'RMS|Review *' }
    & "$root\test.ps1" @params -Approval $review.Split(' ')[1]
    if ($writes.Count -ne 2 -or $writes[0] -ne ('container rm -f ' + 'e'*64) -or
        $writes[1] -notmatch '^volume rm rms-recovery-a{32}-data rms-recovery-a{32}-uploads$') { throw 'Sandbox cleanup failed.' }
    Write-Host 'Staging maintenance simulations passed.'
} finally {
    if ((Split-Path -Parent $root) -eq ([IO.Path]::GetTempPath()).TrimEnd('\') -and
        (Split-Path -Leaf $root) -match '^RMS-care-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
