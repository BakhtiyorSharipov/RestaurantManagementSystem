# Pure selection logic. All removal targets are reconstructed from the fixed
# repository names and inventory, never taken verbatim from a receipt.
function Get-RmsImagePlan {
    param([object[]]$Releases, [hashtable]$Inventory)
    $tags = @{}
    $digests = @{}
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
            # Older installations predate receipts. Report the likely rollback
            # pair but never delete without a verified current -> previous link.
            $older = @($versions.Keys | Where-Object { [version]$_ -lt [version]$current } |
                Sort-Object { [version]$_ } -Descending)
            Write-Host "$name $current has no current receipt. Preserving all images (older: $($older -join ', '))."
            continue
        }
        $previous = $records[$current].previous
        if ($previous -isnot [string] -or $previous -cnotmatch "\A$versionPattern\z" -or
            [version]$previous -ge [version]$current) { throw "Invalid $name rollback version." }
        foreach ($keep in $current,$previous) {
            foreach ($svc in 'api','client') {
                $key = "rms-$svc$($suffix):$keep"
                $id = $Inventory.Tags[$key]
                if (!$id -or ($records.ContainsKey($keep) -and $records[$keep].images.$svc -cne $id)) {
                    throw "Missing or changed protected image: $key"
                }
            }
        }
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
        if (!$other.Count) { [pscustomobject]@{Reference=$ref; Id=$id; Digest=$true} }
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
