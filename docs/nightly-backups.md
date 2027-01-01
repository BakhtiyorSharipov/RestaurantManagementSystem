# Nightly backups on Windows

The default schedule is 02:00 local time. Choose a time after closing because PostgreSQL and the uploads
archive are captured separately. Keep the Windows user signed in with Docker
Desktop running. The screen may be locked. The task requests a missed run when
available and repeats every 15 minutes. It cannot wake an offline PC or start
Docker Desktop. The task runs only while its Windows account is signed in.

## How a missed backup is recovered

- From the configured start time until local midnight, the next check attempts
  the backup once Docker responds and the Production database and API are healthy.
  Catch-up can occur during opening hours. Database and upload snapshots are
  separate, so keep the normal overnight window available whenever possible.
- Before the configured time, scheduled checks do nothing. An entire missed
  day cannot be reconstructed. The next backup captures the current state.
- A pending deployment or a busy deployment lock prevents a backup. The task
  never starts containers, changes the application version or restores data.
  Checks that fail before the job starts are still written to the day's log.
- A damaged older backup folder or USB copy is kept for review and named in a
  "Nightly warning" line. It no longer stops new backups or rotation of valid ones.
- If the PC clock goes backwards and a newer backup of the same kind already
  exists, rotation is skipped with a warning so the newest backup is never
  removed. Check the date.
- A backup dated more than a day ahead (made while the clock was wrong) is kept,
  named in a "Backup dated in the future kept for review" warning, and left out of
  rotation, so it cannot stop old backups from expiring. Move it away once checked.
- Local rotation runs before the USB copy. An unplugged USB drive is reported as
  "USB backup incomplete" and retried every 15 minutes, but old local backups still
  expire, so the disk does not fill up.
- A backup that fails halfway removes its own half-written folder.
- On the developer PC, a Staging cleanup problem is a "Staging cleanup failed"
  warning; it never fails the Production backup.
- Failures name the reason, such as less than 10 GiB free or an unhealthy service.
- A validated Nightly receipt for today suppresses another backup. If retention
  fails, the next run revalidates the existing backup and retries retention.
  Manual and pre-release backups do not replace the nightly backup.
- After success, D:\RMS-Logs\Production\nightly-complete.txt records the folder
  ID and retention mode. Subsequent scheduled checks skip work if the expected
  files still exist. This is a performance hint only. The backup job
  still verifies checksums before retention. Folder presence is not a recovery test.
- The Manager shows the newest complete Nightly receipt and the next scheduler
  check. A successful check can be a no-op. Check the receipt date as well as
  task status. Persistent failures need attention even when checks continue.

## Where the job runs

- Restaurant PCs: RMS-Agent runs the native backup from the RMS-Restaurant-Backup
  task that Setup registers. Manager shows its state and the newest Nightly receipt.
- Development PC: Staging Manager runs it (`--scheduled Backup 02:00-Rotate`).
  Create, Repair, Pause and Enable it under **Schedules**. Rotate also expires
  Staging backups. The pin covers the runner and the local Production Compose file.

To test, start the task when due and wait for Ready. LastTaskResult 0 means the
check succeeded, which can be a no-op. Check the newest folder under
D:\RMS-Backups\Production for database.dump, uploads.tar.gz, images.txt and
rms-backup.json. The receipt records checksums for the three backup files.
Use **Test restore** for an isolated recovery drill.

## Retention and failures

| Set | Kept | Eligibility |
| --- | ---: | --- |
| Production nightly | 5 | Valid Nightly receipts |
| Production before a release | 3 | Valid PreRelease receipts from a managed release |
| Production manual | 5 | Valid Manual receipts ("Back up now" in Manager, and Setup's own backups) |
| Staging | 2 | Successful updater release records with matching running images |

Retention runs only after a validated nightly backup for that day. Older backups
without a receipt remain outside the policy and are never deleted automatically.
Each deleted backup is written to that day's `backup-YYYY-MM-DD.log` as
`Nightly removed expired backup: <kind> <folder>` (Staging: `Nightly removed:
Removed expired Staging backup <folder>`), so you can check afterwards what went. Pre-release
backups are classified before migration so a failed deployment still has a
recovery point. Counts can exceed limits until the next maintenance run.
Automatic maintenance never prunes Docker images, caches or volumes.

If a receipt, checksum or folder fails validation, inspect the log and preserve
the affected files. Check Docker, available disk space (10 GiB minimum on D:),
and any active deployment before retrying. A changed runner or Production
Compose file fails the task pin until reviewed and repaired. Check the task
History and Task Scheduler.

~~~powershell
Disable-ScheduledTask -TaskName RMS-Restaurant-Backup
~~~

Disabling prevents future starts. Allow a running backup to finish. Keep a
separate protected copy on another device for disk failure or theft. The local
retention policy covers only this PC.
