param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("Production", "Staging")]
    [string]$Environment
)

$ErrorActionPreference = "Stop"
$elapsed = [Diagnostics.Stopwatch]::StartNew()

. "$PSScriptRoot\environment.ps1"

$Config = Get-RmsEnvironment -Environment $Environment

$ProjectPath = $Config.ProjectPath
$BackupRoot = $Config.BackupRoot
$UploadsVolume = $Config.UploadsVolume
$DatabaseVolume = $Config.DatabaseVolume
$DbContainer = $Config.DbContainer

$ComposeArgs = @(
    "--project-name", $Config.ProjectName,
    "--env-file", $Config.EnvFile,
    "-f", $Config.ComposeFile
)

# Leave time for cleanup before deploy.ps1's 900-second backup timeout.
function Invoke-BackupDocker {
    param(
        [string]$Operation,
        [string[]]$Arguments,
        [int]$Seconds = 60,
        [switch]$Cleanup
    )

    if (!$Cleanup) {
        $Seconds = [Math]::Min($Seconds, 810 - [int]$elapsed.Elapsed.TotalSeconds)
        if ($Seconds -le 0) { throw "Backup time limit reached before $Operation." }
    }

    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = 'docker.exe'
    $info.WorkingDirectory = $ProjectPath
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
        if (!$process.WaitForExit($Seconds * 1000)) {
            if (!$process.HasExited) { $process.Kill() }
            throw "$Operation timed out after $Seconds seconds."
        }
        if ($process.ExitCode -ne 0) {
            throw "$Operation failed. Docker exit code: $($process.ExitCode)"
        }
        return $stdout.GetAwaiter().GetResult().Trim()
    }
    finally {
        $process.Dispose()
    }
}

function Get-ContainerVolume {
    param(
        [string]$Container,
        [string]$Destination
    )

    $inspectOutput = Invoke-BackupDocker "Container inspection: $Container" @('inspect',$Container)

    $containerInfo = ($inspectOutput -join "`n") | ConvertFrom-Json

    $mounts = @(
        $containerInfo.Mounts | Where-Object {
            $_.Destination -eq $Destination -and
            $_.Type -eq "volume"
        }
    )

    if ($mounts.Count -ne 1) {
        throw "Expected exactly one volume at $Destination in $Container."
    }

    return $mounts[0].Name
}

# --------------------------------------------------
# Validate environment
# --------------------------------------------------

foreach ($path in @($Config.EnvFile, $Config.ComposeFile)) {
    if (!(Test-Path -LiteralPath $path)) {
        throw "Required file not found: $path"
    }
}

$compose = @('compose') + $ComposeArgs
Invoke-BackupDocker 'Compose configuration validation' ($compose + @('config','--quiet')) | Out-Null

foreach ($service in @("db", "api")) {

    $expectedContainer = switch ($service) {
        "db"  { $Config.DbContainer }
        "api" { $Config.ApiContainer }
    }

    $actualId = Invoke-BackupDocker "$service container lookup" ($compose + @('ps','-q',$service))
    $expectedId = Invoke-BackupDocker "$service container validation" @('inspect','--format','{{.Id}}',$expectedContainer)

    if (!$actualId -or $actualId -ne $expectedId) {
        throw "$service container does not match the selected environment."
    }
}

$actualDatabaseVolume = Get-ContainerVolume `
    -Container $DbContainer `
    -Destination "/var/lib/postgresql/data"

if ($actualDatabaseVolume -ne $DatabaseVolume) {
    throw "Database volume does not match the selected environment."
}

$actualUploadsVolume = Get-ContainerVolume `
    -Container $Config.ApiContainer `
    -Destination "/app/wwwroot/uploads"

if ($actualUploadsVolume -ne $UploadsVolume) {
    throw "Uploads volume does not match the selected environment."
}

foreach ($volume in @($DatabaseVolume, $UploadsVolume)) {
    Invoke-BackupDocker "Volume validation: $volume" @('volume','inspect',$volume) | Out-Null
}

Write-Host "Environment isolation validated." -ForegroundColor Green

# --------------------------------------------------
# Prepare backup directory
# --------------------------------------------------

$Timestamp = Get-Date -Format "yyyy-MM-dd_HH-mm-ss-fff"
$BackupPath = Join-Path $BackupRoot $Timestamp

New-Item -ItemType Directory -Force -Path $BackupRoot | Out-Null
New-Item -ItemType Directory -Path $BackupPath | Out-Null

$BackupId = [guid]::NewGuid().ToString("N")
$DumpFile = "/tmp/rms-backup-$BackupId.dump"
$VerifyFile = "/tmp/rms-verify-$BackupId.dump"
$helper = "rms-uploads-backup-$BackupId"
$helperAttempted = $false
$archive = Join-Path $BackupPath 'uploads.tar.gz'

try {
    Write-Host "`nStarting RMS $Environment backup..." -ForegroundColor Cyan

    # --------------------------------------------------
    # 1. Database backup
    # --------------------------------------------------

    Write-Host "[1/5] Backing up PostgreSQL..."

    Invoke-BackupDocker 'Database dump creation' ($compose + @(
        'exec','-T','db','sh','-c',
        'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc -f "$1"',
        'sh',$DumpFile
    )) -Seconds 600 | Out-Null

    Invoke-BackupDocker 'Database dump copy' @('cp',"${DbContainer}:$DumpFile","$BackupPath\database.dump") -Seconds 300 | Out-Null

    # --------------------------------------------------
    # 2. Validate database archive
    # --------------------------------------------------

    Write-Host "[2/5] Validating database backup..."

    Invoke-BackupDocker 'Database verification copy' @('cp',"$BackupPath\database.dump","${DbContainer}:$VerifyFile") -Seconds 300 | Out-Null
    Invoke-BackupDocker 'PostgreSQL archive validation' @('exec',$DbContainer,'pg_restore','--list',$VerifyFile) | Out-Null

    # --------------------------------------------------
    # 3. Uploads backup
    # --------------------------------------------------

    Write-Host "[3/5] Backing up uploaded files..."

    $uploadTime = [Diagnostics.Stopwatch]::StartNew()
    # Validate the Linux archive before copying it out of the stopped helper.
    $command = 'cd /tmp && tar -czf uploads.tar.gz -C /source . && gzip -t uploads.tar.gz && tar -tzf uploads.tar.gz >/dev/null && sha256sum uploads.tar.gz'
    $helperAttempted = $true
    $helperId = Invoke-BackupDocker 'Create uploads helper' @(
        'create','--pull=never','--name',$helper,'--network','none',
        '--label',"rms.backup=$BackupId",
        '--mount',"type=volume,source=$UploadsVolume,target=/source,readonly",
        'alpine:3.21','sh','-c',$command
    )
    if ($helperId -notmatch '^[a-f0-9]{64}$') { throw 'Invalid uploads helper ID.' }
    $digest = Invoke-BackupDocker 'Compress and validate uploads' @('start','-a',$helperId) -Seconds 300
    $state = Invoke-BackupDocker 'Check uploads helper' @('inspect','--format','{{.State.Status}}:{{.State.ExitCode}}',$helperId)
    if ($state -ne 'exited:0' -or $digest -notmatch '^([a-f0-9]{64})\s+uploads\.tar\.gz$') {
        throw 'Uploads helper failed or returned an invalid checksum.'
    }
    $expectedHash = $Matches[1]
    Invoke-BackupDocker 'Copy uploads archive' @('cp',"${helperId}:/tmp/uploads.tar.gz",$archive) -Seconds 300 | Out-Null

    # --------------------------------------------------
    # 4. Validate uploads archive
    # --------------------------------------------------

    Write-Host "[4/5] Validating uploads archive..."

    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expectedHash) {
        throw 'Copied uploads archive failed SHA-256 verification.'
    }
    Write-Host ("Uploads verified in {0:N2} seconds." -f $uploadTime.Elapsed.TotalSeconds)

    # --------------------------------------------------
    # 5. Save deployment information
    # --------------------------------------------------

    Write-Host "[5/5] Saving deployment information..."

    $imageInfo = Invoke-BackupDocker 'Deployment information collection' ($compose + @('images'))
    if (!$imageInfo) { throw 'Missing deployment information.' }

    $imageInfo | Out-File "$BackupPath\images.txt"

    foreach ($file in @(
        "database.dump",
        "uploads.tar.gz",
        "images.txt"
    )) {
        $filePath = Join-Path $BackupPath $file

        if (!(Test-Path -LiteralPath $filePath)) {
            throw "Backup file is missing: $file"
        }

        if ((Get-Item -LiteralPath $filePath).Length -eq 0) {
            throw "Backup file is empty: $file"
        }
    }

    Write-Host "`nRMS backup completed and validated!" -ForegroundColor Green
    Write-Host "Environment: $Environment" -ForegroundColor Green
    Write-Host "Location: $BackupPath" -ForegroundColor Green
}
catch {
    Write-Host "`nBACKUP FAILED: $_" -ForegroundColor Red
    throw
}
finally {
    if ($helperAttempted) {
        try {
            # A timed-out create can leave a container even without returning its ID.
            $owned = Invoke-BackupDocker 'Find uploads helper' @(
                'ps','-aq','--no-trunc','--filter',"label=rms.backup=$BackupId",
                '--filter',"name=^/$helper$"
            ) -Seconds 15 -Cleanup
            if ($owned) {
                if ($owned -notmatch '^[a-f0-9]{64}$') { throw 'Ambiguous helper ID.' }
                Invoke-BackupDocker 'Remove uploads helper' @('rm','-f',$owned) -Seconds 15 -Cleanup | Out-Null
            }
        } catch {
            Write-Warning "Check temporary container $helper. $_"
        }
    }
    try {
        Invoke-BackupDocker 'Remove temporary database dumps' @('exec',$DbContainer,'rm','-f',$DumpFile,$VerifyFile) -Seconds 15 -Cleanup | Out-Null
    } catch {
        Write-Warning "Temporary database backup cleanup failed. $_"
    }
    Write-Host ("Backup duration: {0:N2} seconds." -f $elapsed.Elapsed.TotalSeconds)
}
