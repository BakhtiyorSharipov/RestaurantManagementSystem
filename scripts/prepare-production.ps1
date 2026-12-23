# Read-only. Run on the Staging PC after testing. Outputs only public metadata.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\promotion.ps1"
. "$PSScriptRoot\environment.ps1"
$target = Get-RmsEnvironment Staging
$root = $target.ProjectPath
$logs = 'D:\RMS-Logs\Staging'
$commit = git -C $root rev-parse HEAD
if ($LASTEXITCODE -or $commit -cnotmatch '^[a-f0-9]{40}$') { throw 'Check out tested master.' }
$branch = git -C $root branch --show-current
if ($LASTEXITCODE -or $branch -cne 'master') { throw 'Run on master after syncing and testing Staging.' }
$lines = @(Get-Content -LiteralPath $target.EnvFile | Where-Object { $_ -match '^RMS_VERSION=' })
if ($lines.Count -ne 1 -or $lines[0] -cnotmatch '^RMS_VERSION=(\d+\.\d+\.\d+)\s*$') { throw 'Invalid Staging version.' }
$version = $Matches[1]
if ((Test-Path "$logs\pending.json") -or (Test-Path "$logs\rollback-$version.json")) {
    throw 'Staging release is pending or rolled back.'
}
$receipt = Get-Content -LiteralPath "$logs\release-$version.json" -Raw | ConvertFrom-Json
$line = Get-PromotionLine $receipt $version $commit (Get-ReleaseMigrations $root)
foreach ($service in 'api','client','db') {
    $name = $target[$service + 'Container']
    $info = docker.exe inspect $name | ConvertFrom-Json
    if ($LASTEXITCODE -or !$info.State.Running -or $info.Config.Labels.'com.docker.compose.project' -cne $target.ProjectName -or
        ($service -ne 'client' -and $info.State.Health.Status -cne 'healthy')) { throw "Check Staging $service." }
    if ($service -eq 'db') { continue }
    $image = docker.exe image inspect $receipt.references.$service | ConvertFrom-Json
    if ($LASTEXITCODE -or $image.Id -cne $receipt.images.$service -or $info.Image -cne $image.Id -or
        $image.Config.Labels.'org.opencontainers.image.revision' -cne $commit) { throw "Staging $service identity mismatch." }
}
if ((Invoke-WebRequest -UseBasicParsing $target.FrontendUrl -TimeoutSec 10 -MaximumRedirection 0).StatusCode -ne 200) {
    throw 'Staging frontend unavailable.'
}
Write-Host 'After testing, open this pre-filled PR and review both image digests before merging:'
Write-Host ("https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/compare/production...master?quick_pull=1&title=Release%20v$version&body=" + [uri]::EscapeDataString($line))
Write-Output $line
