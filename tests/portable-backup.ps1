# Windows PowerShell 5.1. No real volumes, scheduled tasks or Docker calls.
$ErrorActionPreference = 'Stop'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('rms-portable-' + [guid]::NewGuid().ToString('N'))
$repo = Split-Path $PSScriptRoot
$homePath = "$temp\RMS"
$root = "$homePath-Backups\Production"
$logs = "$homePath-Logs\Production"
function Assert-Rejected([scriptblock]$Action) {
    try { & $Action } catch { return }
    throw 'Expected refusal.'
}
try {
    [void][IO.Directory]::CreateDirectory($root)
    [void][IO.Directory]::CreateDirectory($logs)
    $policy = [IO.File]::ReadAllText("$repo\scripts\backup-policy.ps1").Replace('D:\RMS',$homePath.Replace("'","''"))
    if (!$policy.Contains($homePath.Replace("'","''"))) { throw 'Expected fixture isolation.' }
    . ([scriptblock]::Create($policy))
    $device = 'test-drive'
    function Get-ExternalDisk($Letter) { "$device-$Letter" }
    function Get-UsbFolder($State) { "$temp\USB-$($State.site)" }
    $ast = [Management.Automation.Language.Parser]::ParseFile("$repo\scripts\install-restaurant.ps1",[ref]$null,[ref]$null)
    foreach ($node in $ast.EndBlock.Statements) {
        if ($node -is [Management.Automation.Language.FunctionDefinitionAst]) {
            . ([scriptblock]::Create($node.Extent.Text))
        }
    }
    if (Invoke-ExternalBackup Nightly) { throw 'USB must be opt-in.' }
    Invoke-ExternalBackup Configure E
    Assert-Rejected { Invoke-ExternalBackup Configure E -Offline }
    Invoke-ExternalBackup Configure F -Offline
    foreach ($day in 1..15) {
        $folder = Join-Path $root ('2025-01-{0:00}_02-00-00-123' -f $day)
        [void][IO.Directory]::CreateDirectory($folder)
        Set-Content "$folder\images.txt" "rms-api`nrms-client`nrms-db"
        Set-Content "$folder\database.dump" "db $day"
        Set-Content "$folder\uploads.tar.gz" "files $day"
        New-RmsBackupReceipt $root $folder Nightly
        $null = Invoke-ExternalBackup Nightly -Source $folder
        if ($day -ge 11) { $null = Invoke-ExternalBackup Copy -Offline }
    }
    Invoke-ExternalBackup Copy
    foreach ($slot in 'nightly','offline') {
        $state = Get-Content -Raw "$logs\usb-$slot.json" | ConvertFrom-Json
        $dest = Get-UsbFolder $state
        $expectedCount = if ($slot -eq 'nightly') { 14 } else { 4 }
        if (@(Get-ChildItem $dest -Directory).Count -ne $expectedCount -or
            $state.copies.Count -ne $expectedCount -or $state.copies[0].id -ne (Split-Path $folder -Leaf)) { throw 'Rotation failed.' }
    }
    Invoke-ExternalBackup Verify
    Invoke-ExternalBackup Verify -Offline
    $device = 'wrong-drive'
    Assert-Rejected { Invoke-ExternalBackup Copy }
    if ((Invoke-ExternalBackup Status) -notlike 'Unavailable*') { throw 'Missing warning.' }
    $device = 'test-drive'
    $RestoreFolder = "$dest\$($state.copies[0].id)"
    $ReceiptHash = Read-PortableBackup $RestoreFolder
    Test-PortableSource $RestoreFolder $ReceiptHash
    Assert-Rejected { Test-PortableSource $RestoreFolder ('F'*64) }
    $calls = [Collections.Generic.List[string]]::new()
    function docker.exe { $global:LASTEXITCODE = 0; $migration }
    function Invoke-SetupDocker {
        $cmd = $args -join ' '
        $calls.Add($cmd)
        switch -Wildcard ($cmd) {
            'volume ls *' { 'restaurantmanagementsystem_restaurant_uploads' }
            'create *' { 'a'*64 }
            'compose ps *' { 'b'*64 }
            '*sha256sum /tmp/files.tgz' { (Get-FileHash "$RestoreFolder\uploads.tar.gz").Hash }
            '*sha256sum /tmp/*.dump' { (Get-FileHash "$RestoreFolder\database.dump").Hash }
            '*tar -tvzf*' { $listing }
            '*tar -tzf*' { './' }
            '*SELECT tablename*' { 'categories','employees','expense_categories','expenses','order_items','order_item_options',
                'order_number_counters','orders','payments','product_options','products','restaurant_settings' }
        }
    }
    $release = @{migrations=@('first','second')}
    $migration = 'first'
    $listing = 'drwx------'
    Start-RestaurantServices @('compose')
    if ($calls -match 'seed-owner' -or !($calls -match 'pg_restore') -or !($calls -match 'efbundle') -or
        !($calls -match 'up .*180')) { throw 'Restore must import before serving without creating an owner.' }
    $calls.Clear()
    $migration = 'unknown'
    Assert-Rejected { Start-RestaurantServices @('compose') }
    if ($calls -match 'efbundle|up .*180') { throw 'Incompatible schema reached startup.' }
    $calls.Clear()
    $listing = 'lrwx------'
    Assert-Rejected { Start-RestaurantServices @('compose') }
    if ($calls -match 'pg_restore|tar -xzf') { throw 'Unsafe archive extracted.' }
    Add-Content "$RestoreFolder\database.dump" 'corrupt'
    Assert-Rejected { Invoke-ExternalBackup Verify -Offline }
    Assert-Rejected { Test-PortableSource $RestoreFolder $ReceiptHash }
    Invoke-ExternalBackup Disable
    if (Invoke-ExternalBackup Nightly -Source $folder) { throw 'Disabled USB copy ran.' }
    'Portable backup and recovery tests passed.'
} finally {
    if ([IO.Directory]::Exists($temp) -and (Split-Path $temp -Leaf) -cmatch '^rms-portable-[0-9a-f]{32}$' -and
        [IO.Path]::GetFullPath($temp).StartsWith([IO.Path]::GetTempPath())) {
        [IO.Directory]::Delete($temp,$true)
    }
}