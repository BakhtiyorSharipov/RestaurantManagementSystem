<#
.SYNOPSIS
Preview the optional daily image task. Only -Apply registers the task.
Use Both on the developer laptop and Production on a restaurant PC.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][ValidateSet('Production','Staging','Both')][string]$Environment,
    [ValidatePattern('\A([01][0-9]|2[0-3]):[0-5][0-9]\z')][string]$At='03:00',
    [switch]$Apply, [switch]$Replace
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$name = 'RMS-Image-Retention'
$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$files = @('scripts\environment.ps1','scripts\image-policy.ps1','scripts\image-retention.ps1',
           'scripts\install-image-retention.ps1')
$hashes = @{}
foreach ($file in $files) {
    $stream = [IO.File]::OpenRead((Join-Path $root $file))
    try { $hashes[$file] = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
    finally { $stream.Dispose() }
    if ($hashes[$file] -notmatch '^[A-F0-9]{64}$') { throw "Cannot pin $file." }
}
$json = @{root=$root; hashes=$hashes; environment=$Environment} | ConvertTo-Json -Compress
$launcher = @'
# RMS-Retention-v2 __SCOPE__
$ErrorActionPreference = 'Stop'
$task = '__SETTINGS__' | ConvertFrom-Json
Set-Location -LiteralPath $task.root
foreach ($file in $task.hashes.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath $file.Name -Algorithm SHA256).Hash -cne $file.Value) {
        throw "Image retention paused: $($file.Name) changed. Review and reinstall."
    }
}
$logs = 'D:\RMS-Logs\ImageRetention'
[void][IO.Directory]::CreateDirectory($logs)
Start-Transcript -Path "$logs\$(Get-Date -Format yyyy-MM).log" -Append | Out-Null
try { & .\scripts\image-retention.ps1 -Environment $task.environment -Apply -Scheduled }
catch { Write-Host "Retention stopped: $($_.Exception.Message)"; throw }
finally { Stop-Transcript | Out-Null }
'@
$launcher = $launcher.Replace('__SCOPE__',$Environment).Replace('__SETTINGS__',$json.Replace("'","''"))
[void][scriptblock]::Create($launcher)
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($launcher))
$action = New-ScheduledTaskAction -Execute "$PSHOME\powershell.exe" -WorkingDirectory $root -Argument (
    "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand $encoded"
)
$trigger = New-ScheduledTaskTrigger -Daily -At ([datetime]::ParseExact($At,'HH:mm',[Globalization.CultureInfo]::InvariantCulture))
$principal = New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -StartWhenAvailable -RestartCount 3 -RestartInterval (
    New-TimeSpan -Minutes 15
) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Write-Host "$name daily at $At local time for $account. Scope: $Environment. Keep current and previous."
if (!$Apply -or !$PSCmdlet.ShouldProcess($name,'Enable automatic local image removal')) { return }
if ((git -C $root branch --show-current) -cne 'master' -or $LASTEXITCODE) { throw 'Install from master.' }
$changes = git -C $root status --porcelain -- $files
if ($LASTEXITCODE -or $changes) { throw 'Install from reviewed, committed files only.' }
# Fail before registration if the selected deployment cannot pass preflight.
& "$PSScriptRoot\image-retention.ps1" -Environment $Environment -WhatIf
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force:$Replace
