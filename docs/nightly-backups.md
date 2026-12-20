# Nightly backups on Windows

Use Windows PowerShell 5.1 in the merged repository. The default schedule is
02:00 local time. Choose a time after closing because PostgreSQL and the uploads
archive are captured separately. Keep the Windows user signed in with Docker
Desktop running. The screen may be locked. The task requests a missed run when
available and three retries 15 minutes apart. It does not wake an offline PC.

## One-time setup after merging

The Production Compose file and environment file remain local. Verify that
Docker Desktop has the running Production stack and cached alpine:3.21 image.
Review the dry runs first.

~~~powershell
git switch master
git pull --ff-only origin master
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\nightly-backup.ps1 -WithRetention -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-nightly-backup.ps1 -WithRetention -RefreshStaging -Apply -WhatIf
~~~

To install after review, run the following once. This registers the nightly
task and refreshes the existing Staging task because its pinned deploy script
changed. Staging may then deploy a successful master release on its next poll.
Omit -RefreshStaging on a PC with no Staging task. Omit -WithRetention to
schedule backups without deletion. Use -At 03:30 to change the time and
-Replace when intentionally updating an existing nightly task.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-nightly-backup.ps1 -WithRetention -RefreshStaging -Apply
~~~

## First live test

Starting this task creates a real Production backup and applies the registered
retention policy. It never deploys Production. Check the task after it returns
to Ready. A successful run has LastTaskResult 0.

~~~powershell
Start-ScheduledTask -TaskName RMS-Production-Backup
Get-ScheduledTask -TaskName RMS-Production-Backup | Select-Object State
Get-ScheduledTaskInfo -TaskName RMS-Production-Backup
Get-ChildItem D:\RMS-Logs\Production -Filter 'backup-*.log'
Get-ChildItem D:\RMS-Backups\Production -Directory | Sort-Object Name -Descending
~~~

Check the latest folder for database.dump, uploads.tar.gz, images.txt and
rms-backup.json. The receipt records checksums for the three backup files.
An additional run on the same local calendar date rechecks the existing backup
and can retry retention. To exercise recovery separately, use restore.ps1 with
the matching source revision and the timestamp folder name as BackupId.
Use -WhatIf first. A recovery drill creates isolated Docker resources.

## Retention and failures

| Set | Kept | Eligibility |
| --- | ---: | --- |
| Production nightly | 5 | Valid Nightly receipts |
| Production before a release | 3 | Valid PreRelease receipts from deploy.ps1 |
| Staging | 2 | Successful updater release records with matching running images |

Retention runs only after a validated nightly backup for that day. Manual and
older unclassified Production backups remain outside the policy. Pre-release
backups are classified before migration so a failed deployment still has a
recovery point. Counts can exceed limits until the next maintenance run.
Automatic maintenance never prunes Docker images, caches or volumes.

If a receipt, checksum or folder fails validation, inspect the log and preserve
the affected files. Check Docker, available disk space (10 GiB minimum on D:),
and any active deployment before retrying. File changes to pinned scripts or
Production Compose require reviewing and reinstalling the nightly task. Hash
failures occur before transcript logging, so also check Task Scheduler.

~~~powershell
Disable-ScheduledTask -TaskName RMS-Production-Backup
~~~

Disabling prevents future starts. Allow a running backup to finish. Keep a
separate protected copy on another device for disk failure or theft. The local
retention policy covers only this PC.
