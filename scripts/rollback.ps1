<#
.SYNOPSIS
Preview a rollback to the previous verified local API and frontend.
Use -Apply during a maintenance window. No migration or database restore.
.EXAMPLE
.\scripts\rollback.ps1 -Environment Production
.EXAMPLE
.\scripts\rollback.ps1 -Environment Staging -Apply
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][ValidateSet('Staging','Production')][string]$Environment,
    [ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$Version,
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\environment.ps1"
. "$PSScriptRoot\rollback-policy.ps1"
$target = Get-RmsEnvironment $Environment
$lines = @(Get-Content -LiteralPath $target.EnvFile | Where-Object { $_ -match '^RMS_VERSION=' })
if ($lines.Count -ne 1 -or $lines[0] -cnotmatch '^RMS_VERSION=([0-9]+\.[0-9]+\.[0-9]+)\s*$') {
    throw 'Expected one configured release version.'
}
$current = $Matches[1]
$record = Read-RollbackSource $target.Name $current
if ($Version -and $Version -cne $record.previous) { throw 'Only the recorded previous release is eligible.' }
$preview = !$Apply -or $WhatIfPreference
# The deployer re-reads the record and checks both image pairs under the deployment mutex.
& "$PSScriptRoot\deploy.ps1" -Environment $target.Name -Version $record.previous -UseExistingImages -ManualRollback -WhatIf:$preview
