# Helpers used within deploy.ps1's existing Production mutex and approval gate.
function Read-ProductionReceipt([string]$Path, [string]$TargetVersion, [string]$CurrentVersion) {
    if ([version]$TargetVersion -le [version]$CurrentVersion) { throw 'Production requires a newer version.' }
    $file = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    if ($file.PSProvider.Name -ne 'FileSystem' -or $file.PSIsContainer -or $file.Length -gt 32768 -or
        ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Expected a regular release receipt.' }
    $record = Get-Content -Raw -LiteralPath $file.FullName | ConvertFrom-Json -ErrorAction Stop
    if ($record -is [array] -or $record.version -isnot [string] -or $record.version -cne $TargetVersion -or
        $record.commit -isnot [string] -or $record.commit -cnotmatch '\A[a-f0-9]{40}\z') {
        throw 'Invalid release version or commit.'
    }
    foreach ($service in 'api','client') {
        $ref = $record.references.$service
        if ($ref -isnot [string] -or $ref -cnotmatch "\Aghcr\.io/bakhtiyorsharipov/rms-$service@sha256:[a-f0-9]{64}\z") {
            throw "Invalid $service registry reference."
        }
    }
    return $record
}

function Assert-ReleaseMetadata($Metadata,[string]$Service,[string]$Commit) {
    $labels = $Metadata.config.Labels
    if (!$Metadata -or $Metadata -is [array] -or $Metadata.os -cne 'linux' -or $Metadata.architecture -cne 'amd64' -or
        $labels.'org.opencontainers.image.source' -cne 'https://github.com/BakhtiyorSharipov/RestaurantManagementSystem' -or
        $labels.'org.opencontainers.image.revision' -cne $Commit) {
        throw "Unexpected $Service platform, source or commit."
    }
}

function Get-ProductionPlan($Record, [hashtable]$Existing) {
    $plan = @{}
    Write-Host "Selected Staging release $($Record.version), commit $($Record.commit)"
    foreach ($service in 'api','client') {
        $ref = $Record.references.$service
        $tag = "rms-$service`:$($Record.version)"
        $raw = Invoke-DeployProcess "Inspect published $service" @(
            'buildx','imagetools','inspect',$ref,'--format','{{json .Image}}'
        ) $Record.version 90
        $remote = $raw | ConvertFrom-Json
        if ($remote.'linux/amd64') { $remote = $remote.'linux/amd64' }
        Assert-ReleaseMetadata $remote $service $Record.commit
        if ($Existing[$service]) {
            $local = (Invoke-DeployProcess "Inspect $tag" @('image','inspect',$tag) $Record.version | ConvertFrom-Json)[0]
            if ($local.RepoDigests -cnotcontains $ref -or $local.Id -cne $Existing[$service]) {
                throw "Refusing to overwrite $tag."
            }
        }
        Write-Host "$ref -> $tag"
        $plan[$service] = $ref
    }
    return $plan
}

function Prepare-ProductionImages($Record, [hashtable]$Plan) {
    $ids = @{}
    foreach ($service in 'api','client') {
        $ref = $Plan[$service]
        Write-Host "Pulling verified $service digest (cached layers are reused)..."
        Invoke-DeployProcess "Pull $service" @('pull','--platform','linux/amd64',$ref) $Record.version 1800 -ProgressUpdates | Out-Null
        $local = (Invoke-DeployProcess "Inspect pulled $service" @('image','inspect',$ref) $Record.version | ConvertFrom-Json)[0]
        Assert-ReleaseMetadata $local $service $Record.commit
        if ($local.Id -cnotmatch '\Asha256:[a-f0-9]{64}\z' -or $local.RepoDigests -cnotcontains $ref) {
            throw "Local $service digest differs from the release."
        }
        $ids[$service] = $local.Id
    }
    $current = Get-ImageIds $Record.version
    foreach ($service in 'api','client') {
        if ($current[$service] -and $current[$service] -cne $ids[$service]) { throw "Conflicting $service tag." }
    }
    foreach ($service in 'api','client') {
        if (!$current[$service]) {
            $tag = "rms-$service`:$($Record.version)"
            Invoke-DeployProcess "Tag $service" @('tag',$Plan[$service],$tag) $Record.version | Out-Null
        }
    }
    $tagged = Get-ImageIds $Record.version
    if ($tagged.api -cne $ids.api -or $tagged.client -cne $ids.client) { throw 'Prepared release tags changed.' }
    return $ids
}
