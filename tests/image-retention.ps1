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
$data = New-Inventory
$prod = New-TestRelease Production $data
$stage = New-TestRelease Staging $data
$status = @{}
$data.Tags.Remove('rms-api:1.0.9')
$plan = @(Get-RmsImagePlan @($prod,$stage) $data $status)
if ($status.Production -ne 'MissingPrevious' -or $status.Staging -ne 'Verified' -or
    $plan.Count -ne 4 -or ($plan.Reference -notmatch '-staging:')) { throw 'Missing predecessor affected another environment.' }
$data.Tags.Remove('rms-client:1.0.9')
if (@(Get-RmsImagePlan @($prod) $data).Count) { throw 'Lost rollback pair must preserve all.' }
$data.Tags.Remove('rms-client:1.0.10')
Assert-Blocked { Get-RmsImagePlan @($prod) $data } 'Missing or changed protected*'
$stage.Records['1.0.10'].previousImages = @{api=('sha256:' + '0'*64)}
Assert-Blocked { Get-RmsImagePlan @($stage) $data } 'Missing or changed protected*'
$stage.Records['1.0.10'].previous = $null
if (@(Get-RmsImagePlan @($stage) $data $status).Count -or $status.Staging -ne 'NoPrevious') { throw 'First release' }

$fixture = @{runs=0;waits=@();starts=0}
function Start-Sleep { param($Seconds) $fixture.waits += $Seconds }
Invoke-RetentionAttempts -Scheduled -Run {
    $fixture.runs++
    if ($fixture.runs -eq 1) { throw 'Production maintenance active. Retry later.' }
    if ($fixture.runs -eq 2) { throw 'Docker image failed. Retention stopped.' }
}
if ($fixture.runs -ne 3 -or ($fixture.waits -join ',') -ne '30,90') { throw 'Retry sequence' }
Assert-Blocked { Invoke-RetentionAttempts -Scheduled -Run { throw 'Retagged image' } } 'Retagged*'
Assert-Blocked { Invoke-RetentionAttempts -Run { throw 'Docker image failed.' } } 'Docker*'
if ($fixture.waits.Count -ne 2) { throw 'Retried unsafe state or preview' }
Assert-Blocked { Invoke-RetentionAttempts -Scheduled -Run { throw 'Staging maintenance active' } } 'Staging*'
if ($fixture.waits.Count -ne 5) { throw 'Unbounded retries' }

function Get-ScheduledTask { $fixture.task }
function Start-ScheduledTask { $fixture.starts++ }
$action = @{WorkingDirectory='D:\RMS';Execute="$PSHOME\powershell.exe"}
$fixture.task = @{State='Ready';Actions=@($action)}
foreach ($scope in 'Legacy','Staging','Production','Both') {
    $code = "# RMS-Retention-v2 $scope"
    $action.Arguments = '-EncodedCommand ' + [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))
    Request-RmsRetention Production 'D:\RMS'
}
Request-RmsRetention Staging 'C:\RMS'
$fixture.task.State='Disabled'
Request-RmsRetention Staging 'D:\RMS'
if ($fixture.starts -ne 2) { throw 'Wrong scope, launcher, folder or disabled task triggered' }
function Test-ImagePass {
    [CmdletBinding(SupportsShouldProcess)]
    param([switch]$Apply)
    $Environment = 'Both'
    $stats = @{Removed=0}
    $outcomes = @{}
    $errors = $null
    $file = Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\image-retention.ps1'
    $ast = [Management.Automation.Language.Parser]::ParseFile($file,[ref]$null,[ref]$errors)
    if ($errors) { throw "$errors" }
    $pass = $ast.EndBlock.Statements | Where-Object Name -eq 'Invoke-RetentionPass'
    . ([scriptblock]::Create($pass.Extent.Text))
    $data = New-Inventory
    $pair = @{Production=New-TestRelease Production $data;Staging=New-TestRelease Staging $data}
    $data.Tags.Remove('rms-api:1.0.9')
    $unique = [guid]::NewGuid().ToString('N')
    function Get-RmsEnvironment($name) { @{Name=$name;ProjectName=$unique+$name} }
    function Get-RmsRetentionState($config,$inventory) { $pair[$config.Name] }
    function Get-RmsImageInventory { $data }
    function Test-Path { $false }
    function docker.exe {
        if ($args[0] -ne 'context') { throw 'Unexpected docker operation' }
        $global:LASTEXITCODE=0
        'npipe:////./pipe/docker_engine'
    }
    function Invoke-RetentionDocker {
        if (($args -join ' ') -notmatch '^image rm --no-prune rms-(api|client)-staging:1\.0\.[12]$') { throw 'Bad target' }
        $fixture.removals++
    }
    $fixture.removals=0
    Invoke-RetentionPass
    $expected = if ($Apply -and !$WhatIfPreference) { 4 } else { 0 }
    if ($stats.Removed -ne $expected -or $fixture.removals -ne $expected) { throw 'Removal boundary failed' }
}
Test-ImagePass
Test-ImagePass -Apply -WhatIf
Test-ImagePass -Apply
Write-Host 'Image retention tests passed.'
