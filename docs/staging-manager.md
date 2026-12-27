# Staging Manager for a Windows development PC

After a successful master build, download **RMS-Staging-Manager** from GitHub Actions. Extract the zip and open **RMS-Staging-Manager.exe** under the Windows account that owns the schedules. Choose the development checkout that the scheduled tasks use. This standalone tool is separate from the restaurant installer.

To launch from source with the .NET 10 SDK, run this in the repository root.

```powershell
dotnet run --project src/RestaurantManagementSystem.StagingManager -- --root "$PWD"
```

## Daily use

- **Pause all** before leaving the development PC idle. Confirm the list and check that all three rows show Paused. Running jobs can finish. Pausing persists across restarts, including the local Production backup. For ongoing Production data, leave backups enabled and use the individual Staging control.
- **Enable all** when returning. This enables all three, including any previously paused individually. A missed run may start immediately. Staging can deploy, backups can run and image retention can remove old images. Use individual controls for a different combination.
- The dashboard reads local status at startup, every 30 seconds and on Refresh. The version comes from .env.staging, the commit and pending marker from D:\RMS-Logs\Staging. Docker checks use Docker Desktop's local Linux engine and the web check uses port 8081. Unknown health can mean Docker or a container is unavailable.
- Last and next runs use Windows local time. The backup schedule checks for due backups. A successful check does not prove a backup was created. Check backup history in Production Manager.

## Staging releases

Use the main master checkout with the local Staging configuration. Get the matching Manager artifact after script changes. The tool compares operational scripts and Staging Compose with files embedded at build time, allowing Git line-ending differences. It does not pull changes or switch branches.

1. **Check GitHub** reads the latest public master SHA and the latest CI push run. The Manager checks at startup and every ten minutes. **View CI** opens that run. Offline GitHub, mismatched commits, incomplete jobs and failed checks block deployment. Local monitoring and rollback can work offline.
2. **Deploy now** previews the existing Staging updater. Confirm only after reviewing the candidate. The updater resolves the latest successful master again, verifies image digests and labels, backs up, migrates, switches and verifies services. It can request the existing image retention task in its configured scope. Manual runs work even with automatic deployment paused.
3. Keep the window open. The live view shows elapsed time and selected progress messages. The local dashboard checks every 30 seconds and every four seconds while a scheduled update is detected. Short scheduled checks can finish between polls.
4. On **Releases**, expand **Deployment history and diagnostics** for recent release and rollback receipts and filtered Staging transcript messages. Local times on transcript messages show the start of the run. Review D:\RMS-Logs\Staging locally for full details. Keep raw transcripts private. If pending.json exists, inspect containers, migrations and backup evidence before manual reconciliation. There is no automatic resume.
5. **Roll back** offers the previous version when the current receipt records unchanged migration history and previous images. Preview checks the actual image IDs and migration history. After confirmation the script backs up and switches the Staging API and client. The database stays in place. The updater skips a rejected commit until a different build arrives.

## Activity

Select **Activity** to inspect up to 500 automatic or manual Staging updater checks from the last seven available daily transcripts. The reader uses the last 512 KiB per log. Filter by deployments or checks needing review. Each row shows local start time, elapsed duration, outcome and the last reported step. A missing end marker or unrecognized outcome warrants a look at the local log. Short runs may finish between refreshes. **Releases** also shows the verified version changes from deployment and rollback receipts.

## Maintenance

Use the matching CI artifact with the main developer checkout on master. Refresh after a deployment. Changes require confirmation and the helper rechecks the plan before applying it. If a scheduled job starts, wait for it to finish and preview again.

- **Scan storage** shows Docker engine totals and the Staging version tags. The engine-wide reclaimable estimate includes other projects. Shared layers mean deleting a tag may free no space. **Review expired tags** lists eligible local Staging API and client tags from the existing retention policy. It preserves current and previous versions and in-use images. It never runs a global prune or deletes registry references, containers, volumes or build cache.
- **Back up now** saves and validates a new Staging copy. The selector lists timestamped folders and the combined size of the three expected files. Files present only means all three are nonempty.
- **Test restore** checks a trusted backup in an offline PostgreSQL sandbox. Leave **Keep the isolated sandbox** selected to inspect it later. Clearing the checkbox requests cleanup of that test only after a successful verification. Failed tests can leave resources for review. This never restores over live data.
- **Recovery sandboxes** uses the selected backup. Click **Find matching sandboxes** and select a result. Matching requires a running, isolated PostgreSQL test container, both expected labeled volumes with no other owners, and matching SHA-256 hashes for the database dump and uploads archive. Stopped, incomplete or unmatched sandboxes stay untouched. Select **Review removal** to see the exact three resources. Confirming permanently removes the test container and both test volumes. The original backup remains available. Remove unwanted sandboxes before expiring their matching backup.

- **Review expired backups** lists only eligible updater-managed Staging backups. The existing retention script protects the two latest eligible releases and manual backups. Confirmed deletion is permanent.
- **Start Docker Desktop** can resume other projects according to their restart policies. Wait until the engine is ready and refresh. **Recover services** starts existing stopped Staging containers in database, API and frontend order. **Restart apps** restarts only Staging API and frontend. Both check service identity, configuration, mounts and readiness. Missing or mismatched containers require inspection. No containers are recreated automatically.

The dashboard, storage inventory, Recover services and Restart apps use native C# checks against the local Docker Desktop Linux engine. The storage panel reports system, checkout and backup drive headroom. Below 10 GiB free the deployment guard blocks updates. Below 15 GiB the panel warns of low headroom. Review and apply check the configured version, container identities and service states under the Staging deployment mutex. Refresh and review again if they change.

Backup, sandbox, cleanup and deployment subprocesses still use Windows PowerShell 5.1 system modules even when launched from PowerShell 7. The module path is scoped to each child process. If maintenance stops, read the panel message and check the selected backup or affected service before retrying. Refresh the inventory after an interrupted cleanup because individual Docker changes can succeed before a later step fails.

## Controls and troubleshooting

**Review hashes** appears on an idle recognized task with changed pins. Check the task name and changed files before confirming. The Manager checks the launcher and files again, updates that existing task only, preserves the trigger and paused state, then verifies the saved command. Enabling a paused task remains separate. Changes to local Production docker-compose.yml require separate manual review. No local Production configuration is bundled.

An unavailable row means the task is missing, inaccessible or fails ownership or launcher checks. Verify the selected checkout, signed-in user and installed task version. Group controls require all three tasks. Changed or missing pinned files permit pausing but block re-enabling that task. Review changes on master before using the corresponding repository task installer to refresh approvals.

If a batch fails, the tool attempts to restore the previous flags. Inspect every row after refresh. If necessary check the same three names in Windows Task Scheduler. To print a read-only snapshot from the repository, run the following.

```powershell
dotnet run --project src/RestaurantManagementSystem.StagingManager -- --status "$PWD"
```
