# Shared allowlist for CI packaging and copying the portable kit onto a new PC.
function Get-KitFiles([string]$Root,[string]$ManifestPath = "$Root\scripts\restaurant-release.json") {
    'docker-compose.yml'
    'docs\windows-install.md'
    'docs\manager.md'
    'scripts\restaurant-release.json'
    foreach ($name in 'windows-kit','install-restaurant','restaurant-tasks','environment',
        'backup','backup-policy','nightly-backup','staging-retention','restore','deploy',
        'production-release','update','rollback','rollback-policy','image-policy','image-retention') {
        "scripts\$name.ps1"
    }
    $dir = 'src\RestaurantManagementSystem.Infrastructure\Migrations'
    $manifest = Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json
    if (!$manifest.migrations.Count) { throw 'Missing migration list.' }
    foreach ($id in $manifest.migrations) {
        if ($id -cnotmatch '\A[0-9]{14}_[A-Za-z0-9_]+\z') { throw 'Unexpected migration ID.' }
        "$dir\$id.cs"
    }
}

function Copy-RestaurantKit([string]$Root,[string]$Destination,[string]$ReleaseFile) {
    $manifest = if ($ReleaseFile) { $ReleaseFile } else { "$Root\scripts\restaurant-release.json" }
    foreach ($file in Get-KitFiles $Root $manifest) {
        # Never package a developer's ignored Production Compose file.
        $inputPath = if ($ReleaseFile -and $file -eq 'docker-compose.yml') {
            "$Root\docker-compose.restaurant.yml"
        } elseif ($file -eq 'scripts\restaurant-release.json') { $manifest }
        else { "$Root\$file" }
        $source = Get-Item -LiteralPath $inputPath -ErrorAction Stop
        if ($source.PSIsContainer -or ($source.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected kit file $file."
        }
        $target = Join-Path $Destination ($file.Replace('\','/'))
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        if (!$ReleaseFile -and $Destination -ieq 'C:\RMS' -and $file.EndsWith('.ps1')) {
            # Materialize the fixed installation paths before the installed tasks pin these scripts.
            $text = [IO.File]::ReadAllText($source.FullName).Replace('D:\RMS','C:\RMS')
            $writer = [IO.File]::Open($target,[IO.FileMode]::CreateNew)
            try {
                $bytes = [Text.Encoding]::UTF8.GetBytes($text)
                $writer.Write($bytes,0,$bytes.Length)
            } finally { $writer.Dispose() }
        } else { [IO.File]::Copy($source.FullName,$target,$false) }
    }
}
