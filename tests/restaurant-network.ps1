# Exercise only the embedded functions with local fixtures. Never load Windows networking modules.
$ErrorActionPreference='Stop'
$path = Join-Path (Split-Path $PSScriptRoot) 'src\RestaurantManagementSystem.Manager\lan-firewall.ps1'
$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$null,[ref]$errors)
if ($errors) { throw "$errors" }
foreach ($node in $ast.EndBlock.Statements) {
    if ($node -is [Management.Automation.Language.FunctionDefinitionAst]) {
        . ([scriptblock]::Create($node.Extent.Text))
    }
}
$ruleName='RMS-Restaurant-LAN-8080'
$marker='Restaurant System Manager LAN v1'
$fixture=@{Count=0;Profile='Private'}
function Get-NetAdapter([switch]$Physical) {
    if (!$Physical) { throw 'Physical adapters required' }
    @{Status='Up';Name='Ethernet';ifIndex=4}
}
function Get-NetConnectionProfile { @{NetworkCategory=$fixture.Profile} }
function Get-NetIPAddress {
    @{IPAddress='192.168.9.41';PrefixLength=24}
    @{IPAddress='169.254.3.1';PrefixLength=16}
}
function New-NetFirewallRule {
    $fixture.Count++
    $fixture.Args=$args -join ' '
}
function Remove-NetFirewallRule { $fixture.Count++ }
function Reject([scriptblock]$operation) {
    try { & $operation } catch { return }
    throw 'Unsafe change accepted'
}
if ((Get-RestaurantSubnet '172.17.31.50' 20) -ne '172.17.16.0/20' -or
    (Get-RestaurantSubnet '10.1.2.3' 8) -ne '10.0.0.0/8' -or
    (Get-RestaurantSubnet '192.168.4.11' 15) -or
    (Get-RestaurantSubnet '172.32.1.1' 24) -or (Get-RestaurantSubnet '127.0.0.1' 24) -or
    (Get-RestaurantSubnet '8.8.8.8' 24) -or (Get-RestaurantSubnet '10.0.0.1' 31)) { throw 'Subnet calculation' }
$links=@(Get-RestaurantLinks)
if ($links.Count -ne 1 -or $links[0].Subnet -ne '192.168.9.0/24') { throw 'Adapter filter' }
$link=$links[0]
$fixture.Profile='Public'
Reject { Set-RestaurantAccess Allow (Get-RestaurantLinks) $null }
Reject { Set-RestaurantAccess Remove $null @{Name=$ruleName;Description='Foreign'} }
Reject { Set-RestaurantAccess Allow $link @{Name=$ruleName;Description=$marker} }
Reject { Set-RestaurantAccess Remove $null $null }
if ($fixture.Count) { throw 'Unexpected mutation' }
Set-RestaurantAccess Allow $link $null
foreach ($part in 'Profile Private','Protocol TCP','LocalPort 8080','Direction Inbound','Action Allow',
    'RemoteAddress 192.168.9.0/24','LocalAddress 192.168.9.41','InterfaceAlias Ethernet','EdgeTraversalPolicy Block') {
    if (!$fixture.Args.Contains($part)) { throw "Missing $part" }
}
Set-RestaurantAccess Remove $null @{Name=$ruleName;Description=$marker}
if ($fixture.Count -ne 2) { throw 'Expected scoped allow and removal' }
Write-Host 'LAN and firewall fixtures passed.'
