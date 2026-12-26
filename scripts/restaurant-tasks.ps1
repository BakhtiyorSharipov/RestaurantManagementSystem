# Called only on a new server. Pin the installed kit, never a removable drive.
function Register-RestaurantTasks([string]$Root,[switch]$SkipNightly,[switch]$SkipImages) {
    $pins = @{}
    foreach ($file in Get-KitFiles $Root) {
        $pins[$file] = (Get-FileHash -LiteralPath "$Root\$file").Hash
    }
    $json = @{root=$Root;hashes=$pins} | ConvertTo-Json -Compress
    $launcher = @'
$ErrorActionPreference = 'Stop'
$config = '__KIT__' | ConvertFrom-Json
Set-Location -LiteralPath $config.root
if (!(Get-Command docker.exe -CommandType Application -ErrorAction SilentlyContinue)) {
    foreach ($bin in "$env:ProgramFiles\Docker\Docker\resources\bin","$env:LOCALAPPDATA\Programs\DockerDesktop\resources\bin") {
        if (Test-Path -LiteralPath "$bin\docker.exe" -PathType Leaf) { $env:Path += ";$bin"; break }
    }
}
foreach ($file in $config.hashes.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath $file.Name).Hash -cne $file.Value) {
        throw "Installed kit changed: $($file.Name). Review before scheduling again."
    }
}
if ('__JOB__' -eq 'backup') {
    & .\scripts\nightly-backup.ps1 -Apply -WithRetention -ScheduledAt '02:00'
} else {
    $log = "D:\RMS-Logs\Production\images-$(Get-Date -Format yyyy-MM).log"
    Start-Transcript -Path $log -Append | Out-Null
    try { & .\scripts\image-retention.ps1 -Environment Production -Apply -Scheduled }
    finally { Stop-Transcript | Out-Null }
}
'@
    $account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -StartWhenAvailable -RestartCount 3 -RestartInterval (
        New-TimeSpan -Minutes 15
    ) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    foreach ($job in 'backup','images') {
        if (($job -eq 'backup' -and $SkipNightly) -or ($job -eq 'images' -and $SkipImages)) { continue }
        $name = if ($job -eq 'backup') { 'RMS-Production-Backup' } else { 'RMS-Image-Retention' }
        $hour = if ($job -eq 'backup') { 2 } else { 3 }
        $code = $launcher.Replace('__KIT__',$json.Replace("'","''")).Replace('__JOB__',$job)
        if ($job -eq 'images') { $code = "# RMS-Retention-v2 Production`n" + $code }
        [void][scriptblock]::Create($code)
        $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))
        $action = New-ScheduledTaskAction -Execute "$PSHOME\powershell.exe" -WorkingDirectory $Root -Argument (
            "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand $encoded"
        )
        $trigger = New-ScheduledTaskTrigger -Daily -At ([datetime]::Today.AddHours($hour))
        $jobSettings = $settings
        if ($job -eq 'backup') {
            $trigger.Repetition = (New-ScheduledTaskTrigger -Once -At ([datetime]::Today.AddHours($hour)) -RepetitionInterval (
                New-TimeSpan -Minutes 15) -RepetitionDuration (New-TimeSpan -Days 1)).Repetition
            $jobSettings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
        }
        Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Principal $principal -Settings $jobSettings -ErrorAction Stop | Out-Null
        $task = Get-ScheduledTask -TaskName $name -TaskPath '\' -ErrorAction Stop
        if ($task.State -eq 'Disabled' -or $task.Actions.Arguments -cne $action.Arguments) {
            throw "Check scheduled task $name."
        }
    }
}
