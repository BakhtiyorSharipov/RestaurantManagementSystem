# Data-only promotion policy shared by the local operator and CI.
function Get-ReleaseMigrations([string]$Root) {
    $dir = Join-Path $Root 'src/RestaurantManagementSystem.Infrastructure/Migrations'
    $ids = @(Get-ChildItem -LiteralPath $dir -File -ErrorAction Stop |
        Where-Object Name -cmatch '^\d{14}_[A-Za-z0-9_]+\.cs$' |
        Select-Object -ExpandProperty BaseName | Sort-Object)
    if (!$ids.Count) { throw 'No EF migrations found.' }
    return $ids
}

function Get-PromotionLine($Receipt,[string]$Version,[string]$Commit,[string[]]$Migrations) {
    if ($Receipt.environment -cne 'Staging' -or $Receipt.version -cne $Version -or
        $Receipt.commit -cne $Commit -or !$Receipt.backup -or !$Receipt.migrationsAfter -or
        (($Receipt.migrationsAfter -split '\r?\n') -join [char]10) -cne ($Migrations -join [char]10)) {
        throw 'Staging receipt, checked-out commit or EF migration history does not match.'
    }
    $fields = @('RMS-STAGING',$Version,$Commit)
    foreach ($service in 'api','client') {
        $ref = $Receipt.references.$service
        if ($ref -isnot [string] -or $ref -cnotmatch "\Aghcr\.io/bakhtiyorsharipov/rms-$service@(sha256:[a-f0-9]{64})\z") {
            throw "Invalid Staging $service digest."
        }
        $fields += $Matches[1]
    }
    return $fields -join ' '
}

function New-ReleaseManifest($Pull,[string]$Repo,[string[]]$Migrations,[string[]]$Tags) {
    if ($Pull.base.ref -cne 'production' -or $Pull.head.ref -cne 'master' -or
        $Pull.head.repo.full_name -cne $Repo -or $Repo -cne 'BakhtiyorSharipov/RestaurantManagementSystem') {
        throw 'Only a same-repository master to production PR can promote images.'
    }
    $lines = @($Pull.body -split '\r?\n' | Where-Object { $_ -match '^RMS-STAGING\b' })
    $number = '(?:0|[1-9][0-9]{0,8})'
    $pattern = "\ARMS-STAGING ($number\.$number\.$number) ([a-f0-9]{40}) (sha256:[a-f0-9]{64}) (sha256:[a-f0-9]{64})\z"
    if ($lines.Count -ne 1 -or $lines[0] -cnotmatch $pattern) { throw 'Expected one exact RMS-STAGING line from the Staging PC.' }
    $version,$commit,$api,$client = $Matches[1],$Matches[2],$Matches[3],$Matches[4]
    if ($commit -cne $Pull.head.sha -or $api -ceq $client) { throw 'Stale commit or repeated image digest.' }
    # The initial managed Production version predates public release tags.
    foreach ($tag in @('v1.0.7') + $Tags) {
        if ($tag -cmatch '^v(\d+\.\d+\.\d+)$' -and [version]$version -le [version]$Matches[1]) {
            throw "Release $version must be newer than $tag."
        }
    }
    return [ordered]@{
        version=$version; commit=$commit
        references=[ordered]@{
            api="ghcr.io/bakhtiyorsharipov/rms-api@$api"
            client="ghcr.io/bakhtiyorsharipov/rms-client@$client"
        }
        migrations=@($Migrations)
    }
}

function Export-ProductionKit([string]$Root,[string]$OutputDirectory,$Manifest) {
    if (Test-Path -LiteralPath $OutputDirectory) { throw 'Expected a new package directory.' }
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $release = Join-Path $OutputDirectory 'release.json'
    $kit = Join-Path $OutputDirectory 'kit'
    $archive = Join-Path $OutputDirectory 'RMS-Windows.zip'
    [IO.File]::WriteAllText($release,($Manifest | ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
    Copy-RestaurantKit -Root $Root -Destination $kit -ReleaseFile $release -NativeKit
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($kit,$archive)
    $checksums = foreach ($file in $release,$archive) {
        (Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($file)
    }
    [IO.File]::WriteAllLines((Join-Path $OutputDirectory 'checksums.txt'),[string[]]$checksums,[Text.Encoding]::ASCII)
}
