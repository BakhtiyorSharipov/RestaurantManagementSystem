# Manually promote a tested Staging release

Use Windows PowerShell 5.1 at the repository root on an existing installation.
The release number is the tested **Staging** version, higher than the current
Production version. The updater never picks the newest version automatically.
Choose the version you actually tested. The examples below use 1.0.4.

## Before the first promotion

After merging this change, pull the approved master on the laptop. The Staging
task pins deploy.ps1. Refresh its reviewed file hashes on the laptop once.

~~~powershell
git switch master
git pull --ff-only origin master
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-staging-task.ps1 -Apply -Replace
~~~

On a separate restaurant PC, use the reviewed scripts, the restaurant's existing
Production Compose and .env files, and Docker Desktop with access to both GHCR
packages. Keep the restaurant database and configuration local. Transfer just
the approved release receipt from D:\RMS-Logs\Staging\release-1.0.4.json via a
trusted channel. Place it in the same location or supply -ReleaseFile followed
by the path. A receipt is not signed. Confirm its version, commit and both
digests against the successful master CI run. A Staging deployment receipt
alone cannot prove that a human has tested the release.

## Preview

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update.ps1 -Version 1.0.4
~~~

The default preview and -Apply -WhatIf are read-only. They check Production
identity, disk space, health, volumes, migration history and remote image
metadata. Both images must identify the same commit and the expected
repository. Registry access is required even with cached images.

## Apply during a closed maintenance window

Stop taking orders and confirm there is a recent recoverable backup. Run this
only after checking the preview and reviewing migration compatibility.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update.ps1 -Version 1.0.4 -Apply
~~~

Review the version and answer the interactive Production confirmation. The
deployer pulls both digests, verifies the local image identities, prepares
versioned Production tags and records a mandatory pre-release backup. It runs
the migration bundle, switches the API and frontend and verifies health. It
updates only RMS_VERSION in the local Production .env after verification.
Never automate the confirmation. A live release can interrupt service.

Check the exit code, release receipt, API health, login, menu images and the
cashier, kitchen and hall screens before reopening.

~~~powershell
$LASTEXITCODE
Get-Content D:\RMS-Logs\Production\release-1.0.4.json
docker ps --filter name=rms- --format 'table {{.Names}}\t{{.Image}}\t{{.Status}}'
(Invoke-WebRequest http://localhost:8080 -UseBasicParsing).StatusCode
~~~

## If anything fails

- Before migration, fix the reported issue and preview again. Pulled layers
  and matching tags can be reused. Conflicting tags are never overwritten.
- From migration onward, D:\RMS-Logs\Production\pending-release.json records
  the old version, candidate, digests and backup path. A remaining marker
  blocks another Production deployment, even after an application rollback.
- Check actual containers, service health, RMS_VERSION and EF migration history.
  Automatic application rollback is conditional on unchanged migration history
  and known deployment state. Database changes are never automatically undone.
- Keep the restaurant closed if state is uncertain. Use restore.ps1 with the
  previous revision and backup ID to validate a separate recovery sandbox.
  Preserve the marker as an incident record outside its active path only after
  a responsible operator has reconciled the live state. Never blindly retry
  migrations or restore over the active database.
