<#
.SYNOPSIS
Restores a trusted RMS backup into a new, offline recovery sandbox only.
.EXAMPLE
.\scripts\restore.ps1 -Environment Staging -BackupId 2026-12-20_17-34-34-364 -WhatIf
.DESCRIPTION
Environment selects the backup source, never a live restore target. Omit
-WhatIf to run. The container and volumes remain for inspection, even on
failure. Requires a local Docker engine and a cached postgres:16-alpine.
The sandbox retains copies of the two archives. Timeouts stop the Docker
client only. Check the isolated container before retrying.
Run with the source revision matching the backup's migration history.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Staging', 'Production')]
    [string]$Environment,

    [Parameter(Mandatory)]
    [ValidatePattern('\A[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{2}-[0-9]{2}-[0-9]{2}-[0-9]{3}\z')]
    [string]$BackupId
)

$ErrorActionPreference = 'Stop'
$elapsed = [Diagnostics.Stopwatch]::StartNew()
. "$PSScriptRoot\environment.ps1"
$config = Get-RmsEnvironment -Environment $Environment
$backup = Join-Path $config.BackupRoot $BackupId
$image = 'postgres:16-alpine'

function Invoke-RecoveryDocker {
    param([string[]]$Arguments, [int]$Seconds = 60, [string]$Sql)
    $Operation = "Docker $($Arguments[0])"
    if ($Arguments[0] -eq 'exec') {
        $Operation = if ($Sql) { 'Database verification' } else { "Recovery $($Arguments[2])" }
    }
    $Seconds = [Math]::Min($Seconds, 1800 - [int]$elapsed.Elapsed.TotalSeconds)
    if ($Seconds -le 0) { throw 'Recovery exceeded the 30-minute limit.' }

    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = 'docker.exe'
    $info.RedirectStandardInput = [bool]$Sql
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    # Windows PowerShell 5.1 lacks ProcessStartInfo.ArgumentList.
    $info.Arguments = ($Arguments | ForEach-Object {
        '"' + (($_ -replace '(\\*)"', '$1$1\"') -replace '(\\+)$','$1$1') + '"'
    }) -join ' '

    $process = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if ($Sql) {
            $process.StandardInput.WriteLine($Sql)
            $process.StandardInput.Close()
        }
        if (!$process.WaitForExit($Seconds * 1000)) {
            if (!$process.HasExited) { $process.Kill() }
            throw "$Operation timed out after $Seconds seconds."
        }
        if ($process.ExitCode -ne 0) {
            throw "$Operation failed. Docker exit code: $($process.ExitCode)"
        }
        $output = $stdout.GetAwaiter().GetResult().TrimEnd([char[]]@(13,10))
        if ($output.Length) { $output -split '\r?\n' }
    }
    finally {
        $process.Dispose()
    }
}

function Read-RecoveryQuery {
    param([string]$Query)
    Invoke-RecoveryDocker @('exec','-i',$containerId,'psql','-XqAt','-v','ON_ERROR_STOP=1',
        '-U','postgres','-d','recovery') -Sql $Query -Seconds 300
}

Write-Host "[1/5] Checking $Environment backup $backup"
foreach ($path in @($config.BackupRoot, $backup)) {
    $dir = Get-Item -LiteralPath $path
    if (!$dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular directory: $path"
    }
}
foreach ($file in 'database.dump', 'uploads.tar.gz', 'images.txt') {
    $item = Get-Item -LiteralPath (Join-Path $backup $file)
    if ($item.PSIsContainer -or !$item.Length -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Invalid backup file: $file"
    }
}
$names = Get-Content -LiteralPath (Join-Path $backup 'images.txt') |
    ForEach-Object { ($_.Trim() -split '\s+')[0] }
foreach ($name in $config.DbContainer, $config.ApiContainer, $config.ClientContainer) {
    if ($names -cnotcontains $name) { throw "Backup metadata missing $name." }
}
$migrationDir = Join-Path $config.ProjectPath 'src\RestaurantManagementSystem.Infrastructure\Migrations'
$expected = @(Get-ChildItem -LiteralPath $migrationDir -File |
    Where-Object { $_.Name -match '^\d{14}_[^.]+\.cs$' } |
    Select-Object -ExpandProperty BaseName)
if (!$expected.Count) { throw 'No project migrations found.' }
Write-Host "Backup files and environment metadata present. Expected migrations: $($expected.Count)"

$prefix = 'rms-recovery-' + [guid]::NewGuid().ToString('N')
$db = "$prefix-db"
$data = "$prefix-data"
$uploads = "$prefix-uploads"
if (!$PSCmdlet.ShouldProcess($prefix, 'Create two volumes and an isolated PostgreSQL container and restore backup')) {
    return
}

Write-Host "Recovery resources retained for review: $db, $data, $uploads"
Write-Host '[2/5] Creating isolated recovery resources'
Invoke-RecoveryDocker @('image','inspect','--format','{{.Id}}',$image) | Out-Null
$existing = @(Invoke-RecoveryDocker @('volume','ls','-q'))
foreach ($volume in $data, $uploads) {
    if ($existing -contains $volume) { throw "Refusing to reuse $volume." }
    Invoke-RecoveryDocker @('volume','create','--label','purpose=rms-recovery-test',$volume) | Out-Null
}
$oldPassword = $env:POSTGRES_PASSWORD
try {
    $env:POSTGRES_PASSWORD = [guid]::NewGuid().ToString('N')
    $containerId = Invoke-RecoveryDocker @(
        'run','-d','--pull=never','--name',$db,'--network','none','--restart=no',
        '--label','purpose=rms-recovery-test','-e','POSTGRES_PASSWORD','-e','POSTGRES_DB=recovery',
        '--mount',"type=volume,source=$data,target=/var/lib/postgresql/data",
        '--mount',"type=volume,source=$uploads,target=/restored",$image
    )
} finally {
    $env:POSTGRES_PASSWORD = $oldPassword
}
if ($containerId -notmatch '^[a-f0-9]{64}$') { throw 'Invalid recovery container ID.' }
$exec = @('exec',$containerId)
Invoke-RecoveryDocker ($exec + @('sh','-c',
    'for i in $(seq 1 60); do pg_isready -q -h 127.0.0.1 -U postgres -d recovery && exit 0; sleep 1; done; exit 1')) -Seconds 90

# Keep archives on the isolated container's filesystem, outside both volumes.
Invoke-RecoveryDocker ($exec + @('mkdir','-m','700','/backup'))
foreach ($file in 'database.dump','uploads.tar.gz') {
    $source = Join-Path $backup $file
    $localHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
    Invoke-RecoveryDocker @('cp',$source,"${containerId}:/backup/$file") -Seconds 300 | Out-Null
    $digest = Invoke-RecoveryDocker ($exec + @('sha256sum',"/backup/$file")) -Seconds 300
    if ($digest -notmatch '^([a-f0-9]{64})\s+' -or $Matches[1] -ne $localHash) {
        throw "Transfer checksum mismatch: $file"
    }
    Write-Host "$file copied and verified (SHA-256)."
}

Write-Host '[3/5] Validating archives and restoring PostgreSQL'
Invoke-RecoveryDocker ($exec + @('pg_restore','--list','/backup/database.dump')) | Out-Null
$archive = '/backup/uploads.tar.gz'
Invoke-RecoveryDocker ($exec + @('gzip','-t',$archive))
$listing = @(Invoke-RecoveryDocker ($exec + @('tar','-tvzf',$archive)))
$paths = @(Invoke-RecoveryDocker ($exec + @('tar','-tzf',$archive)))
if (!$paths.Count -or $listing.Count -ne $paths.Count -or
    ($listing -match '^[^-d]') -or ($paths -notmatch '^\./') -or ($paths -match '(^|/)\.\.(/|$)')) {
    throw 'Unexpected archive paths or entry types. Only regular files and directories are supported.'
}
Invoke-RecoveryDocker ($exec + @('pg_restore','--exit-on-error','--single-transaction',
    '--no-owner','--no-privileges','-U','postgres','-d','recovery','/backup/database.dump')) -Seconds 900

Write-Host '[4/5] Checking migration IDs and counting rows'
$actual = @(Read-RecoveryQuery 'SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1;')
if (!$actual.Count -or (Compare-Object $expected $actual -CaseSensitive)) {
    throw 'Restored migrations differ from this checkout. Check the backup version.'
}
$rows = @(Read-RecoveryQuery @'
BEGIN READ ONLY;
SELECT format('SELECT %L, count(*) FROM %I.%I;', tablename, schemaname, tablename)
FROM pg_tables WHERE schemaname = 'public' ORDER BY tablename
\gexec
COMMIT;
'@)
$tables = @($rows | ForEach-Object { ($_ -split '\|')[0] })
foreach ($table in '__EFMigrationsHistory','categories','employees','expense_categories','expenses',
    'order_items','order_item_options','order_number_counters','orders','payments','product_options',
    'products','restaurant_settings') {
    if ($tables -cnotcontains $table) { throw "Missing table: $table" }
}
$rows | ForEach-Object { Write-Host $_ }

Write-Host '[5/5] Restoring uploads and comparing file contents with the archive'
Invoke-RecoveryDocker ($exec + @('tar','-xzf',$archive,'-C','/restored')) -Seconds 300
# Read each member directly from the archive. Pass paths as arguments, never shell code.
$fileCount = 0
for ($i = 0; $i -lt $paths.Count; $i++) {
    if ($listing[$i].StartsWith('d')) { continue }
    $path = $paths[$i]
    $hash = Invoke-RecoveryDocker ($exec + @('sh','-c',
        'set -o pipefail; set -f; IFS=; tar -xOzf /backup/uploads.tar.gz -- $1 | sha256sum','sh',$path))
    $restored = Invoke-RecoveryDocker ($exec + @('sha256sum',"/restored/$path"))
    if ($hash -notmatch '^[a-f0-9]{64} ' -or $hash.Substring(0,64) -cne $restored.Substring(0,64)) {
        throw "Restored file checksum mismatch: $path"
    }
    $fileCount++
}
Write-Host "Recovery verified: $($tables.Count) tables, $($actual.Count) migrations, $fileCount files."
Write-Host "Retained container: $db | Volumes: $data, $uploads"
Write-Host ("Recovery duration: {0:N2} seconds." -f $elapsed.Elapsed.TotalSeconds)
