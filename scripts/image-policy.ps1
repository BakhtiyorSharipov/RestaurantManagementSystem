# Pure selection logic. All removal targets are reconstructed from the fixed
# repository names and inventory, never taken verbatim from a receipt.
function Get-RmsImagePlan {
    param([object[]]$Releases, [hashtable]$Inventory, [hashtable]$Outcomes=@{})
    $tags = @{}
    $digests = @{}
    $protected = @{}
    $versionPattern = '(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)'
    foreach ($state in $Releases) {
        $name = $state.Environment
        if ($name -cnotin 'Production','Staging') { throw 'Unknown environment.' }
        $suffix = if ($name -eq 'Staging') { '-staging' } else { '' }
        $current = $state.Current
        $records = $state.Records
        $versions = @{}
        foreach ($ref in $Inventory.Tags.Keys) {
            if ($ref -cmatch "\Arms-(api|client)$($suffix):($versionPattern)\z") {
                $versions[$Matches[2]] = $true
            }
        }
        if ($current -cnotmatch "\A$versionPattern\z") { throw "Invalid $name version." }
        if (!$records.ContainsKey($current)) {
            $Outcomes[$name] = 'NoReceipt'
            # Older installations predate receipts. Report the likely rollback
            # pair but never delete without a verified current -> previous link.
            $older = @($versions.Keys | Where-Object { [version]$_ -lt [version]$current } |
                Sort-Object { [version]$_ } -Descending)
            Write-Host "$name $current has no current receipt. Preserving all images (older: $($older -join ', '))."
            continue
        }
        $previous = $records[$current].previous
        if ($null -eq $previous -or $previous -ceq '') {
            $Outcomes[$name] = 'NoPrevious'
            Write-Host "$name has no recorded predecessor. Preserving all images."
            continue
        }
        if ($previous -isnot [string] -or $previous -cnotmatch "\A$versionPattern\z" -or
            [version]$previous -ge [version]$current) { throw "Invalid $name rollback version." }
        $missing = @()
        foreach ($keep in $current,$previous) {
            foreach ($svc in 'api','client') {
                $key = "rms-$svc$($suffix):$keep"
                $id = $Inventory.Tags[$key]
                if ($keep -eq $previous) {
                    $expected = $records[$current].previousImages.$svc
                    if ($expected) {
                        if ($expected -cnotmatch '\Asha256:[a-f0-9]{64}\z' -or ($id -and $id -cne $expected)) {
                            throw "Missing or changed protected image: $key"
                        }
                        $protected[$expected] = $true
                    }
                    if ($records.ContainsKey($keep)) { $protected[$records[$keep].images.$svc] = $true }
                    if (!$id) { $missing += $key; continue }
                }
                if (!$id -or ($records.ContainsKey($keep) -and $records[$keep].images.$svc -cne $id)) {
                    throw "Missing or changed protected image: $key"
                }
            }
        }
        if ($missing.Count) {
            $Outcomes[$name] = 'MissingPrevious'
            Write-Warning "$name cleanup skipped. Rollback images missing: $($missing -join ', '). Preserve all until the next verified release."
            continue
        }
        $Outcomes[$name] = 'Verified'
        Write-Host "$name keep $current and $previous."
        $first = $records.Keys | Sort-Object { [version]$_ } | Select-Object -First 1
        foreach ($version in $versions.Keys) {
            if ([version]$version -ge [version]$previous) { continue }
            $record = $records[$version]
            # Only complete older pairs qualify before release tracking began.
            # A gap in the tracked history could be a failed deployment.
            if (!$record -and ([version]$version -ge [version]$first -or
                !$Inventory.Tags["rms-api$($suffix):$version"] -or
                !$Inventory.Tags["rms-client$($suffix):$version"])) { continue }
            foreach ($svc in 'api','client') {
                $tag = "rms-$svc$($suffix):$version"
                $id = $Inventory.Tags[$tag]
                if (!$id) { continue }
                if ($record -and $record.images.$svc -cne $id) { throw "Retagged image: $tag" }
                if ($Inventory.Used.ContainsKey($id)) { continue }
                $tags[$tag] = $id
            }
        }
        # Also support a retry after the version tag was removed but its
        # separate local GHCR digest reference was left behind.
        foreach ($version in $records.Keys) {
            if ([version]$version -ge [version]$previous) { continue }
            foreach ($svc in 'api','client') {
                $id = $records[$version].images.$svc
                $ref = $records[$version].references.$svc
                if ($ref -isnot [string] -or $ref -cnotmatch "\Aghcr\.io/bakhtiyorsharipov/rms-$svc@sha256:[a-f0-9]{64}\z") {
                    throw "Invalid $name registry receipt for $version."
                }
                if ($Inventory.Digests[$ref] -ceq $id -and $id -and !$Inventory.Used.ContainsKey($id)) {
                    $digests[$ref] = $id
                }
            }
        }
    }
    foreach ($tag in $tags.Keys | Sort-Object) {
        [pscustomobject]@{Reference=$tag; Id=$tags[$tag]; Digest=$false}
    }
    foreach ($ref in $digests.Keys | Sort-Object) {
        $id = $digests[$ref]
        $other = @($Inventory.Tags.Keys | Where-Object {
            $Inventory.Tags[$_] -ceq $id -and !$tags.ContainsKey($_)
        })
        if (!$other.Count -and !$protected.ContainsKey($id)) { [pscustomobject]@{Reference=$ref; Id=$id; Digest=$true} }
    }
}

# Start only an opted-in, pinned v2 launcher. Deployment never runs removal inline.
function Request-RmsRetention([string]$Name,[string]$Root) {
    $task = Get-ScheduledTask -TaskPath '\' -TaskName 'RMS-Image-Retention' -ErrorAction SilentlyContinue
    if (!$task -or $task.State -ne 'Ready' -or @($task.Actions).Count -ne 1) { return }
    $action = $task.Actions[0]
    if ($action.WorkingDirectory -ine $Root -or $action.Execute -ine "$PSHOME\powershell.exe" -or
        $action.Arguments -cnotmatch '-EncodedCommand ([a-zA-Z0-9+/=]+)$') { return }
    $code = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($Matches[1]))
    if ($code -cnotmatch '(?m)^# RMS-Retention-v2 (Production|Staging|Both)\r?$') { return }
    if ($Matches[1] -notin 'Both',$Name) { return }
    Start-ScheduledTask -InputObject $task -ErrorAction Stop
    Write-Host 'Requested scheduled image retention.'
}

function Invoke-RetentionAttempts([scriptblock]$Run,[switch]$Scheduled) {
    $delays = @(30,90,180)
    for ($i=0; ; $i++) {
        try { & $Run; return }
        catch {
            $reason = $_.Exception.Message
            if (!$Scheduled -or $i -ge $delays.Count -or
                $reason -notmatch 'maintenance active|^Docker .* failed|^Unexpected or unhealthy|^Docker engine unavailable') { throw }
            Write-Warning "$reason Retrying in $($delays[$i]) seconds."
            Start-Sleep -Seconds $delays[$i]
        }
    }
}

function Test-RmsImageCandidate($Item, [hashtable]$Inventory) {
    $ref = $Item.Reference
    if ($Item.Digest) {
        if ($ref -cnotmatch '\Aghcr\.io/bakhtiyorsharipov/rms-(api|client)@sha256:[a-f0-9]{64}\z') {
            throw 'Unexpected digest reference.'
        }
        $index = $Inventory.Digests
    } else {
        if ($ref -cnotmatch '\Arms-(api|client)(-staging)?:[0-9]+\.[0-9]+\.[0-9]+\z') {
            throw 'Unexpected tag reference.'
        }
        $index = $Inventory.Tags
    }
    if (!$index.ContainsKey($ref)) { return $false }
    if ($index[$ref] -cne $Item.Id -or $Inventory.Used.ContainsKey($Item.Id)) {
        throw "Image changed or in use: $ref"
    }
    if ($Item.Digest -and $Inventory.Tags.ContainsValue($Item.Id)) { return $false }
    return $true
}
