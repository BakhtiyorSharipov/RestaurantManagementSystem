# Windows native pilot checks

Use a disposable Windows x64 VM with Docker Desktop, WSL 2 and test data. Keep real restaurants and existing developer tasks untouched during validation. The offline CI kit is unsigned and is only for package checks.

## Developer tasks

The developer machine uses the repository and D:\RMS-Logs and D:\RMS-Backups. A restaurant installation uses its own Agent. Do not migrate installed restaurant tasks with Staging Manager.

1. Put the published single-file RMS-Staging-Manager.exe in its own stable, user-controlled folder, such as `D:\RMS-Staging-Manager`. Scheduled deployment keeps its `checkout` clone there. Select the main master checkout. Use the same Windows account as the tasks.
2. Export the three disposable tasks in Task Scheduler. Check the account, working directory, triggers, missed-run behavior, repetition, time limits and enabled state.
3. Pause one job and wait for running work to finish. Check any legacy hash warning before continuing. Choose **Use native…** and confirm the executable, task, options and pin. Cancel once and verify the action is unchanged.
4. Confirm migration. Compare the XML with the old definition in %LOCALAPPDATA%\RMS\TaskHistory. Check the task remains disabled, with its triggers and account preserved. Only the executable and arguments should change apart from registration metadata. Enable only the test job when ready.
5. Run via Task Scheduler. A malformed definition or invalid pin must prevent work. A successful run or no-op returns 0. Check the task result, receipts and actual data. Repeat for each job.
   - Deployment should skip pending CI, the current commit and rejected commits. An incomplete release should block deployment. Test a different passing master commit and check database and upload contents before and after.
   - Backup should respect the original local start time and rotation option. Verify one nightly copy per day, a retry after an unavailable external destination, and retention only when selected.
   - Image retention should respect the original scope. Keep the current and previous pairs, in-use images and unrelated tags. Check that a missing rollback image prevents cleanup. No global pruning is performed.
6. Pause before replacing the runner. Keep its path unchanged. Review new pins separately. A changed local Production Compose file needs separate approval. To revert, keep the job paused and restore the reviewed original disabled XML using Task Scheduler. Verify the legacy hashes before enabling.

## Restaurant installation and restart

1. Start from a clean VM snapshot. Use the verified release installer. Select sign-in recovery and both jobs. Check the initial backup, Manager and Agent checksum files, shortcuts and task definitions. Record a test order and an uploaded file hash.
2. With Docker Desktop auto-launch off, restart Windows. Sign in to the installing account. Leave Docker and Manager closed. Record the time until the Agent starts Docker and all three containers are ready. Verify the login page, order and upload. Repeat with Docker auto-launch on. Check for duplicate processes and duplicate task registrations.
3. On an isolated Private network, cancel elevation once, then allow a test subnet. Verify the interface, local IPv4 address, remote subnet, inbound TCP 8080 and Private profile. Test a second device. Remove the rule. Repeat with a Public profile, duplicate rule name and changed adapter. Unsafe additions and ambiguous removals must be refused.
4. In the VM only, stop the Agent and move its executable aside. Use the matching verified Setup repair flow. Confirm the pair verifies, existing schedules keep their state, and data survives. Repeat the restart check. Verify a manual backup and isolated restore.
5. Record Windows and Docker versions, artifact hashes, elapsed time, task results and backup verification. Stop the pilot if any step fails. Keep security protection enabled and investigate unexpected file changes before retrying.

## Native kit and scheduler acceptance checks

- Inspect RMS-Windows.zip for scripts/kit-format.txt containing native-v2 and no PowerShell files. Exercise installation on C and D, restart, backup, Resume and removal on separate disposable machines. Verify that an older signed installation keeps its original files and task pins through a Manager upgrade.
- On a disposable developer checkout with no jobs, cancel Create once, then create each job. Check the current account, limited privileges, timing, rotation and image scope. All new jobs must be paused. Enable each separately.
- Pause a native job. Disable its single trigger with a custom start time. Repair must preserve the time. Remove the trigger and check that Repair previews the default schedule. Both repairs must leave the job paused. An unknown action or changed account must block repair.
- Check History after a verified run. The view shows the latest 12 entries per job from %LOCALAPPDATA%\RMS\ScheduleRuns. Up to 50 are retained. Use Windows Task Scheduler for failures before identity verification. History is informational and does not authorize maintenance.

## Isolated checkout and self-update drill

Use a disposable developer VM with three native tasks, one paused, and a test restaurant. Compare task XML and hashes before and after each drill.

1. Leave edits on a feature branch. Deliver a passing master commit and wait for a scheduled deployment. Compare branch, edits, database ID and upload hashes. Check the clone revision, release receipt and Compose project directory.
2. Add a scratch file inside the dedicated clone. Confirm the next eligible deployment stops with an explanation in History and retains the scratch file. Resolve the edit before retrying.
3. Cancel a manual Manager update. Confirm no task changed. Then complete one and verify the reopened build, pins, times and enabled states. Check that a damaged artifact and a changed local Production Compose file block installation.
4. Opt into automatic updates and close the dashboard. Verify the next successful build updates Manager and a later poll deploys Staging. Inspect History and the backup folder. Disable automatic updates and confirm the preference survives restart.
5. In a fixture force the new runner check to fail. Verify that the old executable and task definitions return. Do not use live task registration for fault injection.
