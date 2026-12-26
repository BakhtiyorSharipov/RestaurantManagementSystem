# Isolated Windows PowerShell integration test. Only fixture scripts, folders
# and synthetic files under a fresh temp directory are used.
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts'
$temp = [IO.Path]::GetTempPath()
$fixture = Join-Path $temp ('rms-nightly-test-' + [guid]::NewGuid().ToString('N'))
$prod = Join-Path $fixture 'Production'
$stage = Join-Path $fixture 'Staging'
$logs = Join-Path $fixture 'Logs'
function New-Set([string]$Parent,[string]$Id) {
    $dir = Join-Path $Parent $Id
    [void][IO.Directory]::CreateDirectory($dir)
    foreach ($name in 'database.dump','images.txt','uploads.tar.gz') {
        [IO.File]::WriteAllText((Join-Path $dir $name),"fixture $Id")
    }
    return $dir
}
function Assert-Count([string]$Path,[int]$Expected) {
    $actual = @(Get-ChildItem -LiteralPath $Path -Directory).Count
    if ($actual -ne $Expected) { throw "$Path expected $Expected directories, found $actual" }
}
function docker.exe {
    if ($args[0] -ne 'inspect') { throw 'Unexpected Docker mutation.' }
    $global:LASTEXITCODE = 0
    return 'test-image'
}
[void][IO.Directory]::CreateDirectory($fixture)
try {
    [void][IO.Directory]::CreateDirectory($logs)
    # Test the existing-PC installer with synthetic files. Strip the registration
    # section entirely, and inspect only the trigger and launcher it constructed.
    $setup = Join-Path $fixture 'setup'
    [void][IO.Directory]::CreateDirectory("$setup\scripts")
    foreach ($file in 'nightly-backup','backup-policy','backup','environment','staging-retention') {
        Set-Content -LiteralPath "$setup\scripts\$file.ps1" -Value '# fixture'
    }
    foreach ($file in '.env','docker-compose.yml') { Set-Content -LiteralPath "$setup\$file" -Value 'fixture' }
    $installer = [IO.File]::ReadAllText("$source\install-nightly-backup.ps1")
    $cut = $installer.IndexOf('if (!$Apply -or !$PSCmdlet.ShouldProcess')
    if ($cut -lt 0) { throw 'Preview boundary missing.' }
    $preview = $installer.Substring(0,$cut)
    if ($preview.Contains('Register-ScheduledTask')) { throw 'Unexpected registration in preview.' }
    [IO.File]::WriteAllText("$setup\scripts\install-nightly-backup.ps1",$preview + '[pscustomobject]@{Trigger=$trigger; Code=$launcher}')
    $plan = & "$setup\scripts\install-nightly-backup.ps1" -At '04:30' -WithRetention
    if ($plan.Trigger.Repetition.Interval -ne 'PT15M' -or $plan.Trigger.Repetition.Duration -ne 'P1D' -or
        !$plan.Code.Contains("-ScheduledAt '04:30'") -or !$plan.Code.Contains('"retention":true')) {
        throw 'Unexpected existing-PC backup plan.'
    }
    Copy-Item -LiteralPath "$source\backup-policy.ps1" -Destination $fixture
    @'
function Invoke-ExternalBackup($Mode,$Source) {
    if ($Mode -ne 'Nightly' -or !(Test-Path -LiteralPath "$Source\rms-backup.json")) { throw 'Unexpected external request' }
    $global:NightlyFixture.Copies++
    if ($global:NightlyFixture.Missing) { throw 'USB fixture disconnected' }
}
function Invoke-NightlyProbe($Arguments,$Problem) {
    $global:NightlyFixture.Probes++
    if ($global:NightlyFixture.Down -and $Arguments.Contains($global:NightlyFixture.Down)) { throw $Problem }
    if ($Arguments.Contains('rms-db') -and $global:NightlyFixture.Starting) { return 'running starting' }
    return 'running healthy'
}
'@ | Add-Content -LiteralPath "$fixture\backup-policy.ps1"
    $global:NightlyFixture = @{ Copies=0; Missing=$false; Probes=0; Down='info'; Starting=$false }
    . "$fixture\backup-policy.ps1"
    # Redirect both log paths, shared locks and the free-space threshold for the fixture.
    foreach ($name in 'nightly-backup.ps1','staging-retention.ps1') {
        $code = [IO.File]::ReadAllText("$source\$name")
        $code = $code.Replace("'D:\RMS-Logs\Production'",'(Join-Path $PSScriptRoot "Logs")')
        $code = $code.Replace("'D:\RMS-Logs\Staging'",'(Join-Path $PSScriptRoot "Logs")')
        $code = $code.Replace('Global\RMS-deploy-',('Local\fixture-' + [guid]::NewGuid().ToString('N')))
        $code = $code.Replace('-lt 10GB','-lt 0')
        if ($code -match '(?i)D:\\RMS-') { throw 'Unmapped path in fixture.' }
        [IO.File]::WriteAllText("$fixture\$name",$code)
    }
    @'
function Get-RmsEnvironment($Environment) {
    return @{ BackupRoot=(Join-Path $PSScriptRoot $Environment); ProjectName='test';
        EnvFile="$PSScriptRoot\environment.ps1"; ComposeFile="$PSScriptRoot\environment.ps1";
        ApiContainer='rms-api'; DbContainer='rms-db'; ClientContainer='test-client' }
}
'@ | Set-Content -LiteralPath "$fixture\environment.ps1"
    @'
param($Environment)
if ($Environment -ne 'Production' -or (Test-Path "$PSScriptRoot\fail")) { exit 7 }
$dir = Join-Path "$PSScriptRoot\Production" (Get-Date -Format 'yyyy-MM-dd_HH-mm-ss-fff')
[void][IO.Directory]::CreateDirectory($dir)
foreach ($name in 'database.dump','images.txt','uploads.tar.gz') {
    [IO.File]::WriteAllText((Join-Path $dir $name),'nightly')
}
Write-Host "Location: $dir"
'@ | Set-Content -LiteralPath "$fixture\backup.ps1"
    $manual = New-Set $prod '2000-01-01_00-00-00-000'
    foreach ($n in 1..6) {
        $folder = New-Set $prod "2001-01-0${n}_00-00-00-000"
        New-RmsBackupReceipt $prod $folder Nightly
    }
    foreach ($n in 1..4) {
        $folder = New-Set $prod "2002-01-0${n}_00-00-00-000"
        New-RmsBackupReceipt $prod $folder PreRelease
    }
    foreach ($n in 1..3) {
        $dir = New-Set $stage "2003-01-0${n}_00-00-00-000"
        @{version="1.0.$n";previous="1.0.$($n-1)";commit=('a'*40);backup=$dir;
            images=@{api='test-image';client='test-image'}} |
            ConvertTo-Json | Set-Content -LiteralPath "$logs\release-1.0.$n.json"
    }
    $scriptPath = "$fixture\nightly-backup.ps1"
    & $scriptPath -Apply -WithRetention -WhatIf
    # Simulate a repetition crossing midnight without changing the OS clock.
    $early = [IO.File]::ReadAllText($scriptPath).Replace('$now = Get-Date','$now = [datetime]::Today.AddMinutes(45)')
    [IO.File]::WriteAllText("$fixture\early.ps1",$early)
    & "$fixture\early.ps1" -Apply -WithRetention -ScheduledAt '02:00'
    if ($global:NightlyFixture.Probes) { throw 'Preview called Docker.' }
    'pending' | Set-Content "$logs\pending-release.json"
    try { & $scriptPath -Apply -ScheduledAt '00:00'; throw 'Ignored pending deployment.' }
    catch { if ($_.Exception.Message -notlike 'Production release pending*') { throw } }
    [IO.File]::Delete("$logs\pending-release.json")
    foreach ($case in 'info','rms-api','rms-db','starting') {
        $global:NightlyFixture.Down = $case
        $global:NightlyFixture.Starting = $case -eq 'starting'
        try { & $scriptPath -Apply -ScheduledAt '00:00' -WithRetention; throw 'Accepted unavailable service.' }
        catch { if ($_.Exception.Message -notmatch 'Docker engine unavailable|rms-api unavailable|rms-db unavailable|rms-db not healthy') { throw } }
        Assert-Count $prod 11
        Assert-Count $stage 3
    }
    $global:NightlyFixture.Down = ''
    $global:NightlyFixture.Starting = $false
    Assert-Count $prod 11
    Assert-Count $stage 3
    'fail' | Set-Content -LiteralPath "$fixture\fail"
    try { & $scriptPath -Apply -WithRetention; throw 'Accepted a failed backup.' }
    catch { if ($_.Exception.Message -notlike '*backup failed (exit 7)*') { throw } }
    Assert-Count $prod 11
    Assert-Count $stage 3
    [IO.File]::Delete("$fixture\fail")
    $dump = Join-Path $folder 'database.dump'
    $original = [IO.File]::ReadAllText($dump)
    [IO.File]::WriteAllText($dump,'corrupt')
    try { & $scriptPath -Apply -WithRetention -ScheduledAt '00:00'; throw 'Accepted corruption.' }
    catch { if ($_.Exception.Message -notlike '*checksum mismatch*') { throw } }
    Assert-Count $prod 12
    if (Test-Path "$logs\nightly-complete.txt") { throw 'A failed retention run was marked complete.' }
    Assert-Count $stage 3
    [IO.File]::WriteAllText($dump,$original)
    $global:NightlyFixture.Missing = $true
    try { & $scriptPath -Apply -WithRetention -ScheduledAt '00:00'; throw 'Missing USB accepted' }
    catch { if ($_.Exception.Message -notlike 'USB backup incomplete*') { throw } }
    if (Test-Path "$logs\nightly-complete.txt") { throw 'USB copy failure suppressed retry.' }
    $global:NightlyFixture.Missing = $false
    & $scriptPath -Apply -WithRetention -ScheduledAt '00:00'
    $hint = "$logs\nightly-complete.txt"
    if (!(Test-Path -LiteralPath $hint)) { throw 'Missing completion record' }
    $global:NightlyFixture.Down = 'info'
    $last = (Get-Item -LiteralPath $hint).LastWriteTimeUtc
    & $scriptPath -Apply -WithRetention -ScheduledAt '00:00'
    if ((Get-Item -LiteralPath $hint).LastWriteTimeUtc -ne $last) { throw 'Repeated scheduled retention' }
    & $scriptPath -Apply -WithRetention
    if ($global:NightlyFixture.Copies -ne 2) { throw 'Wrong copy retry count.' }
    Assert-Count $prod 9
    Assert-Count $stage 2
    $kept = @(Get-RmsProductionBackups $prod)
    if (@($kept | Where-Object Kind -eq Nightly).Count -ne 5 -or
        @($kept | Where-Object Kind -eq PreRelease).Count -ne 3 -or
        !(Test-Path $manual) -or (Test-Path "$stage\2003-01-01_00-00-00-000") -or
        (Test-Path "$prod\2001-01-02_00-00-00-000") -or (Test-Path "$prod\2002-01-01_00-00-00-000")) {
        throw 'Wrong backups retained.'
    }
    Write-Host 'Nightly backup, preview, retry, corruption, isolation and retention tests passed.'
} finally {
    Remove-Variable -Name NightlyFixture -Scope Global -ErrorAction SilentlyContinue
    $resolved = (Resolve-Path -LiteralPath $fixture).ProviderPath
    if ($resolved -ne [IO.Path]::GetFullPath($fixture) -or
        [IO.Path]::GetFileName($resolved) -notmatch '^rms-nightly-test-[a-f0-9]{32}$' -or
        [IO.Path]::GetDirectoryName($resolved) -ne [IO.Path]::GetFullPath($temp).TrimEnd('\')) {
        throw 'Unexpected test directory.'
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
