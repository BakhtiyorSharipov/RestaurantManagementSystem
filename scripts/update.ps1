<#
.SYNOPSIS
Preview a specific tested Staging release for Production. Applying it requires
both -Apply and interactive confirmation from the existing deployer.
.EXAMPLE
.\scripts\update.ps1 -Version 1.0.4
.EXAMPLE
.\scripts\update.ps1 -Version 1.0.4 -Apply
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][ValidatePattern('\A(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)\z')][string]$Version,
    [ValidateNotNullOrEmpty()][string]$ReleaseFile = "D:\RMS-Logs\Staging\release-$Version.json",
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$preview = !$Apply -or $WhatIfPreference
& "$PSScriptRoot\deploy.ps1" -Environment Production -Version $Version -ProductionReceipt $ReleaseFile -WhatIf:$preview
