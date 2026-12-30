# Offline tests for the PR gate, installer data and manual updater compatibility.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. "$root/scripts/promotion.ps1"
. "$root/scripts/windows-kit.ps1"
. "$root/scripts/production-release.ps1"
function Assert-Rejected([scriptblock]$Test,[string]$Expected) {
    try { & $Test } catch {
        if ($_.Exception.Message -notlike $Expected) { throw }
        return
    }
    throw "Missing guard: $Expected"
}
$repo = 'BakhtiyorSharipov/RestaurantManagementSystem'
$ids = @(Get-ReleaseMigrations $root)
$sample = Get-Content -LiteralPath "$root/tests/fixtures/restaurant-release.json" -Raw | ConvertFrom-Json
$receipt = @{environment='Staging';commit=$sample.commit;version='1.0.9';backup='private-path'
             references=$sample.references;migrationsAfter=($ids -join [Environment]::NewLine)}
$line = Get-PromotionLine $receipt '1.0.9' $sample.commit $ids
$pr = @{base=@{ref='production'};head=@{ref='master';sha=$sample.commit;repo=@{full_name=$repo}};body=$line}
$tags = @('v1.0.8','other')
$prepare = { New-ReleaseManifest $pr $repo $ids $tags }
$manifest = & $prepare
if ($manifest.references.api -cne $sample.references.api -or $manifest.references.client -cne $sample.references.client -or
    $manifest.version -cne '1.0.9' -or $manifest.commit -cne $sample.commit) { throw 'Incorrect promotion.' }
Assert-Rejected { Get-PromotionLine $receipt '1.0.9' $sample.commit @('unknown') } 'Staging receipt*'
$pr.head.ref='feature'
Assert-Rejected $prepare 'Only a same*'
$pr.head.ref='master'
$pr.head.repo.full_name='other/repository'
Assert-Rejected $prepare 'Only a same*'
$pr.head.repo.full_name=$repo
$pr.head.sha='c'*40
Assert-Rejected $prepare 'Stale commit*'
$pr.head.sha=$sample.commit
foreach ($body in '',"$line$([char]10)$line",($line + ' trailing'),($line.Replace('1.0.9','01.0.9'))) {
    $pr.body=$body
    Assert-Rejected $prepare 'Expected one*'
}
$pr.body=$line
foreach ($version in 'v1.0.9','v1.0.10','v2.0.0') {
    $tags=@($version)
    Assert-Rejected $prepare 'Release*'
}
$dir = Join-Path ([IO.Path]::GetTempPath()) ('rms-release-' + [guid]::NewGuid().ToString('N'))
try {
    Export-ProductionKit $root $dir $manifest
    $public = Read-ProductionReceipt "$dir/release.json" '1.0.9' '1.0.7'
    if ($public.backup -or $public.previousImages -or $public.migrations.Count -ne $ids.Count) { throw 'Unexpected public metadata.' }
    $zip = [IO.Compression.ZipFile]::OpenRead("$dir/RMS-Windows.zip")
    try {
        $expected = @(Get-KitFiles $root "$dir/release.json" -NativeKit | ForEach-Object { $_.Replace('\','/') })
        $names = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
        if ($names -match '\.ps(1|d1|m1)$' -or $names -cnotcontains 'scripts/kit-format.txt') { throw 'Expected native kit only.' }
        if (Compare-Object $expected $names -CaseSensitive) { throw 'Incorrect ZIP layout.' }
        if ($names -match 'fixture|\.env|promotion\.ps1|\.git|\.dump|\.tar|\.log') { throw 'Unexpected private file.' }
        if ((Get-FileHash "$dir/kit/scripts/restaurant-release.json").Hash -cne (Get-FileHash "$dir/release.json").Hash) {
            throw 'Installer version differs from update metadata.'
        }
    } finally { $zip.Dispose() }
    $checks = @(Get-Content "$dir/checksums.txt")
    if ($checks.Count -ne 2) { throw 'Incomplete checksums.' }
    foreach ($name in 'release.json','RMS-Windows.zip') {
        if ($checks -cnotcontains ((Get-FileHash "$dir/$name").Hash.ToLowerInvariant() + '  ' + $name)) { throw 'Checksum mismatch.' }
    }
    Assert-Rejected { Export-ProductionKit $root $dir $manifest } 'Expected a new*'
    Write-Host 'Release approval, downgrade protection, package and checksum tests passed.'
} finally {
    if (Test-Path -LiteralPath $dir) {
        $actual = (Resolve-Path -LiteralPath $dir).ProviderPath
        if ($actual -cne [IO.Path]::GetFullPath($dir) -or (Split-Path $actual -Leaf) -notmatch '^rms-release-[a-f0-9]{32}$') {
            throw 'Unexpected test directory.'
        }
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
