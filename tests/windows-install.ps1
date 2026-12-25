# No Docker calls, live credentials, task registration or deployment.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. "$root\scripts\windows-kit.ps1"
. "$root\scripts\production-release.ps1"
. "$root\scripts\restaurant-tasks.ps1"
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile("$root\scripts\install-restaurant.ps1",[ref]$null,[ref]$errors)
if ($errors.Count) { throw "$errors" }
foreach ($node in $ast.EndBlock.Statements) {
    if ($node -is [Management.Automation.Language.FunctionDefinitionAst]) {
        . ([scriptblock]::Create($node.Extent.Text))
    }
}
function Assert-Blocked([scriptblock]$Action,[string]$Expected) {
    try { & $Action } catch { if ($_.Exception.Message -notlike $Expected) { throw }; return }
    throw "Expected $Expected"
}
$owner = @{accessToken='fixture';employee=@{username='admin';role='Admin'}}
Assert-OwnerLogin $owner
$owner.employee.role = 'SystemAdmin'
Assert-Blocked { Assert-OwnerLogin $owner } '*owner Admin sign-in failed*'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('rms-install-' + [guid]::NewGuid().ToString('N'))
$sample = "$PSScriptRoot\fixtures\restaurant-release.json"
$files = @(Get-KitFiles $root $sample)
try {
    New-PrivateDirectory $fixture
    Copy-RestaurantKit $root $fixture -ReleaseFile $sample
    if ((Get-FileHash "$fixture\docker-compose.yml").Hash -cne (Get-FileHash "$root\docker-compose.restaurant.yml").Hash) {
        throw 'Package does not contain the tracked restaurant Compose template.'
    }
    $receipt = "$fixture\scripts\restaurant-release.json"
    $release = Read-ProductionReceipt $receipt '1.0.7' '0.0.0'
    if ($release.migrations.Count -ne 9 -or $release.previous -or $release.backup) { throw 'Unexpected release metadata.' }
    if ($files -match '\.env|\.bak|appsettings|\.dump|\.tar|update-staging|\.git') { throw 'Unsafe package entry.' }
    if (@(Get-ChildItem -File -Force -Recurse -LiteralPath $fixture).Count -ne $files.Count) { throw 'Unexpected file.' }
    Assert-Blocked { Copy-RestaurantKit $fixture $fixture } '*already exists*'
    Assert-Blocked { New-PrivateDirectory $fixture } 'Directory already*'
    $secret = New-RestaurantSecret
    if ($secret -cnotmatch '^[0-9A-F]{64}$' -or $secret -eq (New-RestaurantSecret)) { throw 'Secret generation failed.' }
    function Read-Host { ConvertTo-SecureString $mockPassword -AsPlainText -Force }
    $mockPassword = 'tooShort'
    Assert-Blocked { Read-AdminPassword } 'Passwords must*'
    $mockPassword = 'only-for-a-unit-test'
    if ((Read-AdminPassword) -cne $mockPassword) { throw 'Unexpected password input.' }

    $calls = [Collections.Generic.List[string]]::new()
    function Invoke-SetupDocker {
        $calls.Add(($args -join ' '))
        if ($args[0] -eq $conflict) { return $resource }
        if ($failMigration -and $args -contains '/app/efbundle') { throw 'Migration failed' }
    }
    foreach ($conflict in 'ps','volume','network','image') {
        $resource = @{ps='rms-db';volume='restaurantmanagementsystem_postgres_data'
            network='restaurantmanagementsystem_default';image='rms-client'}[$conflict]
        Assert-Blocked { Assert-EmptyDocker } 'Existing restaurant*'
    }
    $conflict = ''
    Assert-EmptyDocker
    $calls.Clear()
    $failMigration = $true
    Assert-Blocked { Start-RestaurantServices @('compose') } 'Migration failed'
    if ($calls.Count -ne 3) { throw 'Continued after failed migration.' }
    $calls.Clear()
    $failMigration = $false
    Start-RestaurantServices @('compose')
    if ($calls.Count -ne 5 -or $calls[1] -notlike '*--wait* db' -or $calls[2] -notlike '*/app/efbundle api' -or
        $calls[3] -notlike '*-T --pull never api --seed-owner' -or
        $calls[4] -notlike '*--no-build --pull never --wait*') { throw 'Incorrect startup order.' }

    # Mock all scheduler commands, including the read-back.
    $jobs = @{}
    function New-ScheduledTaskAction { param($Execute,$WorkingDirectory,$Argument) @{Arguments=$Argument} }
    function New-ScheduledTaskPrincipal {}
    function New-ScheduledTaskTrigger {
        param([switch]$Daily,$At,[switch]$Once,$RepetitionInterval,$RepetitionDuration)
        if ($Once) {
            if ($RepetitionInterval.TotalMinutes -ne 15 -or $RepetitionDuration.TotalDays -ne 1) { throw 'Wrong catch-up interval' }
            return @{Repetition='PT15M'}
        }
        return @{Hour=$At.Hour; Repetition=$null}
    }
    function New-ScheduledTaskSettingsSet {}
    function Register-ScheduledTask { param($TaskName,$Action,$Trigger) $jobs[$TaskName]=@{Actions=$Action;Hour=$Trigger.Hour;Repeat=$Trigger.Repetition;State='Ready'} }
    function Get-ScheduledTask { param($TaskName) $jobs[$TaskName] }
    Register-RestaurantTasks $fixture
    if ($jobs['RMS-Production-Backup'].Repeat -ne 'PT15M' -or $jobs['RMS-Image-Retention'].Repeat) { throw 'Wrong repetition' }
    if ($jobs.Count -ne 2 -or $jobs['RMS-Production-Backup'].Hour -ne 2 -or $jobs['RMS-Image-Retention'].Hour -ne 3) { throw 'Wrong tasks.' }
    foreach ($job in $jobs.Values) {
        $code = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String(($job.Actions.Arguments -split ' ')[-1]))
        if ($job.Hour -eq 2 -and !$code.Contains("-ScheduledAt '02:00'")) { throw 'Missing nightly gate' }
        if ($job.Hour -eq 3 -and (!$code.StartsWith('# RMS-Retention-v2 Production') -or
            !$code.Contains('image-retention.ps1 -Environment Production -Apply -Scheduled'))) { throw 'Image hook missing' }
        if ($code -match '__KIT__|__JOB__|\.env|update-staging' -or !$code.Contains((Get-FileHash $receipt).Hash)) { throw 'Invalid task pins.' }
    }
    Write-Host 'Windows installation safeguards, package, service order and task tests passed.'
} finally {
    foreach ($file in $files) {
        $path = Join-Path $fixture $file
        if (Test-Path -LiteralPath $path -PathType Leaf) { [IO.File]::Delete($path) }
    }
    foreach ($dir in 'src\RestaurantManagementSystem.Infrastructure\Migrations','src\RestaurantManagementSystem.Infrastructure','src','scripts','docs','') {
        $path = Join-Path $fixture $dir
        if (Test-Path -LiteralPath $path -PathType Container) { [IO.Directory]::Delete($path,$false) }
    }
}
