# Windows Staging updates

Use Windows PowerShell 5.1 from the repository root, under the account that runs Docker Desktop.
Start with a running Staging installation, a local `.env.staging`, Linux containers,
and at least 10 GiB free on the system drive and D drive. This updater reads the
public GitHub API. A private repository will require authenticated API access.
The user running the task must be able to pull both GHCR packages.

## First test after merging

Wait for the **push to master** run of CI to finish. PR builds do not publish.
Check out the merged master locally and run the preview.

```powershell
git switch master
git pull --ff-only origin master
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update-staging.ps1 -WhatIf
```

Confirm both digests, the commit and the proposed Staging version. The next command
will pull the pair, back up Staging, run migrations, switch the API and frontend,
check health and save the new version in `.env.staging`. Allow a brief interruption.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update-staging.ps1 -Apply
if ($LASTEXITCODE) { throw 'Inspect Staging logs before retrying.' }
docker ps --filter name=rms-staging --format 'table {{.Names}}\t{{.Image}}\t{{.Status}}'
(Invoke-WebRequest http://localhost:8081 -UseBasicParsing).StatusCode
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update-staging.ps1 -WhatIf
```

Expect HTTP 200, healthy API and database, matching API/client versions and an
already-running message. Check a product image and a test order in the UI.
Review the daily log and release receipt in `D:\RMS-Logs\Staging`.

The updater pulls API and client concurrently. It prefixes each Docker event
with the service name and reports elapsed time, completed layers and outstanding
layer IDs every 15 seconds. Layer counts are not byte percentages. Compare the
combined time with earlier runs rather than adding the two overlapping times.
Each image has a 30-minute pull limit. For a slower connection,
add `-PullTimeoutMinutes 60` to the manual update command. A timeout stops
both local pull clients before tagging, backing up or migrating. Docker may
retain downloaded layers. Check Docker Desktop before retrying.

Master CI exports BuildKit inline caches in the two commit images. Subsequent
master pushes use the previous master images as cache sources when available.
The first optimized push seeds the cache. Changed base images or build inputs
can still require new layers. Each build sets and verifies its own revision
label, then runs the existing migration and login smoke test before publishing.
The API uses separate application and framework-dependent Linux EF bundle
layers. Keep the matching ASP.NET runtime in the final image.

After changes to update-staging.ps1, review the merged checkout and refresh
the scheduled task to approve its new hash. Until then it rejects the changed
file before it can start a transcript.

## Enable after the first successful manual test

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-staging-task.ps1 -Apply
Get-ScheduledTaskInfo -TaskName RMS-Staging-Update
```

The task checks every five minutes while signed in. A subsequent successful
master build is eligible automatically. No local Git pull is performed.
The installer pins hashes of the updater, deployment helpers and Staging Compose
file. Keep the checkout available. For infrastructure changes, disable the task,
review the merged files, update the checkout and reinstall with `-Apply -Replace`.
Changed hashes stop the launcher before logging. Check Task Scheduler for errors.

```powershell
Disable-ScheduledTask -TaskName RMS-Staging-Update
```

Disabling prevents future starts. Let any deployment in progress finish.

## Failure handling

Failed or incomplete CI, stale master, insufficient space and unexpected tags block
updates. Download and validation errors can leave local image data. The updater
does not overwrite conflicting tags. Once tagging begins, a failure leaves
`pending.json` and prevents unattended retries. Inspect the log, backup,
current version, running containers and EF migration history first.
Automatic application rollback requires unchanged migration history. Never
assume a failed migration was undone. The recovery drill in `restore.ps1`
creates isolated resources and does not replace the running database.

Only after verifying it is safe to retry the same release, preview with
`-Resume -WhatIf`, then use `-Resume -Apply`. If the version was already saved
but the receipt was interrupted, reconcile the receipt manually before resuming.

## Optional retention

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\staging-retention.ps1 -WhatIf
```

Review the list before separately authorizing `-Apply`. The scheduled task
never runs cleanup. Retention keeps the last two consecutive managed releases
and their pre-deployment backups. It skips unmanaged tags and backups, including
those created before this updater. It never prunes caches or removes volumes.
Space recovered depends on shared image layers and other references.
