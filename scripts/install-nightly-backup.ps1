<#
.SYNOPSIS
Install a daily Windows task for the interactive Docker Desktop account.
Preview by default. Retention and refreshing the Staging task are separate opt-ins.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidatePattern('^([01][0-9]|2[0-3]):[0-5][0-9]$')][string]$At = '02:00',
    [switch]$WithRetention, [switch]$RefreshStaging, [switch]$Apply, [switch]$Replace
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$taskName = 'RMS-Production-Backup'
$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$tracked = @('scripts\nightly-backup.ps1','scripts\backup-policy.ps1','scripts\backup.ps1',
    'scripts\environment.ps1','scripts\staging-retention.ps1','scripts\install-nightly-backup.ps1')
if ($RefreshStaging) { $tracked += 'scripts\install-staging-task.ps1' }
foreach ($file in $tracked + @('docker-compose.yml','.env')) {
    if (!(Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf)) { throw "Required file missing: $file" }
}
Write-Host "$taskName daily at $At local time for $account. Check for missed backups every 15 minutes."
if ($WithRetention) { Write-Host 'Expire managed backups only: 5 Production nightly, 3 Production pre-release, 2 Staging.' }
if ($RefreshStaging) { Write-Host 'Refresh the existing RMS-Staging-Update task with reviewed file hashes.' }
if ($RefreshStaging) { Get-ScheduledTask -TaskName 'RMS-Staging-Update' -TaskPath '\' -ErrorAction Stop | Out-Null }
function Get-TaskFileHash([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try { return (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
    finally { $stream.Dispose() }
}
$hashes = @{}
foreach ($file in $tracked + @('docker-compose.yml')) {
    $hashes[$file] = Get-TaskFileHash (Join-Path $root $file)
    if ($hashes[$file] -notmatch '^[A-F0-9]{64}$') { throw "Unable to pin $file" }
}
$json = @{root=$root; hashes=$hashes; retention=[bool]$WithRetention} | ConvertTo-Json -Compress
$launcher = @'
$ErrorActionPreference = 'Stop'
$config = '__CONFIG__' | ConvertFrom-Json
Set-Location -LiteralPath $config.root
foreach ($file in $config.hashes.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath $file.Name -Algorithm SHA256).Hash -cne $file.Value) {
        throw "Nightly backup paused: $($file.Name) changed. Review and reinstall."
    }
}
& .\scripts\nightly-backup.ps1 -Apply -WithRetention:($config.retention) -ScheduledAt '__AT__'
'@
$launcher = $launcher.Replace('__AT__',$At).Replace('__CONFIG__',$json.Replace("'","''"))
[void][scriptblock]::Create($launcher)
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($launcher))
$action = New-ScheduledTaskAction -Execute "$PSHOME\powershell.exe" -WorkingDirectory $root -Argument (
    "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand $encoded"
)
$start = [datetime]::ParseExact($At,'HH:mm',[Globalization.CultureInfo]::InvariantCulture)
$trigger = New-ScheduledTaskTrigger -Daily -At $start
$trigger.Repetition = (New-ScheduledTaskTrigger -Once -At $start -RepetitionInterval (
    New-TimeSpan -Minutes 15) -RepetitionDuration (New-TimeSpan -Days 1)).Repetition
$principal = New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
if (!$Apply -or !$PSCmdlet.ShouldProcess($taskName,'Register daily backup with the selected options')) { return }
if ((git -C $root branch --show-current) -cne 'master' -or $LASTEXITCODE) { throw 'Install from master.' }
$changes = git -C $root status --porcelain -- $tracked
if ($LASTEXITCODE -or $changes) { throw 'Install from committed deployment files only.' }
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force:$Replace
if ($RefreshStaging) { & "$PSScriptRoot\install-staging-task.ps1" -Apply -Replace }
