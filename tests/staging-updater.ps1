# Standalone tests. Load function definitions without executing the real entry point.
[CmdletBinding(SupportsShouldProcess)]
param()
$ErrorActionPreference = 'Stop'
$scripts = Join-Path (Split-Path $PSScriptRoot -Parent) 'scripts'
foreach ($file in Get-ChildItem -LiteralPath $scripts -Filter '*.ps1') {
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$null,[ref]$errors)
    if ($errors.Count) { throw "$file syntax error: $errors" }
    if ($file.Name -eq 'update-staging.ps1') {
        foreach ($node in $ast.EndBlock.Statements) {
            if ($node -is [Management.Automation.Language.FunctionDefinitionAst]) {
                . ([scriptblock]::Create($node.Extent.Text))
            }
        }
    }
}
$logRoot = Join-Path ([IO.Path]::GetTempPath()) ("rms-ci-" + [guid]::NewGuid().ToString('N'))
$pending = Join-Path $logRoot 'pending.json'
$repo = 'example/project'
$apiRoot = 'mock'
$target = @{ApiContainer='api';ClientContainer='client';ApiImage='test-api';ClientImage='test-client';EnvFile="$logRoot\version"}
$commit = 'a' * 40
$digest = 'sha256:' + ('a' * 64)
# Run the real process monitor with local fixtures, without contacting Docker.
function Test-PullProcess([string]$Code, [int]$Limit) {
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Code))
    $info = [Diagnostics.ProcessStartInfo]::new('powershell.exe',"-NoProfile -NonInteractive -EncodedCommand $encoded")
    Invoke-MonitoredPulls @{api=$info} $Limit
}
$messages = Test-PullProcess '[Console]::WriteLine("layer ready")' 15 6>&1
if ("$messages" -notmatch 'layer ready' -or "$messages" -notmatch 'Pull completed') { throw 'Missing download progress.' }
try { Test-PullProcess '[Console]::Error.WriteLine("denied"); exit 7' 15; throw 'Ignored exit status.' }
catch { if ($_.Exception.Message -notlike '*exit 7*Check GHCR access*') { throw } }
try { Test-PullProcess 'Start-Sleep -Seconds 30' 1; throw 'Ignored timeout.' }
catch { if ($_.Exception.Message -notlike '*timed out after 1 seconds*') { throw } }
Write-Host 'Pull progress, failure and timeout tests passed.'

# The API must see the client start before it can finish. Sequential execution would time out.
function New-PullFixture([string]$Code) {
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Code))
    $info = [Diagnostics.ProcessStartInfo]::new('powershell.exe',"-NoProfile -NonInteractive -EncodedCommand $encoded")
    $info.EnvironmentVariables['RMS_TEST_SIGNAL'] = $signal
    return $info
}
$signal = Join-Path ([IO.Path]::GetTempPath()) ("rms-pair-" + [guid]::NewGuid().ToString('N'))
try {
    $pair = [ordered]@{
        api = New-PullFixture 'while (![IO.File]::Exists($env:RMS_TEST_SIGNAL)) { Start-Sleep -Milliseconds 50 }; [Console]::WriteLine("abcdef123456: Pull complete")'
        client = New-PullFixture '[IO.File]::WriteAllText($env:RMS_TEST_SIGNAL,"ready")'
    }
    $messages = Invoke-MonitoredPulls $pair 15 6>&1
    if (@($messages | Where-Object { "$_" -like '*Pull completed in*' }).Count -ne 2) { throw 'Both pulls must complete.' }
    $pair.api = New-PullFixture '[IO.File]::WriteAllText($env:RMS_TEST_SIGNAL,"$PID"); Start-Sleep -Seconds 45'
    $pair.client = New-PullFixture 'while ([IO.File]::ReadAllText($env:RMS_TEST_SIGNAL) -notmatch "^\d+$") { Start-Sleep -Milliseconds 50 }; exit 8'
    try { Invoke-MonitoredPulls $pair 15; throw 'Ignored failed sibling.' }
    catch { if ($_.Exception.Message -notlike '*client pull failed (exit 8)*') { throw } }
    $sibling = [int][IO.File]::ReadAllText($signal)
    if ($sibling -le 0 -or (Get-Process -Id $sibling -ErrorAction SilentlyContinue)) { throw 'Sibling still running.' }
} finally { [IO.File]::Delete($signal) }
Write-Host 'Parallel pull and sibling cancellation tests passed.'

$PullTimeoutMinutes = 30
$calls = @{deploy=0;pull=0;tag=0;preview=0}
function Invoke-MonitoredPulls($Requests,$TimeoutSeconds) {
    if ($Requests.Count -ne 2) { throw 'Expected both pinned images.' }
    foreach ($service in 'api','client') {
        $info = $Requests[$service]
        if ($info.FileName -ne 'docker.exe' -or $TimeoutSeconds -ne 1800 -or
            $info.Arguments -cne "pull --platform linux/amd64 ghcr.io/bakhtiyorsharipov/rms-$service@$digest") {
            throw 'Unexpected pull arguments.'
        }
        $calls.pull++
    }
}
function Assert-StagingSpace {}
function Invoke-RestMethod {
    param($Uri,$TimeoutSec,[switch]$UseBasicParsing)
    if ($Uri -like '*/commits/master') { return @{sha=$commit} }
    return @{workflow_runs=@(@{head_branch='master';event='push';head_sha=$commit;
        head_repository=@{full_name=$repo};status='completed';conclusion=$conclusion})}
}
function Invoke-StagingDocker {
    switch ($args[0]) {
        'inspect' {
            if ($args[2] -eq '{{.Config.Image}}') { return "test-$($args[3]):1.0.2" }
            return (@{'com.docker.compose.project'='rms-staging';'org.opencontainers.image.revision'=$runningSha} | ConvertTo-Json)
        }
        'buildx' { return @("Digest:   $digest",'  Platform: linux/amd64') }
        'tag' { $calls.tag++; return }
        'image' {
            if ($args[1] -eq 'ls') { return }
            return @(@{Id=$digest;Os='linux';Architecture='amd64';Config=@{Labels=@{
                'org.opencontainers.image.revision'=$revision
                'org.opencontainers.image.source'="https://github.com/$repo"
            }}}) | ConvertTo-Json -Depth 6
        }
        default { throw 'Unexpected Docker command' }
    }
}
function Invoke-StagingRelease([string]$Version,[switch]$Preview) {
    if ($Version -ne '1.0.3') { throw 'Wrong version.' }
    if ($Preview) { $calls.preview++; return }
    $calls.deploy++
    return @{Version=$Version;Backup='test-backup';PreviousImages=@{api=$digest;client=$digest};MigrationsBefore='m1';MigrationsAfter='m1'}
}
[void][IO.Directory]::CreateDirectory($logRoot)
try {
    'RMS_VERSION=1.0.2' | Set-Content -LiteralPath $target.EnvFile
    $live = $true
    $conclusion = 'failure'
    Invoke-StagingUpdate
    $conclusion = 'success'
    $runningSha = $commit
    Invoke-StagingUpdate
    if ($calls.pull -or $calls.preview) { throw 'Failed or duplicate release was accepted.' }
    $runningSha = ''
    $live = $false
    Invoke-StagingUpdate
    if ($calls.pull -or $calls.preview -ne 1) { throw 'Preview failed.' }
    $live = $true
    $revision = 'wrong'
    try { Invoke-StagingUpdate; throw 'Accepted wrong revision.' }
    catch { if ($_.Exception.Message -ne 'Unexpected api image.') { throw } }
    if ($calls.tag -or $calls.deploy) { throw 'Changed tags before verification.' }
    $revision = $commit
    Invoke-StagingUpdate
    if ($calls.deploy -ne 1 -or $calls.tag -ne 2 -or !(Test-Path "$logRoot\release-1.0.3.json")) { throw 'Deployment failed.' }
    'failed' | Set-Content -LiteralPath $pending
    try { Invoke-StagingUpdate; throw 'Ignored pending attempt.' }
    catch { if ($_.Exception.Message -notlike 'Previous attempt incomplete*') { throw } }
    $record = Get-Content -Raw "$logRoot\release-1.0.3.json" | ConvertFrom-Json
    if ($record.previousImages.api -ne $digest -or $record.migrationsAfter -ne 'm1' -or $record.migrationsBefore -ne 'm1') { throw 'Lost rollback evidence.' }
    @{environment='Staging';from='1.0.3';to='1.0.2';rejectedCommit=$commit} | ConvertTo-Json | Set-Content "$logRoot\rollback-1.0.3.json"
    if (Get-StagingTargetVersion '1.0.2' $commit) { throw 'Reinstalled rejected commit.' }
    if ((Get-StagingTargetVersion '1.0.2' ('b'*40)) -ne '1.0.4') { throw 'Reused rejected version.' }
    Write-Host 'Staging updater and rollback suppression scenarios passed.'
} finally {
    foreach ($name in 'version','pending.json','release-1.0.3.json','rollback-1.0.3.json') {
        [IO.File]::Delete((Join-Path $logRoot $name))
    }
    [IO.Directory]::Delete($logRoot,$false)
}
