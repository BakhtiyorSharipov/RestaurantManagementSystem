<#
.SYNOPSIS
Upgrade an existing RMS installation. -WhatIf performs read-only preflight.
.EXAMPLE
.\scripts\deploy.ps1 -Environment Staging -Version 1.0.2 -WhatIf
.EXAMPLE
.\scripts\deploy.ps1 -Environment Staging -Version 1.0.3 -UseExistingImages -SimulateFailure -WhatIf
.NOTES
Windows PowerShell 5.1, local Docker Desktop. Run during a maintenance window.
Production requires interactive confirmation. A verified Production release
can request the existing opt-in retention task after unlocking.
UseExistingImages requires both local target tags and skips the build only.
SimulateFailure requires distinct, trusted, schema-compatible Staging images.
It skips migrations and deliberately fails after health checks, before saving
the candidate version. Expect a nonzero exit even after a verified rollback.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][ValidateSet('Staging','Production')][string]$Environment,
    [Parameter(Mandatory)][ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$Version,
    [ValidateRange(1,1024)][int]$MinimumFreeGB = 10,
    [switch]$UseExistingImages,
    [switch]$ManualRollback,
    [ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$ManagerRollbackFrom,
    [switch]$PreviewRegistryImages,
    [ValidateNotNullOrEmpty()][string]$ProductionReceipt,
    [ValidatePattern('\A[0-9a-f]{64}\z')][string]$ManagerDigest,
    [ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$ManagerFrom,
    [switch]$PassThru,
    [switch]$SimulateFailure
)

$ErrorActionPreference = 'Stop'
if ($ManagerRollbackFrom -and (!$ManualRollback -or $Environment -ne 'Production')) {
    throw 'Manager rollback requires manual Production rollback mode.'
}
if (($ManagerDigest -or $ManagerFrom) -and (!$ProductionReceipt -or !$ManagerDigest -or !$ManagerFrom)) {
    throw 'Manager requires a Production receipt, its digest and the installed version.'
}
if ($ManualRollback -and (!$UseExistingImages -or $ProductionReceipt -or $PreviewRegistryImages -or $SimulateFailure)) {
    throw 'Manual rollback requires the verified local image pair only.'
}
if ($ProductionReceipt -and ($Environment -ne 'Production' -or $UseExistingImages -or $PreviewRegistryImages -or $SimulateFailure)) {
    throw 'Production receipts cannot be combined with Staging or other image selection options.'
}
if ($PreviewRegistryImages -and (!$WhatIfPreference -or $Environment -ne 'Staging' -or $UseExistingImages)) {
    throw 'Registry preview requires Staging -WhatIf without local images.'
}
if ($SimulateFailure -and $Environment -ne 'Staging') {
    throw 'Failure simulation is permitted only in Staging.'
}
if ($SimulateFailure -and !$UseExistingImages) {
    throw 'Failure simulation requires -UseExistingImages.'
}
. "$PSScriptRoot\environment.ps1"
$config = Get-RmsEnvironment -Environment $Environment
if ($SimulateFailure -and ($config.Name -ne 'Staging' -or $config.ProjectName -cne 'rms-staging')) {
    throw 'Refusing simulation outside the Staging Compose project.'
}
$backupScript = Join-Path $PSScriptRoot 'backup.ps1'
$compose = @('compose','--project-name',$config.ProjectName,'--env-file',$config.EnvFile,'-f',$config.ComposeFile)
$versionPattern = '(?m)^RMS_VERSION=([0-9]+\.[0-9]+\.[0-9]+)[ \t]*(?=\r?$)'
$containers = @{db=$config.DbContainer; api=$config.ApiContainer; client=$config.ClientContainer}

# Keep overrides local to each child. Never print rendered Compose configuration,
# database credentials or raw command output in error messages.
function Invoke-DeployProcess {
    param([string]$Step, [string[]]$Arguments, [string]$Tag, [int]$Seconds=45,
          [string]$Exe='docker.exe', [switch]$ProgressUpdates)
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    $info.WorkingDirectory = $config.ProjectPath
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    # Windows argument quoting, including embedded quotes and trailing backslashes.
    $info.Arguments = ($Arguments | ForEach-Object {
        '"' + (($_ -replace '(\\*)"', '$1$1\"') -replace '(\\+)$','$1$1') + '"'
    }) -join ' '
    foreach ($key in $composeKeys) { $info.EnvironmentVariables.Remove($key) }
    $info.EnvironmentVariables['RMS_VERSION'] = $Tag
    $process = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($ProgressUpdates -and $timer.Elapsed.TotalSeconds -lt $Seconds -and !$process.WaitForExit(15000)) {
            Write-Host "$Step still running after $([int]$timer.Elapsed.TotalSeconds) seconds."
        }
        if (!$process.WaitForExit([Math]::Max(0, [int]($Seconds * 1000 - $timer.ElapsedMilliseconds)))) {
            $runState.Uncertain = $true
            & taskkill.exe /PID $process.Id /T /F *> $null
            throw "$Step timed out. Check Docker for unfinished work before retrying."
        }
        if ($process.ExitCode -ne 0) {
            throw "$Step failed (exit $($process.ExitCode))."
        }
        return $stdout.GetAwaiter().GetResult().Trim()
    } finally {
        $process.Dispose()
    }
}

function Get-ImageIds([string]$Tag) {
    $ids = @{}
    foreach ($service in 'api','client') {
        $ref = "$($config[$service + 'Image']):$Tag"
        $id = Invoke-DeployProcess "Check $ref" @('image','ls','--no-trunc','-q',$ref) $Tag
        if ($id -and $id -notmatch '^sha256:[a-f0-9]{64}$') { throw "Ambiguous image: $ref" }
        $ids[$service] = $id
    }
    return $ids
}

function Assert-ComposeTarget([string]$Tag) {
    $json = Invoke-DeployProcess 'Resolve Compose' ($compose + @('config','--format','json')) $Tag
    $model = $json | ConvertFrom-Json
    if ($model.name -cne $config.ProjectName -or
        $model.services.api.image -cne "$($config.ApiImage):$Tag" -or
        $model.services.client.image -cne "$($config.ClientImage):$Tag" -or
        $model.services.db.image -cne 'postgres:16-alpine') {
        throw 'Unexpected Compose project or images.'
    }
    foreach ($service in 'api','db') {
        $volume = if ($service -eq 'db') { $config.DatabaseVolume } else { $config.UploadsVolume }
        $mounts = @($model.services.$service.volumes)
        if ($mounts.Count -ne 1 -or $mounts[0].type -ne 'volume' -or
            $model.volumes.($mounts[0].source).name -cne $volume -or
            $mounts[0].target -cne $mountPaths[$service]) {
            throw "Unexpected Compose storage for $service."
        }
    }
    foreach ($service in 'db','api','client') {
        $svc = $model.services.$service
        if ($svc.container_name -and $svc.container_name -cne $containers[$service]) {
            throw "Unexpected container name for $service."
        }
    }
    if ($model.services.client.ports[0].published -ne ([uri]$config.FrontendUrl).Port) {
        throw 'Unexpected frontend port.'
    }
}

function Assert-RunningRelease([string]$Tag, [hashtable]$Images) {
    foreach ($service in 'db','api','client') {
        $name = $containers[$service]
        $raw = Invoke-DeployProcess "Inspect $name" @('container','inspect',$name) $Tag
        $item = ($raw | ConvertFrom-Json)[0]
        if ($item.Config.Labels.'com.docker.compose.project' -cne $config.ProjectName -or
            $item.Config.Labels.'com.docker.compose.service' -cne $service -or
            !$item.State.Running -or ($service -ne 'client' -and $item.State.Health.Status -ne 'healthy')) {
            throw "Unexpected identity or health for $name."
        }
        if ($service -ne 'db' -and (!$Images[$service] -or $item.Image -cne $Images[$service] -or
            $item.Config.Image -cne "$($config[$service + 'Image']):$Tag")) {
            throw "Running image differs from the expected $name release."
        }
        if ($service -ne 'client') {
            $expected = if ($service -eq 'db') { $config.DatabaseVolume } else { $config.UploadsVolume }
            $mount = @($item.Mounts | Where-Object { $_.Destination -ceq $mountPaths[$service] })
            if ($mount.Count -ne 1 -or $mount[0].Type -ne 'volume' -or $mount[0].Name -cne $expected) {
                throw "Unexpected live volume for $name."
            }
        }
        if ($service -eq 'db') {
            if ($runState.DatabaseId -and $runState.DatabaseId -ne $item.Id) { throw 'Database container changed.' }
            $runState.DatabaseId = $item.Id
        }
    }
    $response = Invoke-WebRequest $config.FrontendUrl -UseBasicParsing -TimeoutSec 10 -MaximumRedirection 0
    if ($response.StatusCode -ne 200) { throw 'Frontend HTTP check failed.' }
}

function Get-MigrationHistory {
    $query = 'SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1'
    $command = 'exec psql -XqAt -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "$1"'
    $history = Invoke-DeployProcess 'Read EF history' @('exec',$runState.DatabaseId,'sh','-c',$command,'sh',$query) $previous
    if (!$history) { throw 'Empty migration history.' }
    return $history
}

function Invoke-ApplicationSwitch([string]$Tag, [hashtable]$Images) {
    # Never recreate the database or implicitly pull a different tag.
    $options = @('up','-d','--no-deps','--no-build','--pull','never','--wait','--wait-timeout','150','api','client')
    Invoke-DeployProcess "Start release $Tag" ($compose + $options) $Tag 210 | Out-Null
    Assert-RunningRelease $Tag $Images
}

function Assert-FreeSpace {
    $roots = @(($env:SystemDrive + '\'), $config.ProjectPath, $config.BackupRoot)
    foreach ($root in ($roots | ForEach-Object { [IO.Path]::GetPathRoot($_) } | Sort-Object -Unique)) {
        $free = [IO.DriveInfo]::new($root).AvailableFreeSpace
        Write-Host "$root free: $([math]::Round($free / 1GB,2)) GiB"
        if ($free -lt $MinimumFreeGB * 1GB) {
            if ($WhatIfPreference) { Write-Warning "Deployment blocked: $root needs $MinimumFreeGB GiB free." }
            else { throw "Deployment blocked: $root needs $MinimumFreeGB GiB free." }
        }
    }
}

function Save-ReleaseVersion {
    $path = $config.EnvFile
    $temp = "$path.$([guid]::NewGuid().ToString('N')).tmp"
    try {
        $updated = [regex]::Replace($original, $versionPattern, "RMS_VERSION=$Version")
        [IO.File]::WriteAllText($temp, $updated, [Text.UTF8Encoding]::new($false))
        if ([IO.File]::ReadAllText($path) -cne $original) { throw 'Environment file changed during deployment.' }
        [IO.File]::Replace($temp, $path, [System.Management.Automation.Language.NullString]::Value)
    } finally {
        if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
    }
}

$mountPaths = @{db='/var/lib/postgresql/data'; api='/app/wwwroot/uploads'}
$runState = @{Uncertain=$false; DatabaseId=$null}
$lock = [Threading.Mutex]::new($false, "Global\RMS-deploy-$($config.ProjectName)")
$locked = $false
try {
    try { $locked = $lock.WaitOne(0) }
    catch [Threading.AbandonedMutexException] {
        $locked = $true
        throw 'Previous deployment interrupted. Inspect running versions and migration state.'
    }
    if (!$locked) { throw "Another deployment is active for $Environment." }
    foreach ($path in $config.EnvFile, $config.ComposeFile, $backupScript) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing file: $path" }
    }
    if ($config.Name -eq 'Production') {
        . "$PSScriptRoot\backup-policy.ps1"
        $releaseRoot = 'D:\RMS-Logs\Production'
        $pending = Join-Path $releaseRoot 'pending-release.json'
        if (Test-Path -LiteralPath $pending) { throw "Inspect the previous incomplete release before proceeding: $pending" }
        foreach ($dir in (Split-Path -Parent $config.BackupRoot),$config.BackupRoot) {
            if (Test-Path -LiteralPath $dir) { Assert-RmsDirectory $dir }
        }
    }
    $original = [IO.File]::ReadAllText($config.EnvFile)
    if ([regex]::Matches($original,'(?im)^\s*(?:export\s+)?RMS_VERSION\s*=').Count -ne 1 -or
        $original -cnotmatch $versionPattern) { throw 'Expected one RMS_VERSION=X.Y.Z line.' }
    $previous = $Matches[1]
    if ($ManagerRollbackFrom -and $ManagerRollbackFrom -cne $previous) {
        throw 'Production version changed. Refresh before rolling back.'
    }
    if ($previous -eq $Version) { throw 'This version is already configured.' }
    if ($ManualRollback) {
        . "$PSScriptRoot\rollback-policy.ps1"
        $sourceReceipt = Read-RollbackSource $config.Name $previous
        $releaseRoot = "D:\RMS-Logs\$($config.Name)"
        if ($config.Name -eq 'Staging') { $pending = Join-Path $releaseRoot 'pending.json' }
        $receiptPath = Join-Path $releaseRoot "rollback-$previous.json"
    }
    if ($ProductionReceipt) {
        . "$PSScriptRoot\production-release.ps1"
        $release = Read-ProductionReceipt $ProductionReceipt $Version $previous
        if ($ManagerDigest) {
            # Windows PowerShell's Get-FileHash can skip path resolution under -WhatIf.
            $sha = [Security.Cryptography.SHA256]::Create()
            try {
                $bytes = [IO.File]::ReadAllBytes((Get-Item -LiteralPath $ProductionReceipt).FullName)
                $actual = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')
            } finally { $sha.Dispose() }
            if ($previous -cne $ManagerFrom -or $actual -ne $ManagerDigest) {
                throw 'Installation or release changed. Check again.'
            }
        }
        $receiptPath = Join-Path $releaseRoot "release-$Version.json"
        if (Test-Path -LiteralPath $receiptPath) { throw 'This release already has a Production receipt.' }
    }
    $composeKeys = [regex]::Matches([IO.File]::ReadAllText($config.ComposeFile),'\$\{(\w+)\}') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    Write-Host "$Environment ($($config.ProjectName)): $previous -> $Version"
    Assert-FreeSpace
    Assert-ComposeTarget $previous
    Assert-ComposeTarget $Version
    $oldImages = Get-ImageIds $previous
    Assert-RunningRelease $previous $oldImages
    $existing = Get-ImageIds $Version
    if ($ProductionReceipt) {
        $pinned = Get-ProductionPlan $release $existing
    } elseif ($UseExistingImages) {
        foreach ($service in 'api','client') {
            if (!$existing[$service]) { throw "Missing local $service image for $Version." }
            if ($SimulateFailure -and $existing[$service] -eq $oldImages[$service]) {
                throw "Simulation requires a different $service image from the running release."
            }
            Write-Host "Prepared $service image: $($existing[$service])"
        }
    } elseif ($existing.api -or $existing.client) {
        throw 'Target image already exists. Choose a new release version.'
    }
    $baseline = Get-MigrationHistory
    if ($ManagerDigest) {
        $expectedHistory = $release.migrations -join "`n"
        $currentHistory = $baseline.Replace("`r","")
        if (!$expectedHistory.StartsWith($currentHistory + "`n",[StringComparison]::Ordinal) -and
            $currentHistory -cne $expectedHistory) { throw 'Unexpected Production migration history.' }
    }
    if ($ManualRollback) {
        Assert-RollbackEvidence $sourceReceipt $Version $oldImages $existing $baseline
        Write-Host "Back up $Environment, switch only API/client to $Version, verify and save version. No database migration or restore."
    } elseif ($SimulateFailure) {
        # This guards against checkout drift. It cannot prove a binary is compatible.
        $migrationPath = Join-Path $config.ProjectPath 'src\RestaurantManagementSystem.Infrastructure\Migrations'
        $expected = @(Get-ChildItem -LiteralPath $migrationPath -File |
            Where-Object { $_.Name -match '^\d{14}_[^.]+\.cs$' } |
            Select-Object -ExpandProperty BaseName)
        if (!$expected.Count -or (Compare-Object $expected ($baseline -split '\r?\n') -CaseSensitive)) {
            throw 'Staging migration IDs differ from this checkout. Simulation cancelled.'
        }
        Write-Host "Staging rollback test: back up, switch to $Version, verify, simulate failure, roll back to $previous."
        Write-Host 'No build, migration bundle or version file update. Expect a nonzero exit.'
    } else {
        $plan = if ($ProductionReceipt) { 'promote the selected Staging digests without rebuilding' }
                elseif ($PreviewRegistryImages) { 'use verified GHCR images' }
                elseif ($UseExistingImages) { 'reuse local API/client images' } else { 'build API/client' }
        Write-Host "Backup to $($config.BackupRoot), $plan, migrate, switch, verify, save version."
    }
    $operation = if ($ManualRollback) { "Roll back applications to $Version" } else { "Deploy $Version" }
    if (!$PSCmdlet.ShouldProcess($config.ProjectName, $operation)) { return }
    if ($ManualRollback -and !$ManagerRollbackFrom) {
        if (!$PSCmdlet.ShouldContinue("Back up and switch $Environment applications from $previous to $Version with the current database?", 'Manual rollback')) {
            throw 'Manual rollback cancelled.'
        }
    } elseif ($ManagerDigest -or $ManagerRollbackFrom) {
        Add-Type -AssemblyName PresentationFramework
        Write-Host 'RMS:approval'
        $question = "Update Production $previous to $Version at $($config.ProjectPath)?`n`nConfirm only after closing and stopping orders. The update backs up data, runs migrations and restarts applications. Database changes may require manual recovery."
        if ($ManagerRollbackFrom) {
            $question = "Roll back Production $previous to $Version at $($config.ProjectPath)?`n`nStop orders first. This creates a backup and switches the API and frontend. It keeps the current database and uploads."
        }
        $choice = [System.Windows.MessageBox]::Show($question,'Restaurant System Manager',
            [System.Windows.MessageBoxButton]::YesNo,[System.Windows.MessageBoxImage]::Warning,
            [System.Windows.MessageBoxResult]::No)
        if ($choice -ne 'Yes') {
            Write-Host 'RMS:cancelled'
            if ($ManagerRollbackFrom) { return 'Cancelled' }
            return
        }
        if ([IO.File]::ReadAllText($config.EnvFile) -cne $original) {
            throw 'Production configuration changed during approval.'
        }
    } elseif ($Environment -eq 'Production' -and
        !$PSCmdlet.ShouldContinue("Deploy Production $previous -> $Version including database migrations?", 'Production approval')) {
        throw 'Production deployment cancelled.'
    }

    if ($ProductionReceipt) {
        $existing = Prepare-ProductionImages $release $pinned
        $UseExistingImages = $true
        Assert-FreeSpace
        Assert-RunningRelease $previous $oldImages
        [void][IO.Directory]::CreateDirectory($releaseRoot)
        Assert-RmsDirectory $releaseRoot
    }
    Write-Host '[1/5] Creating mandatory backup'
    $backupArgs = @('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',$backupScript,'-Environment',$config.Name)
    $result = Invoke-DeployProcess 'Backup' $backupArgs $previous 900 'powershell.exe'
    if ($result -notmatch '(?m)^Location: ([^\r\n]+)') { throw 'Backup did not report a location.' }
    $folder = $Matches[1].Trim()
    if ([IO.Path]::GetDirectoryName($folder) -ne $config.BackupRoot -or
        [IO.Path]::GetFileName($folder) -notmatch '^\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}$') {
        throw 'Unexpected backup location.'
    }
    foreach ($file in 'database.dump','uploads.tar.gz','images.txt') {
        $item = Get-Item -LiteralPath (Join-Path $folder $file)
        if ($item.PSIsContainer -or !$item.Length) { throw "Invalid backup file: $file" }
    }
    if ($config.Name -eq 'Production') {
        New-RmsBackupReceipt -Root $config.BackupRoot -Folder $folder -Kind PreRelease
    }
    Write-Host "Validated backup: $folder"
    Assert-FreeSpace
    if ($UseExistingImages) {
        Write-Host '[2/5] Verifying prepared local images'
    } else {
        Write-Host '[2/5] Building candidate images'
        Invoke-DeployProcess 'Build' ($compose + @('build','api','client')) $Version 1800 | Out-Null
    }
    $candidate = Get-ImageIds $Version
    if (!$candidate.api -or !$candidate.client) { throw 'Candidate images missing.' }
    if ($UseExistingImages -and ($candidate.api -ne $existing.api -or $candidate.client -ne $existing.client)) {
        throw 'Prepared image tags changed during backup.'
    }
    if ([IO.File]::ReadAllText($config.EnvFile) -cne $original) { throw 'Environment file changed.' }
    Assert-RunningRelease $previous $oldImages
    Assert-ComposeTarget $Version
    if ((Get-MigrationHistory) -cne $baseline) { throw 'Schema history changed during preparation.' }

    if ($ManualRollback) {
        $receipt = [ordered]@{environment=$config.Name;from=$previous;to=$Version;rejectedCommit=$sourceReceipt.commit
            images=$candidate;previousImages=$oldImages;backup=$folder;migrations=$baseline}
        $receipt | ConvertTo-Json | Out-File -FilePath $pending -NoClobber -Encoding utf8
    } elseif ($ProductionReceipt) {
        $receipt = [ordered]@{environment='Production';version=$Version;previous=$previous;commit=$release.commit
            references=$pinned;images=$candidate;backup=$folder;previousImages=$oldImages;migrationsBefore=$baseline}
        $receipt | ConvertTo-Json | Out-File -FilePath $pending -NoClobber -Encoding utf8
    }
    if ($ManualRollback) {
        Write-Host '[3/5] Skipping migrations for manual application rollback'
        $after = $baseline
    } elseif ($SimulateFailure) {
        Write-Host '[3/5] Skipping migrations for the Staging rollback test'
        $after = $baseline
    } else {
        Write-Host '[3/5] Running EF migration bundle'
        try {
            $migration = @('run','--rm','--no-deps','-T','--pull','never','--entrypoint','/app/efbundle','api')
            Invoke-DeployProcess 'Migration' ($compose + $migration) $Version 900 | Out-Null
            $after = Get-MigrationHistory
            if ($ManagerDigest -and $after.Replace("`r","") -cne $expectedHistory) {
                throw 'Migration history differs from the signed release.'
            }
            if ($ProductionReceipt) {
                $receipt['migrationsAfter'] = $after
                $receipt | ConvertTo-Json | Set-Content -LiteralPath $pending -Encoding utf8
            }
        } catch {
            Write-Warning 'Migration state uncertain. Inspect the database before retrying. No database restore attempted.'
            throw
        }
    }
    try {
        Write-Host '[4/5] Switching and verifying application containers'
        Invoke-ApplicationSwitch $Version $candidate
        if ($ManualRollback -and (Get-MigrationHistory) -cne $baseline) { throw 'Schema changed during rollback.' }
        if ($SimulateFailure) {
            Write-Host "[5/5] Candidate $Version verified. Triggering Staging rollback."
            throw "Simulated Staging deployment failure after verification of $Version."
        }
        Write-Host '[5/5] Recording verified release'
        Save-ReleaseVersion
    } catch {
        $failure = $_
        try {
            if ($runState.Uncertain -or $after -cne $baseline -or
                [IO.File]::ReadAllText($config.EnvFile) -cne $original -or
                (Get-MigrationHistory) -cne $baseline) {
                throw 'Deployment state, migration history or configuration changed.'
            }
            Assert-ComposeTarget $previous
            $available = Get-ImageIds $previous
            if ($available.api -ne $oldImages.api -or $available.client -ne $oldImages.client) {
                throw 'Rollback images changed.'
            }
            Invoke-ApplicationSwitch $previous $oldImages
            if ($SimulateFailure -and ((Get-MigrationHistory) -cne $baseline -or
                [IO.File]::ReadAllText($config.EnvFile) -cne $original)) {
                throw 'Post-rollback migration history or configuration differs from baseline.'
            }
            Write-Warning "Application rolled back to $previous. Database left intact."
            if ($ManagerDigest) { Write-Host 'RMS:rolled-back' }
        } catch {
            Write-Warning "Automatic rollback blocked or failed: $_ Inspect containers and schema manually. Backup: $folder"
        }
        throw $failure
    }
    if ($ProductionReceipt -or $ManualRollback) { [IO.File]::Move($pending,$receiptPath) }
    Write-Host "$Environment deployment verified: $Version"
    if ($PassThru) {
        [pscustomobject]@{ Backup=$folder; Version=$Version; PreviousImages=$oldImages
            MigrationsBefore=$baseline; MigrationsAfter=$after }
    }
} finally {
    if ($locked) { $lock.ReleaseMutex() }
    $lock.Dispose()
}
if ($ProductionReceipt -and !$ManualRollback -and !$WhatIfPreference) {
    try {
        . "$PSScriptRoot\image-policy.ps1"
        Request-RmsRetention Production $config.ProjectPath
    } catch { Write-Warning 'Release verified. Could not request image retention. Check the scheduled task.' }
}
