# Local Docker image retention

The optional RMS-Image-Retention Windows task runs daily at 03:00 local time
while the Docker Desktop user is signed in. It requests a missed run when
available and three retries 15 minutes apart. It is independent of deployment
and backup schedules. Merging this code does not install the task.

## Preview first

Run from the merged repository in Windows PowerShell 5.1. Use Both for the
development laptop and Production on a restaurant PC without Staging.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\image-retention.ps1 -Environment Both -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-image-retention.ps1 -Environment Both -WhatIf
~~~

The first command lists local references eligible at that moment. The second
previews the schedule. Neither command changes Docker or registers a task.

## Selection rules

- Check the local Docker Desktop engine, deployment locks, pending markers,
  configured version, Compose project, running images, health and frontend.
- Keep the running release and the previous version recorded by its successful
  deployment. A missing current receipt preserves all images for that environment.
  A missing rollback image, changed tracked tag or failed check blocks cleanup.
- Select older numeric API and client tags in the exact RMS repositories.
  Before receipt tracking began, only complete older version pairs qualify.
  Unrecorded gaps, newer candidates and custom aliases such as latest,
  migration-test, backup and rollback are preserved.
- Skip image IDs used by any running or stopped container. Before each
  removal, check the reference and usage again. There is no force or prune.
- A digest-only local GHCR reference must match an expired release receipt
  and have no remaining tagged use. This never removes packages from GitHub.
  Multiple references can share one image, and cached layers may still use disk.
- Keep backup files, release receipts, volumes, containers and build cache.
  The separate backup retention task has its own policy.

## Enable only after explicit cleanup approval

Adding -Apply to the installer authorizes recurring removal. A missed trigger
may run shortly after registration. Review the preview immediately beforehand.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-image-retention.ps1 -Environment Both -Apply
~~~

Use -At 04:00 to change the time and -Replace to intentionally update an
existing task. The installer requires clean, reviewed files on master.
The task pins the script hashes. Review and reinstall after those files change.
The monthly log folder is D:\RMS-Logs\ImageRetention. Hash check failures
occur before logging, so also check Task Scheduler.

~~~powershell
Get-ScheduledTaskInfo -TaskName RMS-Image-Retention
Disable-ScheduledTask -TaskName RMS-Image-Retention
Enable-ScheduledTask -TaskName RMS-Image-Retention
~~~

Disabling prevents future starts. Let any active run finish before changing
Docker tags manually. Preview again after a failure because earlier individual
removals might already have completed.
