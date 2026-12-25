# Exercise the actual maintenance functions with disposable paths and in-memory services.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$scriptPath = "$repo\src\RestaurantManagementSystem.Manager\maintenance.ps1"
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($scriptPath,[ref]$null,[ref]$errors)
if ($errors) { throw "$errors" }
foreach ($function in $ast.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] }) {
    . ([scriptblock]::Create($function.Extent.Text))
}
. "$repo\scripts\backup-policy.ps1"
$root = Join-Path ([IO.Path]::GetTempPath()) ('RMS manager ' + [guid]::NewGuid().ToString('N'))
$scripts = "$root\scripts"
$logs = "$root\logs"
$config = @{ ProjectName=[guid]::NewGuid().ToString(); BackupRoot="$root\backups"; DatabaseVolume='database'; UploadsVolume='uploads' }
$Version = '1.0.11'
$Previous = '1.0.7'
$taskName = 'Fixture'
$fixture = @{ State='Enabled'; Restarts=0; Project='restaurantmanagementsystem'; Calls=0 }
function Assert-Rejected([scriptblock]$Code) {
    try { & $Code | Out-Null } catch { return }
    throw 'Expected operation to be rejected'
}
function Get-ScheduledTask { return $fixture.Task }
function Get-ScheduledTaskInfo { return @{LastTaskResult=1;NextRunTime=(Get-Date);LastRunTime=(Get-Date).AddMinutes(-3)} }
function Enable-ScheduledTask { $fixture.Task.State='Ready' }
function Disable-ScheduledTask { $fixture.Task.State='Disabled' }
function Invoke-WebRequest { return @{StatusCode=200} }
function Read-RollbackSource { return @{previous='1.0.7';migrationsBefore='1';migrationsAfter='1';previousImages=@{api=('sha256:'+'a'*64);client=('sha256:'+'c'*64)}} }
function docker.exe {
    $global:LASTEXITCODE=0
    switch ($args[0]) {
        'info' { return 'Engine' }
        'image' {
            if ($args[-1] -eq 'rms-api:1.0.7') { return 'sha256:'+'a'*64 }
            if ($args[-1] -eq 'rms-client:1.0.7' -and !$fixture.Missing) { return 'sha256:'+'c'*64 }
            $global:LASTEXITCODE=1
        }
        'inspect' {
            $name = $args[-1].Substring(4)
            $status = if ($fixture.Stopped -contains $name) { 'exited' } else { 'running' }
            $image = if ($name -eq 'db') { 'postgres:16-alpine' } else { "rms-$name"+':1.0.11' }
            $dir = if ($fixture.WrongClient -and $name -eq 'client') { 'wrong' } else { $root }
            return (@{Id=($name[0].ToString() * 64); State=@{Status=$status;Running=($status -eq 'running');Health=@{Status='healthy'}}
                Mounts=@(@{Destination='/app/wwwroot/uploads';Name='uploads';Type='volume'},
                    @{Destination='/var/lib/postgresql/data';Name='database';Type='volume'})
                Config=@{Image=$image;Labels=@{'com.docker.compose.project'=$fixture.Project;'com.docker.compose.service'=$name;'com.docker.compose.project.working_dir'=$dir}}} |
                ConvertTo-Json -Compress -Depth 5)
        }
        'start' {
            $next = $fixture.Stopped[0]
            if (!$next -or $args.Count -ne 2 -or $args[1] -cne ($next[0].ToString()*64)) { throw 'Unexpected start' }
            $fixture.Stopped = @($fixture.Stopped | Select-Object -Skip 1)
            $fixture.Starts++
        }
        'logs' { return '2026-12-21T00:00:10Z fail: PRIVATE_VALUE' }
        'restart' {
            if ($args.Count -ne 3 -or $args[1] -ne ('a'*64) -or $args[2] -ne ('c'*64)) { throw 'Wrong targets' }
            $fixture.Restarts++
        }
        default { throw 'Unexpected Docker call' }
    }
}
try {
    [void][IO.Directory]::CreateDirectory($scripts)
    [void][IO.Directory]::CreateDirectory($logs)
    Set-Content -LiteralPath "$root\.env" -Value 'RMS_VERSION=1.0.11'
    $pins = @{root=$root;hashes=@{'scripts\nightly-backup.ps1'='test'}} | ConvertTo-Json -Compress
    $launcher = '$config = ''' + $pins.Replace("'","''") + "' | ConvertFrom-Json" + [Environment]::NewLine + '& .\scripts\nightly-backup.ps1 -Apply'
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($launcher))
    $fixture.Task = @{Actions=@(@{WorkingDirectory=$root;Execute="$PSHOME\powershell.exe";Arguments="-EncodedCommand $encoded"});State='Ready'}
    $Action='Status'
    $result=Invoke-Maintenance
    if ($result.Retention -notlike 'Last run failed*') { throw 'Missing retention failure' }
    $fixture.Missing=$true
    if ((Get-Dashboard).Previous) { throw 'Incomplete rollback pair was offered' }
    $fixture.Missing=$false
    Set-Content -LiteralPath "$logs\image-retention-status.json" -Value '{"status":"MissingPrevious"}'
    if ((Get-ImageRetentionSummary) -notlike '*Rollback images missing*') { throw 'Missing rollback warning' }
    if ($result.Db -ne 'Healthy' -or $result.Client -ne 'Healthy' -or $result.Api -ne 'Healthy' -or
        !$result.BackupFailed -or $result.Previous -ne $Previous) { throw 'Dashboard status' }
    if (Get-LogAlert '2026-12-21T00:00:10Z "GET / HTTP/1.1" 200 537') { throw 'False HTTP alert' }
    if ((Get-LogAlert '2026-12-21T00:00:10Z "GET / HTTP/1.1" 503 120') -notlike '*503') { throw 'Missing HTTP alert' }
    if ($result.LastNightly -ne 'No nightly backup recorded') { throw 'Missing backup status' }
    $night = Join-Path $config.BackupRoot '2026-12-19_02-00-00-001'
    [void][IO.Directory]::CreateDirectory($night)
    foreach ($file in 'database.dump','uploads.tar.gz','images.txt') { Set-Content -LiteralPath "$night\$file" -Value 'fixture' }
    New-RmsBackupReceipt -Root $config.BackupRoot -Folder $night -Kind Nightly
    $result = Invoke-Maintenance
    if ($result.LastNightly -notlike '*2026-12-19 02:00:00') { throw 'Nightly timestamp' }
    'Nightly maintenance failed: Docker engine unavailable. PRIVATE_VALUE' | Set-Content "$logs\backup-2026-12-20.log"
    $Action='Logs'
    $events=(Invoke-Maintenance).Events -join ' '
    if ($events -match 'PRIVATE_VALUE' -or $events -notlike '*FAIL*' -or $events -notlike '*Docker is unavailable*') { throw 'Unsafe diagnostics' }
    $Action='Disable'
    $null=Invoke-Maintenance
    if ($fixture.Task.State -ne 'Disabled') { throw 'Disable' }
    $Action='Enable'
    $fixture.Task.Actions[0].WorkingDirectory='wrong'
    Assert-Rejected { Invoke-Maintenance }
    $fixture.Task.Actions[0].WorkingDirectory=$root
    $null=Invoke-Maintenance
    if ($fixture.Task.State -ne 'Ready') { throw 'Enable' }
    $Action='Restart'
    $fixture.Project='rms-staging'
    Assert-Rejected { Invoke-Maintenance }
    $fixture.Project='restaurantmanagementsystem'
    $null=Invoke-Maintenance
    if ($fixture.Restarts -ne 1) { throw 'Restart' }
    $Action='Recover'
    $fixture.Starts=0
    $fixture.Stopped=@('db','api','client')
    $fixture.WrongClient=$true
    Assert-Rejected { Invoke-Maintenance }
    $fixture.WrongClient=$false
    $fixture.Project='rms-staging'
    Assert-Rejected { Invoke-Maintenance }
    $fixture.Project='restaurantmanagementsystem'
    if ($fixture.Starts) { throw 'Started a service before validating all identities' }
    if ((Invoke-Maintenance).Result -ne 'Recover' -or $fixture.Starts -ne 3) { throw 'Recovery failed' }
    $null=Invoke-Maintenance
    if ($fixture.Starts -ne 3 -or $fixture.Restarts -ne 1) { throw 'Healthy services interrupted' }
    $Action='Backup'
    @'
$folder = "$PSScriptRoot\..\backups\2026-12-20_11-22-33-000"
$folder = [IO.Directory]::CreateDirectory($folder).FullName
foreach ($name in 'database.dump','uploads.tar.gz','images.txt') { Set-Content -LiteralPath "$folder\$name" -Value 'data' }
Write-Host "Location: $folder"
'@ | Set-Content -LiteralPath "$scripts\backup.ps1"
    $null=Invoke-Maintenance
    if (@(Get-History)[0].Kind -notlike 'Manual*') { throw 'Backup history' }
    if ((Get-Dashboard).LastNightly -notlike '*2026-12-19 02:00:00') { throw 'Manual backup masked nightly timestamp' }
    $Action='Rollback'
    "return 'Cancelled'" | Set-Content -LiteralPath "$scripts\deploy.ps1"
    if ((Invoke-Maintenance).Result -ne 'Cancelled') { throw 'Rollback cancellation' }
    $Previous='1.0.6'
    Assert-Rejected { Invoke-Maintenance }
    $Action='Restart'
    Set-Content -LiteralPath "$logs\pending-release.json" -Value '{}'
    $Action='Recover'
    Assert-Rejected { Invoke-Maintenance }
    $Action='Restart'
    Assert-Rejected { Invoke-Maintenance }
    $Version='1.0.10'
    Assert-Rejected { Invoke-Maintenance }
    Write-Host 'Manager maintenance fixture tests passed.'
} finally {
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Path]::GetFileName($root) -match '^RMS manager [0-9a-f]{32}$') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
