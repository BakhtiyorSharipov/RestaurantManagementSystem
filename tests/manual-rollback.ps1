$ErrorActionPreference = 'Stop'
$scripts = Join-Path (Split-Path $PSScriptRoot -Parent) 'scripts'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('rms-test-' + [guid]::NewGuid().ToString('N'))
$root = Join-Path $temp 'Staging'
[void][IO.Directory]::CreateDirectory($root)
function Assert-Blocked([scriptblock]$Action,[string]$Expected) {
    try { & $Action } catch {
        if ($_.Exception.Message -notlike $Expected) { throw }
        return
    }
    throw "Missing guard $Expected"
}
try {
    $policy = [IO.File]::ReadAllText("$scripts\rollback-policy.ps1").Replace('D:\RMS-Logs',$temp)
    . ([scriptblock]::Create($policy))
    $path = "$root\release-1.0.2.json"
    $read = { Read-RollbackSource Staging '1.0.2' }
    Assert-Blocked $read 'No verified*'
    '{}' | Set-Content $path
    Assert-Blocked $read '*predates*'
    $now = @{api=('sha256:'+'a'*64);client=('sha256:'+'b'*64)}
    $old = @{api=('sha256:'+'c'*64);client=('sha256:'+'d'*64)}
    @{environment='Staging';version='1.0.2';previous='1.0.1';commit=('a'*40);images=$now
      previousImages=$old;migrationsBefore='m1';migrationsAfter='m1'} | ConvertTo-Json | Set-Content $path
    $record = & $read
    $check = { Assert-RollbackEvidence $record '1.0.1' $now $old 'm1' }
    & $check
    Assert-Blocked { Assert-RollbackEvidence $record '1.0.0' $now $old 'm1' } '*target differs*'
    Assert-Blocked { Assert-RollbackEvidence $record '1.0.1' $now $old 'm2' } '*migration history*'
    $record.migrationsBefore = 'm0'
    Assert-Blocked $check '*migration history*'
    $record = & $read
    $old.client = $now.client
    Assert-Blocked $check '*client image*'
    $now.api = $old.api
    Assert-Blocked $check '*api image*'
    '{}' | Set-Content "$root\pending.json"
    Assert-Blocked $read 'Pending*'
    Write-Host 'Manual rollback policy tests passed.'
} finally {
    foreach ($file in 'release-1.0.2.json','pending.json') { [IO.File]::Delete("$root\$file") }
    [IO.Directory]::Delete($root,$false)
    [IO.Directory]::Delete($temp,$false)
}
