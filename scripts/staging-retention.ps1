<#
.SYNOPSIS
Preview expired, updater-managed Staging releases. -Apply requires explicit consent.
Never prune Docker, remove volumes, or touch pre-automation backups.
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply, [switch]$BackupsOnly)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
$target = Get-RmsEnvironment Staging
$root = 'D:\RMS-Logs\Staging'
if (!(Test-Path -LiteralPath $root -PathType Container)) { Write-Host 'No managed releases.'; return }
$mutex = [Threading.Mutex]::new($false,'Global\RMS-deploy-rms-staging')
$held = $false
try {
    $held = $mutex.WaitOne(0)
    if (!$held -or (Test-Path -LiteralPath "$root\pending.json")) { throw 'Deployment active or incomplete.' }
    $releases = @(Get-ChildItem -LiteralPath $root -File -Filter 'release-*.json' |
        ForEach-Object {
            if ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected receipt.' }
            $r = Get-Content -Raw -LiteralPath $_.FullName | ConvertFrom-Json
            if ($r.version -notmatch '^\d+\.\d+\.\d+$' -or $_.Name -cne "release-$($r.version).json" -or
                $r.commit -cnotmatch '^[a-f0-9]{40}$' -or
                [IO.Path]::GetDirectoryName($r.backup) -cne $target.BackupRoot -or
                [IO.Path]::GetFileName($r.backup) -notmatch '^\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}$') {
                throw 'Invalid managed Staging receipt.'
            }
            $r
        } |
        Sort-Object { [version]$_.version } -Descending)
    if ($releases.Count -le 2) { Write-Host 'No expired managed releases.'; return }
    $latest = $releases[0]
    if (Test-Path -LiteralPath "$root\rollback-$($latest.version).json") {
        Write-Host 'Latest release rolled back. Keeping all Staging backups until the next deployment.'
        return
    }
    if ($latest.previous -ne $releases[1].version) {
        $prior = @($releases | Where-Object version -eq $latest.previous)
        if ($prior.Count -ne 1) { throw 'Missing previous release.' }
        $others = @($releases | Where-Object { $_.version -notin @($latest.version,$latest.previous) })
        foreach ($skipped in $others) {
            if ([version]$skipped.version -le [version]$latest.previous) { continue }
            $event = Get-Content -Raw -LiteralPath "$root\rollback-$($skipped.version).json" | ConvertFrom-Json
            if ($event.environment -cne 'Staging' -or $event.from -cne $skipped.version -or
                $event.to -cne $latest.previous -or $event.rejectedCommit -cne $skipped.commit) {
                throw 'Unverified gap in Staging release history.'
            }
        }
        $releases = @($latest,$prior[0]) + $others
    }
    if (@($releases.backup | Sort-Object -Unique).Count -ne $releases.Count) { throw 'Duplicate backup paths.' }
    foreach ($path in @((Split-Path -Parent $target.BackupRoot),$target.BackupRoot,$latest.backup,$releases[1].backup)) {
        if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected backup.' }
    }
    foreach ($kept in $releases[0..1]) {
        if ([IO.Path]::GetDirectoryName($kept.backup) -cne $target.BackupRoot) { throw 'Unexpected backup root.' }
        foreach ($name in 'database.dump','uploads.tar.gz','images.txt') {
            $item = Get-Item -LiteralPath (Join-Path $kept.backup $name)
            if ($item.PSIsContainer -or !$item.Length -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Retained backup incomplete.'
            }
        }
    }
    foreach ($service in 'api','client') {
        $running = docker.exe inspect --format '{{.Image}}' $target[$service + 'Container']
        if ($LASTEXITCODE -or $running -cne $latest.images.$service) { throw 'Running release differs.' }
    }
    foreach ($release in $releases[2..($releases.Count-1)]) {
        if ($release.version -notmatch '^\d+\.\d+\.\d+$' -or
            [version]$release.version -ge [version]$latest.previous) { throw 'Unexpected release ordering.' }
        foreach ($service in 'api','client') {
            if ($BackupsOnly) { break }
            $tag = "$($target[$service + 'Image']):$($release.version)"
            $id = docker.exe image ls --no-trunc -q $tag
            if ($LASTEXITCODE) { throw 'Docker lookup failed.' }
            if (!$id) { continue }
            if ($id -cne $release.images.$service) { throw "Tag changed: $tag" }
            Write-Host "Expired Staging tag: $tag"
            if ($Apply -and $PSCmdlet.ShouldProcess($tag,'Remove expired Staging tag')) {
                docker.exe image rm --no-prune $tag
                if ($LASTEXITCODE) { throw "Could not remove $tag" }
            }
        }
        $dir = [string]$release.backup
        if ([IO.Path]::GetDirectoryName($dir) -cne $target.BackupRoot -or
            [IO.Path]::GetFileName($dir) -notmatch '^\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}$' -or
            $dir -in @($latest.backup,$releases[1].backup)) { throw 'Unexpected backup path.' }
        if (!(Test-Path -LiteralPath $dir)) { continue }
        $files = @(Get-ChildItem -LiteralPath $dir -Force)
        $allowed = @('database.dump','uploads.tar.gz','images.txt')
        if ($files.Count -ne 3 -or ($files | Where-Object { $_.PSIsContainer -or $_.Name -cnotin $allowed }) -or
            (@(Get-Item -LiteralPath $dir,$target.BackupRoot,(Split-Path -Parent $target.BackupRoot)) + $files |
                Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint })) {
            throw 'Unexpected backup contents or redirected path.'
        }
        Write-Host "Expired Staging backup: $dir"
        if ($Apply -and $PSCmdlet.ShouldProcess($dir,'Remove three expired Staging backup files')) {
            foreach ($file in $files) { Remove-Item -LiteralPath $file.FullName -ErrorAction Stop }
            [IO.Directory]::Delete($dir,$false)
        }
    }
} finally {
    if ($held) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
