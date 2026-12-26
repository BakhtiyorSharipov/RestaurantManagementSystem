# Build only. Production signing stays in the protected publication job.
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
$dir = (Resolve-Path -LiteralPath $Directory).ProviderPath
$archive = Join-Path $dir 'RMS-Windows.zip'
$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -LiteralPath "$dir/checksums.txt") -cnotcontains "$hash  RMS-Windows.zip") {
    throw 'Kit checksum mismatch.'
}
$project = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/RestaurantManagementSystem.Manager'
$build = Join-Path $dir 'setup-build'
$version = (Get-Content "$dir/release.json" -Raw | ConvertFrom-Json).version
if ($version -cnotmatch '^\d+\.\d+\.\d+$') { throw 'Invalid Manager release version.' }
dotnet publish $project -c Release -r win-x64 --self-contained true "-p:Version=$version" -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true "-p:SetupKit=$archive" -o $build
if ($LASTEXITCODE) { throw 'Setup publish failed.' }
$exe = Join-Path $build 'RestaurantManagementSystem.Manager.exe'
[IO.File]::Copy($exe,(Join-Path $dir 'RMS-Setup.exe'),$false)
Write-Host "Packaged RMS-Setup.exe with Windows kit SHA256 $hash."
