<#
.SYNOPSIS
Preview the per-user Windows task. Pass -Apply to install after a manual test.
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply, [switch]$Replace)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$taskName = 'RMS-Staging-Update'
$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
Write-Host "$taskName every five minutes while $account is signed in. Root: $root"
if (!$Apply -or !$PSCmdlet.ShouldProcess($taskName,'Enable automatic Staging updates')) { return }
$files = @('scripts\update-staging.ps1','scripts\environment.ps1','scripts\deploy.ps1',
           'scripts\backup.ps1','scripts\image-policy.ps1','docker-compose.staging.yml')
$hashes = @{}
foreach ($file in $files) {
    $hashes[$file] = (Get-FileHash -LiteralPath (Join-Path $root $file) -Algorithm SHA256).Hash
}
# Pin the approved files so a branch switch cannot silently replace the updater.
# Only the hashes and path are embedded. Credentials stay in .env.staging.
$paramsJson = @{ root=$root; hashes=$hashes } | ConvertTo-Json -Compress
$launcher = @'
$ErrorActionPreference = 'Stop'
$settings = '__SETTINGS__' | ConvertFrom-Json
Set-Location -LiteralPath $settings.root
foreach ($file in $settings.hashes.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath $file.Name -Algorithm SHA256).Hash -ne $file.Value) {
        throw "Staging task paused: $($file.Name) changed. Review and reinstall."
    }
}
& .\scripts\update-staging.ps1 -Apply
'@
$launcher = $launcher.Replace('__SETTINGS__',$paramsJson.Replace("'","''"))
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($launcher))
if ((git -C $root branch --show-current) -cne 'master' -or $LASTEXITCODE) { throw 'Install from master.' }
$changes = git -C $root status --porcelain -- $files
if ($LASTEXITCODE -or $changes) { throw 'Install only from reviewed, committed deployment files.' }
$action = New-ScheduledTaskAction -Execute "$PSHOME\powershell.exe" -WorkingDirectory $root -Argument (
    "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand $encoded"
)
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(5) -RepetitionInterval (New-TimeSpan -Minutes 5)
$principal = New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force:$Replace
