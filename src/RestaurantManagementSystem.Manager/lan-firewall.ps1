# Embedded in the Manager. The caller supplies only fixed actions and canonical IPv4 data.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:PSModulePath = "$PSHOME\Modules"
$ruleName = 'RMS-Restaurant-LAN-8080'
$marker = 'Restaurant System Manager LAN v1'
function Get-RestaurantSubnet([string]$ip,[int]$bits) {
    $bytes = [Net.IPAddress]::Parse($ip).GetAddressBytes()
    if ($bytes.Length -ne 4 -or $bits -lt 8 -or $bits -gt 30) { return }
    if (!($bytes[0] -eq 10 -or
        ($bytes[0] -eq 172 -and $bytes[1] -ge 16 -and $bytes[1] -le 31 -and $bits -ge 12) -or
        ($bytes[0] -eq 192 -and $bytes[1] -eq 168 -and $bits -ge 16))) { return }
    for ($i=0; $i -lt 4; $i++) {
        $shift = [Math]::Max(0,[Math]::Min(8,8*($i+1)-$bits))
        $bytes[$i] = ($bytes[$i] -shr $shift) -shl $shift
    }
    return ($bytes -join '.') + "/$bits"
}
function Get-RestaurantLinks {
    foreach ($nic in Get-NetAdapter -Physical | Where-Object Status -eq 'Up') {
        $profile = @(Get-NetConnectionProfile -InterfaceIndex $nic.ifIndex -ErrorAction SilentlyContinue)
        $private = $profile.Count -eq 1 -and $profile[0].NetworkCategory -eq 'Private'
        foreach ($addr in Get-NetIPAddress -InterfaceIndex $nic.ifIndex -AddressFamily IPv4 -AddressState Preferred -ErrorAction SilentlyContinue) {
            $range = Get-RestaurantSubnet $addr.IPAddress $addr.PrefixLength
            if ($range -and !$addr.SkipAsSource) {
                [pscustomobject]@{ Ip=$addr.IPAddress; Subnet=$range; Adapter=$nic.Name; Private=$private; Index=[int]$nic.ifIndex }
            }
        }
    }
}
function Set-RestaurantAccess($mode,$link,$rule) {
    if ($rule -and ($rule.Description -cne $marker -or $rule.Name -cne $ruleName)) { throw 'Conflict' }
    if ($mode -ceq 'Remove') {
        if (!$rule) { throw 'Missing' }
        Remove-NetFirewallRule -InputObject $rule -Confirm:$false
        return
    }
    if ($mode -cne 'Allow' -or $rule -or !$link.Private -or !$link.Subnet -or
        [Management.Automation.WildcardPattern]::ContainsWildcardCharacters($link.Adapter)) { throw 'Unsafe scope' }
    New-NetFirewallRule -Name $ruleName -DisplayName 'Restaurant System Manager (LAN 8080)' -Description $marker -PolicyStore PersistentStore -Direction Inbound -Action Allow -Enabled True -Profile Private -Protocol TCP -LocalPort 8080 -InterfaceAlias $link.Adapter -LocalAddress $link.Ip -RemoteAddress $link.Subnet -EdgeTraversalPolicy Block | Out-Null
}
try {
    $links = @(Get-RestaurantLinks)
    if ($mode -ceq 'Read') {
        $status = 'Unknown'
        $bound = ''
        try {
            $owned = @(Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object Name -eq $ruleName)
            $status = if (!$owned.Count) { 'Absent' } elseif ($owned[0].Description -ceq $marker) { 'Present' } else { 'Conflict' }
            if ($status -eq 'Present') {
                $filter = $owned[0] | Get-NetFirewallAddressFilter
                $bound = [string]($filter.LocalAddress | Select-Object -First 1)
            }
        } catch {}
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        [Console]::WriteLine((@{Links=$links; Rule=$status; Bound=$bound} | ConvertTo-Json -Depth 4 -Compress))
        exit 0
    }
    $selected = @($links | Where-Object { $_.Ip -ceq $ip -and $_.Subnet -ceq $subnet -and $_.Index -eq $index })
    if ($mode -ceq 'Allow' -and $selected.Count -ne 1) { throw 'Network changed' }
    $existing = @(Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object Name -eq $ruleName)
    if ($existing.Count -gt 1) { throw 'Conflict' }
    Set-RestaurantAccess $mode $selected[0] $existing[0]
    exit 0
} catch { exit 1 }
