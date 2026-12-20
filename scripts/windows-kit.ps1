# Shared allowlist for CI packaging and copying the portable kit onto a new PC.
function Get-KitFiles([string]$Root) {
    'docker-compose.yml'
    'docs\windows-install.md'
    'scripts\restaurant-release.json'
    foreach ($name in 'windows-kit','install-restaurant','restaurant-tasks','environment',
        'backup','backup-policy','nightly-backup','staging-retention','restore','deploy',
        'production-release','update','rollback','rollback-policy','image-policy','image-retention') {
        "scripts\$name.ps1"
    }
    $dir = 'src\RestaurantManagementSystem.Infrastructure\Migrations'
    $manifest = Get-Content -LiteralPath "$Root\scripts\restaurant-release.json" -Raw | ConvertFrom-Json
    if (!$manifest.migrations.Count) { throw 'Missing migration list.' }
    foreach ($id in $manifest.migrations) {
        if ($id -cnotmatch '\A[0-9]{14}_[A-Za-z0-9_]+\z') { throw 'Unexpected migration ID.' }
        "$dir\$id.cs"
    }
}

function Copy-RestaurantKit([string]$Root,[string]$Destination,[switch]$FromRepository) {
    foreach ($file in Get-KitFiles $Root) {
        # Never package a developer's ignored Production Compose file.
        $inputName = if ($FromRepository -and $file -eq 'docker-compose.yml') {
            'docker-compose.restaurant.yml'
        } else { $file }
        $source = Get-Item -LiteralPath "$Root\$inputName" -ErrorAction Stop
        if ($source.PSIsContainer -or ($source.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected kit file $file."
        }
        $target = Join-Path $Destination $file
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.File]::Copy($source.FullName,$target,$false)
    }
}
