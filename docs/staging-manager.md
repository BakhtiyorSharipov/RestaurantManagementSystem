# Staging Manager for a Windows development PC

After a successful master build, download **RMS-Staging-Manager** from GitHub Actions. Extract the zip and open **RMS-Staging-Manager.exe** under the Windows account that owns the schedules. Choose the development checkout that the scheduled tasks use. This standalone tool is separate from the restaurant installer.

The Manager is published framework-dependent, so each update downloads under 1 MB. It needs the .NET 10 Desktop Runtime, which the .NET 10 SDK installs. Restaurant Manager, Agent and Setup stay self-contained.

To launch from source with the .NET 10 SDK, run this in the repository root.

```powershell
dotnet run --project src/RestaurantManagementSystem.StagingManager -- --root "$PWD"
```

## Scheduled deployment and Manager updates

Requirements: a `D:` drive (Staging backups and logs live in `D:\RMS-Backups` and `D:\RMS-Logs`), and Git for Windows and GitHub CLI installed for all users in Program Files. Per-user or PATH-only installs are ignored on purpose, so a program planted on PATH cannot be run. The developer tasks are named RMS-Staging-Update, RMS-Production-Backup and RMS-Image-Retention; restaurant installs use RMS-Restaurant-Backup and RMS-Restaurant-Image-Retention, so both can exist on one PC.

The first upgrade from an older build still needs a manual handoff. Record which schedules are enabled, pause the three jobs, wait for idle, save the previous executable and replace it at the **same registered path** with the verified CI artifact. From the master checkout use **Schedules → Repair** for each native task, review its scope and then restore only the previously enabled jobs. Keep using the same Windows account. Builds up to aa1984f always reject the downloaded ZIP as failing integrity verification, so they also need this manual handoff once.

- The scheduled Staging job uses Git for Windows in Program Files. On its first eligible deployment it creates a `checkout` clone in the Manager's folder, shown under **Schedules**. Keep Manager in its own folder, such as `D:\RMS-Staging-Manager`, so the clone, update work folder and short-lived lock files stay out of your projects. Lock files remove themselves when released. It fast-forwards master only to the successful CI commit. A changed origin, local edits, ignored files, a rejected build or a different remote head blocks deployment. Keep this clone solely for Manager.
- The original folder remains the Compose project directory and keeps the single local .env.staging. Deployment updates its RMS_VERSION. No secrets are copied to the clone. The developer branch can stay checked out during a scheduled Staging release, nightly backup and image retention. Their Staging cleanup reads Compose from the dedicated checkout, and a changed tracked Compose file still fails its task pin. Manual actions still require master.
- GitHub API calls are signed with the GitHub CLI sign-in when available, which allows 5,000 calls an hour instead of 60 shared by the whole network. Without a valid sign-in they stay anonymous. The token is kept in memory and sent only to api.github.com.
- **Check for Manager update** reviews a successful master artifact. **Turn on automatic updates** opts this account, executable and checkout into automatic updates during the Staging poll. Leave the dashboard closed for background updates. Both paths require GitHub CLI in Program Files signed in to github.com with read access to Actions. Verify all three native schedules before updating.
- Manager checks the run, repository, commit, ZIP digest, file list and executable revision. The worker saves task XML and the prior executable under .rms-staging-updater beside Manager. It preserves the registered path, options, triggers and enabled states. A failed replacement check triggers rollback. Concurrent edits block overwriting a changed definition. Check **Schedules → Staging deployment → History** and review the saved files if recovery is incomplete or the PC lost power. Each update keeps the two newest earlier attempt folders and any folder with a `.failed` file, and removes older ones.
- Before downloading, the scheduled poll asks GitHub which files changed since the installed Manager build. It skips the download when none of the Manager's inputs changed (its source, Operations.Core, the shared Docker path file, the embedded Staging Compose file and the CI workflow) and deploys on the same poll. A failed, truncated or unclear comparison downloads as before.
- An automatic attempt defers deployment until the next poll. A failed attempt waits six hours before retrying the same build. A different successful commit is eligible immediately. The Manager artifact comes from developer CI and uses GitHub artifact checksums. Production signing and restaurant updates remain separate.

## Daily use

- **Pause all** before leaving the development PC idle. Confirm the list and check that all three rows show Paused. Running jobs can finish. Pausing persists across restarts, including the local Production backup. For ongoing Production data, leave backups enabled and use the individual Staging control.
- **Enable all** when returning. This enables all three, including any previously paused individually. A missed run may start immediately. Staging can deploy, backups can run and image retention can remove old images. Use individual controls for a different combination.
- The dashboard reads local status at startup, every 30 seconds and on Refresh. The version comes from .env.staging, the commit and pending marker from D:\RMS-Logs\Staging. Docker checks use Docker Desktop's local Linux engine and the web check uses port 8081. Unknown health can mean Docker or a container is unavailable.
- Last and next runs use Windows local time. The backup schedule checks for due backups. A successful check does not prove a backup was created. Check backup history in Production Manager.

## Staging releases

Use the main master checkout with the local Staging configuration. Manual operations verify Staging Compose against the embedded copy, allowing Git line-ending differences. It does not pull changes or switch branches.

1. **Check GitHub** reads the latest public master SHA and the latest CI push run. The Manager checks at startup and every ten minutes. **View CI** opens that run. Offline GitHub, mismatched commits, incomplete jobs and failed checks block deployment. Local monitoring and rollback can work offline.
2. **Deploy now** previews the native C# deployment plan. Confirm only after reviewing the candidate. The updater resolves the latest successful master again, verifies image digests and labels, backs up, migrates, switches and verifies services. Manual deployment never triggers the shared retention task. Review expired tags separately. Manual runs work even with automatic deployment paused.
3. Keep the window open. The live view shows elapsed time and selected progress messages. The local dashboard checks every 30 seconds and every four seconds while a scheduled update is detected. Short scheduled checks can finish between polls.
4. On **Releases**, expand **Deployment history and diagnostics** for recent release and rollback receipts and filtered Staging transcript messages. Local times on transcript messages show the start of the run. Review D:\RMS-Logs\Staging locally for full details. Keep raw transcripts private. If pending.json exists, inspect containers, migrations and backup evidence before manual reconciliation. There is no automatic resume.
5. **Roll back** offers the previous version when the current receipt records unchanged migration history and previous images. Preview checks the actual image IDs and migration history. The confirmation identifies the commit that will be rejected. After confirmation Manager backs up Staging and switches only the API and client. The database stays in place.
6. **Prepare Production release** is enabled when Staging runs the latest passing master. It is read-only. It checks the running containers, image IDs and revision labels against the receipt, the deployed checkout and the frontend, copies the RMS-STAGING line and can open the pre-filled production PR. See [Publish a tested restaurant release](production-releases.md).

**Before a rollback drill**, plan how to return to the desired code. Both Manager and automatic deployment skip the rejected commit. Rerunning CI on that commit cannot make it eligible again. Merge a different commit into master and wait for CI to pass. If automatic deployment is enabled, it may install that build before a manual drill. Check the current and previous versions again before confirming. Never edit the release or rollback receipts to force a redeployment.

The PowerShell scripts were retired in 8.19. Deployment, rollback, backups, retention and schedules are native C#; see [nightly backups](nightly-backups.md) and [image retention](image-retention.md) for the policies.

## Activity

Select **Activity** to inspect up to 500 automatic or manual Staging updater checks from the last seven available daily transcripts. The reader uses the last 512 KiB per log. Filter by deployments or checks needing review. Each row shows local start time, elapsed duration, outcome and the last reported step. A missing end marker or unrecognized outcome warrants a look at the local log. Short runs may finish between refreshes. **Releases** also shows the verified version changes from deployment and rollback receipts.

## Maintenance

Use the matching CI artifact with the main developer checkout on master. Refresh after a deployment. Changes require confirmation and the helper rechecks the plan before applying it. If a scheduled job starts, wait for it to finish and preview again.

- **Scan storage** shows Docker engine totals and the Staging version tags. The engine-wide reclaimable estimate includes other projects. Shared layers mean deleting a tag may free no space. **Review expired tags** lists eligible local Staging API and client tags from the existing retention policy, plus unused pulled copies older than two days. It preserves current and previous versions and in-use images. It never runs a global prune or deletes registry references, containers, volumes or build cache.
- **Back up now** saves and validates a new Staging copy. The selector lists timestamped folders and the combined size of the three expected files. Files present only means all three are nonempty.
- **Test restore** checks a trusted backup in an offline PostgreSQL sandbox. Leave **Keep the isolated sandbox** selected to inspect it later. Clearing the checkbox requests cleanup of that test only after a successful verification. Failed tests can leave resources for review. This never restores over live data.
- **Recovery sandboxes** uses the selected backup. Click **Find matching sandboxes** and select a result. Matching requires a running, isolated PostgreSQL test container, both expected labeled volumes with no other owners, and matching SHA-256 hashes for the database dump and uploads archive. Stopped, incomplete or unmatched sandboxes stay untouched. Select **Review removal** to see the exact three resources. Confirming permanently removes the test container and both test volumes. The original backup remains available. Remove unwanted sandboxes before expiring their matching backup.

- **Review expired backups** lists only eligible updater-managed Staging backups. The native review protects the current and rollback releases and never selects a manual backup without a release receipt. Backups without Staging environment evidence are skipped. Confirmed deletion is permanent.
- **Start Docker Desktop** can resume other projects according to their restart policies. Wait until the engine is ready and refresh. **Recover services** starts existing stopped Staging containers in database, API and frontend order. **Restart apps** restarts only Staging API and frontend. Both check service identity, configuration, mounts and readiness. Missing or mismatched containers require inspection. No containers are recreated automatically.

The dashboard, storage inventory, Recover services and Restart apps use native C# checks against the local Docker Desktop Linux engine. The storage panel reports system, checkout and backup drive headroom. Below 10 GiB free the deployment guard blocks updates. Below 15 GiB the panel warns of low headroom. Review and apply check the configured version, container identities and service states under the Staging deployment mutex. Refresh and review again if they change.

Manual backup, isolated restore, sandbox management, retention, deployment and rollback run in C# using the Docker Desktop CLI. Installing a Manager build does not create, enable or start scheduled jobs.

A confirmed deployment writes pending.json before changing tags or services. An application switch failure can restore the previous pair only while the migration history and original configuration still match. Inspect the pending record even after an automatic recovery. A successful manual rollback records the rejected commit so the updater can skip it. If maintenance stops, read the panel message and check the selected backup or affected service before retrying. Refresh the inventory after an interrupted cleanup because individual Docker changes can succeed before a later step fails.

## Controls and troubleshooting

A missing task offers **Create** and starts paused. A paused native task with a changed runner, pin or trigger offers **Repair**, which recomputes the pin, preserves timing and leaves it paused. Changes to local Production docker-compose.yml require separate review. An unavailable row means the task is inaccessible or fails ownership or runner-path checks. Verify the selected checkout, signed-in user and executable path. A legacy PowerShell task from before 8.11 is no longer migrated: delete it in Task Scheduler, refresh, then **Create**. Group controls require all three tasks. Changed pins permit pausing but block re-enabling that task.

If a batch fails, the tool attempts to restore the previous flags. Inspect every row after refresh. If necessary check the same three names in Windows Task Scheduler. To print a read-only snapshot from the repository, run the following.

```powershell
dotnet run --project src/RestaurantManagementSystem.StagingManager -- --status "$PWD"
```
