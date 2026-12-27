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
foreach ($message in 'connection reset by peer','unexpected EOF','503 Service Unavailable','TLS handshake timeout') {
    if (!(Test-DownloadRetry $message)) { throw 'Missing download retry.' }
}
foreach ($message in 'access denied','unauthorized: connection reset','manifest unknown','x509','digest mismatch','syntax error') {
    if (Test-DownloadRetry $message) { throw 'Unexpected download retry.' }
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
    # Recovery accepts only the selected job and exact pin. No scheduler commands reach Windows.
    & {
        $NativeTasks = $true
        $SchedulePin = 'A' * 64
        $mockAction = @{Execute="$fixture\Manager\RMS-Agent.exe"; WorkingDirectory=$fixture; Arguments="--nightly $SchedulePin"}
        function Get-ScheduledTask { @{TaskName='RMS-Production-Backup';Actions=@($mockAction);State=$state} }
        $state = 'Disabled'
        if (@(Get-OwnedTasks $fixture).Count -ne 1) { throw 'Disabled task lost.' }
        $state = 'Queued'
        Assert-Blocked { Get-OwnedTasks $fixture } '*busy task*'
        $state = 'Ready'
        $mockAction.Arguments = "--retention $SchedulePin"
        Assert-Blocked { Get-OwnedTasks $fixture } '*Unexpected Agent*'
        $mockAction.Arguments = "--nightly $SchedulePin extra"
        Assert-Blocked { Get-OwnedTasks $fixture } '*Unexpected Agent*'
        $mockAction.Execute = "$PSHOME\powershell.exe"
        $mockAction.Arguments = $jobs['RMS-Image-Retention'].Actions.Arguments
        function Get-ScheduledTask { @{TaskName='RMS-Image-Retention';Actions=@($mockAction);State='Ready'} }
        if (@(Get-OwnedTasks $fixture).Count -ne 1) { throw 'Legacy retention task lost.' }
    }
    # A second Resume must preserve both existing task definitions.
    $prior = $jobs['RMS-Production-Backup']
    $jobs.Remove('RMS-Image-Retention')
    Complete-RestaurantTasks $fixture @(@{TaskName='RMS-Production-Backup'})
    if ($jobs.Count -ne 2 -or $jobs['RMS-Production-Backup'] -ne $prior) { throw 'Task replayed.' }
    $second = $jobs['RMS-Image-Retention']
    Complete-RestaurantTasks $fixture @(@{TaskName='RMS-Production-Backup'},@{TaskName='RMS-Image-Retention'})
    if ($jobs['RMS-Image-Retention'] -ne $second) { throw 'Retention task replayed.' }
    $network = '{"Labels":{"com.docker.compose.project":"restaurantmanagementsystem"},"Containers":{"a":{},"b":{},"c":{}}}' | ConvertFrom-Json
    $network | Add-Member Id ('a'*64)
    Assert-RemovalNetwork $network @('a','b','c')
    $network.Containers | Add-Member foreign 'another project'
    Assert-Blocked { Assert-RemovalNetwork $network @('a','b','c') } '*network members*'
    # Observe real Docker JSON shapes without calling a daemon.
    $project = 'restaurantmanagementsystem'
    $working = 'D:\RMS'
    function Invoke-SetupDocker {
        if ($args[0] -eq 'inspect') {
            $name = $args[3]
            $svc = $name.Substring(4)
            $key = if ($svc -eq 'db') { 'postgres_data' } else { 'restaurant_uploads' }
            $obj = @{
                Id=('a'*64); Name="/$name"
                Config=@{Labels=@{'com.docker.compose.project'=$project;'com.docker.compose.service'=$svc;'com.docker.compose.project.working_dir'=$working}}
                State=@{Running=$true;Health=@{Status='healthy'}}
                Mounts=@(@{Name=($project+'_'+$key)})
            }
        } elseif ($args[0] -eq 'volume') {
            $obj = @{Labels=@{'com.docker.compose.project'=$project;'com.docker.compose.volume'=$args[2].Substring($project.Length+1)}}
        } else { throw 'No mutations allowed' }
        ConvertTo-Json -InputObject @($obj) -Depth 7
    }
    if (@(Get-OwnedContainers 'D:\RMS').Count -ne 3) { throw 'Unexpected ownership check' }
    $working='D:\Other'
    Assert-Blocked { Get-OwnedContainers 'D:\RMS' } '*Unexpected or stopped*'
    $steps = [Collections.Generic.List[string]]::new()
    function Invoke-SetupDocker { $steps.Add(($args -join ' ')) }
    Set-Content -LiteralPath "$fixture\scripts\backup.ps1" -Value "throw 'Fixture backup failure'"
    Assert-Blocked { Backup-BeforeRemoval $fixture 'fixture-id' } '*Fixture backup failure*'
    if (($steps -join ',') -ne 'stop fixture-id,start fixture-id') { throw 'Backup failure did not recover client.' }
    . "$root\scripts\backup-policy.ps1"
    function Start-Sleep {}
    function Invoke-NightlyAttempt {
        $script:probes++
        if ($script:probes -lt $threshold) { throw 'Busy' }
        return 'ready'
    }
    $probes=0; $threshold=3
    if ((Invoke-NightlyProbe 'info' 'test') -ne 'ready' -or $probes -ne 3) { throw 'Probe retry failed.' }
    $probes=0; $threshold=4
    Assert-Blocked { Invoke-NightlyProbe 'info' 'test' } 'Busy'
    if ($probes -ne 3) { throw 'Unexpected retry count.' }
    $personal = Join-Path $fixture 'unrelated.txt'
    [IO.File]::WriteAllText($personal,'keep')
    $agentFiles = 'RMS-Agent.exe','RMS-Agent.exe.previous','RMS-Agent.exe.sha256'
    $manager = [IO.Directory]::CreateDirectory("$fixture\Manager").FullName
    try {
        foreach ($file in $agentFiles) { [IO.File]::WriteAllText("$manager\$file",'fixture') }
        Remove-ArchivedBinaries $fixture
        foreach ($file in $agentFiles) {
            if (Test-Path -LiteralPath "$manager\$file") { throw "Agent file left behind: $file" }
        }
        if (!(Test-Path $personal) -or (Test-Path "$fixture\scripts\deploy.ps1")) { throw 'Removal scope failed.' }
    } finally {
        foreach ($file in $agentFiles) { [IO.File]::Delete("$manager\$file") }
        [IO.Directory]::Delete($manager,$false)
        [IO.File]::Delete($personal)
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
