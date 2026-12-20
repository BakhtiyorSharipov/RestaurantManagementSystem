# In-memory only. No Docker engine, registry, tasks or filesystem fixtures.
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\image-policy.ps1')
function New-Inventory { return @{Tags=@{};Digests=@{};Used=@{}} }
function New-TestRelease([string]$Name,[hashtable]$Data) {
    $suffix = if ($Name -eq 'Staging') { '-staging' } else { '' }
    $records = @{}
    foreach ($v in '1.0.1','1.0.2','1.0.9','1.0.10') {
        $record = @{images=@{};references=@{}}
        foreach ($service in 'api','client') {
            $char = if ($service -eq 'api') { 'a' } else { 'c' }
            $id = 'sha256:' + ($char * 62) + ([version]$v).Build.ToString('00')
            $ref = "ghcr.io/bakhtiyorsharipov/rms-$service@$id"
            $Data.Tags["rms-$service$($suffix):$v"] = $id
            if ($v -ne '1.0.1') {
                $record.images[$service] = $id
                $record.references[$service] = $ref
                $Data.Digests[$ref] = $id
            }
        }
        if ($v -ne '1.0.1') { $records[$v] = $record }
    }
    $records['1.0.10'].previous = '1.0.9'
    return @{Environment=$Name;Current='1.0.10';Records=$records}
}
function Assert-Blocked([scriptblock]$Action,[string]$Reason) {
    try { & $Action | Out-Null }
    catch { if ($_.Exception.Message -like $Reason) { return }; throw }
    throw "Expected retention block: $Reason"
}
$data = New-Inventory
$stage = New-TestRelease Staging $data
$prod = New-TestRelease Production $data
$data.Tags['rms-api:latest'] = 'manual'
$data.Tags['rms-client:1.0.0-backup'] = 'backup'
$data.Tags['rms-client:1.0.0-rollback'] = 'rollback'
$data.Tags['unrelated:1.0.1'] = 'unrelated'
$data.Tags['rms-api-staging:1.0.11'] = 'future'
$data.Tags['rms-api-staging:1.0.6'] = 'unknown'
$data.Tags['rms-client-staging:1.0.6'] = 'unknown2'
$both = @($stage,$prod)
$plan = @(Get-RmsImagePlan $both $data)
$local = @($plan | Where-Object { !$_.Digest })
if ($plan.Count -ne 10 -or $local.Count -ne 8 -or
    ($local.Reference -notmatch '^rms-(api|client)(-staging)?:1\.0\.[12]$')) {
    throw 'Expected only expired legacy pairs, recorded pairs and two shared local digest references.'
}
$candidate = $local[0]
if (!(Test-RmsImageCandidate $candidate $data)) { throw 'Unexpected recheck failure.' }
$data.Tags[$candidate.Reference] = 'changed'
Assert-Blocked { Test-RmsImageCandidate $candidate $data } 'Image changed or in use*'
$data.Tags[$candidate.Reference] = $candidate.Id
$digest = $plan | Where-Object Digest | Select-Object -First 1
if (Test-RmsImageCandidate $digest $data) { throw 'Digest still has tags.' }
$isolated = New-Inventory
$isolated.Digests[$digest.Reference] = $digest.Id
if (!(Test-RmsImageCandidate $digest $isolated)) { throw 'Expected isolated digest.' }
$isolated.Used[$digest.Id] = $true
Assert-Blocked { Test-RmsImageCandidate $digest $isolated } 'Image changed or in use*'
Assert-Blocked { Test-RmsImageCandidate @{Reference='rms-api:latest'} $data } 'Unexpected tag*'
$single = @(Get-RmsImagePlan @($stage) $data)
if ($single.Count -ne 4 -or ($single.Reference -notmatch '-staging:')) { throw 'Cross-environment selection.' }
$data.Used[$data.Tags['rms-api:1.0.2']] = $true
$usedPlan = @(Get-RmsImagePlan $both $data)
if ($usedPlan.Count -ne 7 -or ($usedPlan | Where-Object { $data.Used.ContainsKey($_.Id) })) {
    throw 'Selected a container image.'
}
$data.Tags['rms-client:manual'] = $data.Tags['rms-client:1.0.2']
if (@(Get-RmsImagePlan $both $data | Where-Object Digest).Count) { throw 'Shared registry digest selected.' }
$prod.Records = @{}
if (@(Get-RmsImagePlan @($prod) $data).Count) { throw 'Unverified current release selected.' }
$data.Tags['rms-client-staging:1.0.2'] = 'retagged'
Assert-Blocked { Get-RmsImagePlan @($stage) $data } 'Retagged image*'
$data.Tags['rms-api-staging:1.0.9'] = 'changed'
Assert-Blocked { Get-RmsImagePlan @($stage) $data } 'Missing or changed protected*'
$stage.Records['1.0.10'].previous = '1.0.11'
Assert-Blocked { Get-RmsImagePlan @($stage) $data } 'Invalid Staging rollback*'
Write-Host 'Image retention tests passed.'
