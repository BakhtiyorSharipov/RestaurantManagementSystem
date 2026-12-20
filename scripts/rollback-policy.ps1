function Read-RollbackSource {
    param([ValidateSet('Production','Staging')][string]$Name,
          [ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$Current)
    $root = "D:\RMS-Logs\$Name"
    $marker = if ($Name -eq 'Production') { 'pending-release.json' } else { 'pending.json' }
    if (Test-Path -LiteralPath "$root\$marker") { throw "Pending $Name operation. Reconcile it before rollback." }
    $path = "$root\release-$Current.json"
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "No verified $Name receipt for $Current. Do not guess a previous version from Docker tags."
    }
    foreach ($item in 'D:\RMS-Logs',$root,$path) {
        if ((Get-Item -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Redirected receipt path.'
        }
    }
    if (Test-Path -LiteralPath "$root\rollback-$Current.json") { throw 'This release was already rolled back.' }
    $record = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json -ErrorAction Stop
    if (!$record.previousImages -or !$record.migrationsBefore -or !$record.migrationsAfter) {
        throw "$Name $Current predates rollback evidence. A new verified deployment must record the previous images and migrations first."
    }
    if ($record -is [array] -or $record.environment -cne $Name -or $record.version -cne $Current -or
        $record.commit -isnot [string] -or $record.commit -cnotmatch '\A[a-f0-9]{40}\z' -or
        $record.previous -isnot [string] -or $record.previous -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+\z' -or
        [version]$record.previous -ge [version]$Current) { throw 'Invalid rollback receipt.' }
    return $record
}

function Assert-RollbackEvidence($Record, [string]$TargetVersion, [hashtable]$Running,
                                 [hashtable]$TargetImages, [string]$History) {
    if ($TargetVersion -cne $Record.previous) { throw 'Rollback target differs from the previous release.' }
    foreach ($key in 'migrationsBefore','migrationsAfter') {
        if ($Record.$key -isnot [string] -or !$History -or $Record.$key -cne $History) {
            throw 'Rollback blocked: migration history changed or is unknown. Review schema compatibility manually.'
        }
    }
    foreach ($service in 'api','client') {
        if ($Record.images.$service -isnot [string] -or $Record.previousImages.$service -isnot [string] -or
            $Running[$service] -cnotmatch '\Asha256:[a-f0-9]{64}\z' -or
            $TargetImages[$service] -cnotmatch '\Asha256:[a-f0-9]{64}\z' -or
            $Record.images.$service -cne $Running[$service] -or
            $Record.previousImages.$service -cne $TargetImages[$service]) {
            throw "Rollback blocked: unexpected $service image identity."
        }
    }
}
