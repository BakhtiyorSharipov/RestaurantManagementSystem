# Restaurant System Manager preview

The Windows x64 Manager checks releases on demand and can update an existing
Production installation with explicit approval. The restaurant runs independently
of this window. Use the Manager only from a trusted build and protect the local
deployment scripts from unauthorized changes.

## Recover an installed restaurant

See [Resume, repair and removal](windows-install.md#resume-repair-or-remove-from-v1021).
Installed Manager checks its executable against a local SHA-256 record
before starting, including sign-in. The native dashboard needs no maintenance.ps1.
Use **Repair Manager** in the latest verified standalone Setup if the old
helper disappeared or Manager is missing. Close Manager first. Repair checks
the signed release online and the local installation, then replaces Manager, Agent
and their checksums. A running Agent pauses and resumes after replacement.
The repair does not register tasks. For incomplete
restaurant setup use Resume separately. Investigate unexpected file changes
before repair and keep antivirus protection enabled.
This detects accidental changes. A replaced executable could bypass local checks.
Verify Setup independently and investigate unexpected changes on a trusted PC.

If a browser fails while rendering, turn off browser translation and reload.
Check the last change before repeating a payment or order. The browser stores
only the last UI failure code and time in session storage under rms:last-ui-error.

## Update Manager on an installed restaurant PC

Manager and restaurant software have separate versions. A Manager update
replaces RMS-Manager.exe, RMS-Agent.exe and both SHA-256 records inside the installed
Manager folder. It preserves the executable path, desktop shortcut, startup
registration, pinned scripts, scheduled tasks, database, uploads and .env.
Manager does not update the installer scripts in an existing restaurant kit.

### First update from 1.0.19

1. After closing, sign into the installing Windows account. Open Docker
   Desktop if necessary. In Manager create and check a manual backup.
   Record the restaurant version and one test order or product. Close
   Manager and wait for active maintenance to finish.
2. Download the latest Production RMS-Setup.exe and verify its detached
   Sigstore bundle as described in [Windows setup](windows-install.md).
   Use the release containing the new Manager updater (1.0.20 or later).
   The 1.0.19 installer cannot perform this upgrade.
3. Run the verified download outside the installation folder. Confirm
   **Existing restaurant detected**, the expected C:\RMS or D:\RMS folder,
   and the Manager package version. If asked to create an owner or initialize
   a restaurant, close Setup and check the existing drive and folder.
4. Select **Update Manager only**. The updater verifies the latest release,
   signed kit and executable, then checks the maintenance lock. Choose
   **Open Manager**. Under Software updates confirm Manager 1.0.20 while
   the restaurant still displays 1.0.19. Check that the same login, test
   data and backup history are present. Do not use a second fresh install.
5. Review **Startup and recovery**. Earlier sign-in entries continue in
   check-only mode. Disable and re-enable to opt into Agent recovery. Test after restarting and signing into the same account.
   To isolate Manager's Docker launch on a test PC, record Docker's own
   startup preference and disable it temporarily with the owner's permission.
   Restore that preference after testing. Check the local page, phone access
   and saved data. Disable the Agent before intentionally stopping services.
6. Separately use **Check for updates** and **Update now** when ready for
   the restaurant upgrade. Confirm the pre-release backup and previous
   image pair after the service health checks. Recheck data and phone access.

### Later Manager releases

In the installed Manager choose Software updates > Update Manager.
Confirm the download. The old window closes after verifying and launching
the signed package. Review the detected folder and confirm the Manager-only
replacement. If a previous Manager is still exiting, close it and retry.
Checkouts and CI previews do not self-update. If downloads fail, use the
verified standalone package above. A matching or newer Manager is preserved.

Keep the .previous executable for review. If the new Manager cannot start,
close Manager and the updater and use Repair Manager from verified Setup.
Legacy helpers are left untouched and unused. Never touch Docker volumes for a Manager issue.
An interrupted replacement may require manual review. The restaurant
application rollback is separate and does not restore Manager files.

## Background Agent

RMS-Agent.exe is embedded in the signed Setup package and installed beside
Manager. It needs no separate download. The sign-in monitor is separate from the scheduled backup and image jobs.
Its only automatic service changes
are launching Docker Desktop and starting stopped, verified Production containers.
It uses the deployment lock for these actions. Sign-in registration is per user.
See [startup and acceptance testing](windows-install.md#sign-in-startup-and-recovery).
The newest 20 sanitized Agent events appear in Logs. The local log rolls over
at 1 MiB. Check the Agent status by refreshing Overview.

## Run

After a successful master CI run, download the **RMS-Manager-Preview** artifact
from GitHub Actions. Extract the entire folder and open
RestaurantManagementSystem.Manager.exe. Keep the accompanying files. This
self-contained preview is a developer build, separate from the restaurant
installation kit. It is not an Authenticode-signed installer.

The default configuration is D:\RMS\.env. The Manager reads only the configured
RMS_VERSION value for display. The Overview checks the local Docker services separately.
Missing or ambiguous versions appear as Unknown. On the development laptop,
run from the repository root to select its Production configuration explicitly.

~~~powershell
dotnet run --project src/RestaurantManagementSystem.Manager -- --checkout
~~~

Or run the extracted preview executable with --checkout from the repository
root. This targets the checkout's **Production** services, even on a laptop.
No environment file contents are uploaded. Closing cancels a pending check.

## Overview and maintenance

Use the same Windows account
as the restaurant installation. Opening Overview and choosing Refresh read
local state without applying updates. If the installation is missing, check
the path shown under System health. The application targets Production only.

- **System health** checks Docker, the API and database health checks, and the
  frontend HTTP response on port 8080. Refresh after Docker starts. The displayed
  values are a snapshot. If a service shows Check setup, verify the Compose
  project, container labels, image tags and mounted volumes.
- **Back up now** runs the existing validated Production backup and checks the
  resulting files. Manual backups are outside automatic retention. Monitor
  free space on D and keep a separate protected copy.
- **Backup history** lists local backup directories, type and total file size.
  Manual / untracked means the directory has no automatic retention receipt.
  Incomplete entries need investigation. Test recovery in isolation before
  relying on a backup. The dashboard cannot restore or delete data.
- **Enable / Disable** changes only the existing task in that row. Nightly
  backups and Docker image retention have separate controls. Each preserves
  its triggers and retry settings. Manage shared developer image jobs in
  Staging Manager. Use verified Setup and **Resume** to add missing tasks.
  Unavailable means the task could not be identified. Check Task Scheduler.
  If a run fails, open Logs, confirm the scheduled account is signed in and
  Docker and the database are ready, then make a manual backup and check
  the next scheduled check. The last nightly timestamp uses the newest
  recorded Nightly receipt. Manual backups and pre-release backups are separate.
  Updated tasks check for a missing backup every 15 minutes after the scheduled
  time. Existing tasks need [re-registration](nightly-backups.md) to adopt this.
- **Logs** shows recent release and rollback records, nightly outcomes and
  up to 20 alerts per service from the last 200 Docker log lines. It displays
  times and categories only. For further investigation inspect the original
  records locally under D:\RMS-Logs\Production and in Docker Desktop.
- **Restart apps** interrupts orders. After closing, confirm to restart the
  existing Production API and frontend by container ID and verify health.
  The database remains running.
- **Roll back** uses the version recorded in the release receipt. The button
  starts preflight. The deployer verifies the running release, image IDs,
  schema history, disk space and configuration before a separate Windows
  confirmation. Choose No to cancel. Approval creates a backup and switches
  applications only. Verify the screens before reopening. Older kits require
  a reviewed deploy.ps1 supporting ManagerRollbackFrom for this action.

If an action cannot be confirmed, refresh and investigate before retrying.
During maintenance keep the PC powered on. A pending release blocks further
changes until reviewed. Do not remove pending records to bypass this check.

### Development laptop after merge

The Staging task pins the shared deploy.ps1. After merging changes to that
file, review the updated master checkout and refresh the task from there
when ready to resume automatic Staging deployment.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-staging-task.ps1 -Apply -Replace
~~~

## Check a release

Open **Software updates** and click **Check for updates**. An internet connection is needed for GitHub and
Sigstore trust material. A failed check leaves the local version visible.
The preview uses anonymous requests to this public repository. A private
repository will require a dedicated distribution strategy.

- **Unsigned** is expected for v1.0.10. Do not use it as a signed update.
- **Verified** means the signed checksums and release metadata passed, including
  version, image repository, digest format, source commit and migration list.
  The Manager compares the signed ZIP hash with the digest reported by GitHub.
  Checking alone does not download the ZIP or inspect Docker images. Verify actual
  downloaded files before using them.
- **Older** blocks a downgrade. It does not change the installed version.
- **Blocked** means verification failed. Stop and inspect the release workflow.
  No fallback to an unsigned release is allowed.
- **Offline**, **Unavailable** or **Limited** indicate a connectivity, access
  or rate limit problem. Retry later. No release is cached as trusted.

## Update an existing site

Use a current checkout or a restaurant kit containing the Manager-compatible
scripts/deploy.ps1 (ManagerDigest and ManagerFrom parameters). The original
v1.0.11 kit predates these parameters. An older deployer will reject the update.
The Manager updates API and client images only. It does not replace itself,
the kit scripts, Compose configuration or credentials.

1. Close the restaurant and finish orders. Start Docker Desktop, ensure internet
   access and check the configured version and folder. Choose **Check for updates**.
2. **Update now** is enabled only for a newer verified release. Clicking it
   rechecks the signed manifest, then runs the local deployer's disk, Docker,
   migration history and registry checks. No deployment starts until you confirm.
3. Review the Windows confirmation dialog. Choose **No** to cancel or **Yes**
   to proceed. Keep the PC powered on. The Manager blocks closing during this
   operation. Image downloads can take several minutes.
4. The deployer pulls pinned images, validates a pre-release backup under
   D:\RMS-Backups\Production, runs migrations, checks the exact migration list,
   switches applications, verifies health and records the version. Test the
   cashier, kitchen and hall screens before reopening.

If stopped, inspect D:\RMS-Logs\Production for pending-release.json and check
the running versions before retrying. Do not delete pending records. A failed
application switch can roll back automatically only when schema history,
configuration and previous images remain safe. A rollback never restores the
database. If migration state is uncertain, keep orders paused and follow
[Production recovery guidance](production-releases.md) before reopening.

## Signing and promotion

The merged Production workflow uses GitHub OIDC and Cosign to sign the exact
checksums.txt bytes. The bundle includes the signing certificate and transparency
evidence. The Manager requires the GitHub issuer and the exact production.yml
workflow identity on refs/heads/production. The workflow verifies that same
identity before publishing. No long-lived signing key or token belongs on a PC.

After merging into master, test Staging, then follow
[Production promotion](production-releases.md). Check that the next published
release includes checksums.sigstore.json. Confirm that the Manager shows the
expected verified version before using any release asset. Neither the master
build nor a draft PR can exercise the Production signing identity.

For manual verification on a trusted maintenance computer with Cosign 3,
download all four assets from the same stable release into a new directory.
Run these commands there. Never copy release assets over a live installation.

~~~powershell
cosign verify-blob --bundle checksums.sigstore.json --certificate-identity "https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/.github/workflows/production.yml@refs/heads/production" --certificate-oidc-issuer https://token.actions.githubusercontent.com checksums.txt
if ($LASTEXITCODE) { throw 'Signature verification failed.' }
foreach ($name in 'release.json','RMS-Windows.zip') {
    $hash = (Get-FileHash -LiteralPath $name -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
    if ((Get-Content -LiteralPath checksums.txt) -cnotcontains "$hash  $name") { throw "Mismatch for $name" }
}
~~~

The legacy PowerShell installer and updater still rely on manual verification.
No release asset is automatically applied. Protect the production branch and
review changes to its workflow before merging.

## Tests

Native maintenance tests use simulated Docker responses, task templates
and temporary backup and installation folders. Windows CI verifies that the
preview includes Operations Core and omits the legacy helper.

Run dotnet test tests/RestaurantManagementSystem.Manager.Tests. Unit tests use
a fake network and controlled signature responses plus rejection of a malformed
bundle by the real verifier. Production signing requires a real merged promotion.

## External backups and recovery

Open **Backup history → External backups and recovery**. Both destinations
are opt-in. Use separate encrypted NTFS USB drives, keep the recovery keys
elsewhere and unlock the drives before use. RMS checks the USB bus and volume
identity. It does not encrypt files or unlock a drive.

- Choose **Nightly USB**, select the drive and confirm **Configure**. This
  uses the installed nightly task and keeps 14 copies. Check that the task
  is enabled and the installing account is signed in. Installing a newer
  Manager alone leaves older pinned scripts unchanged. If the installed
  kit lacks USB support, use the offline option until a reviewed kit upgrade.
- Choose **Weekly offline drive** on a second device. Once a week after
  closing, create a local backup, choose **Copy latest**, then **Verify
  copies**. Safely eject and store separately. Four copies are kept. This
  workflow is manual so the drive can remain disconnected.
- **Copy latest** uses the newest receipted Production backup. It does
  not capture live changes. Updated Manager and kit create a Manual receipt
  when you use **Back up now**. Manual backups remain outside local automatic
  expiry. Old untracked backups have no receipt and are skipped.
- Each slot records the drive identity and receipt hashes in the local
  Production log directory. The USB folder is RMS- followed by a unique ID.
  A changed drive letter requires reconfiguration. Switching volumes starts
  a separate history. **Disable** preserves the files. Neither operation
  changes the Windows task registration.
- After configuring, make an initial copy and verify it. If today's task
  already completed, automatic copying starts with the next nightly run.
  A failed nightly copy leaves the local backup available and the task can
  retry at its next check. Reconnect the registered drive and inspect logs.
  Preserve partial files and unexpected folders for review. Never repair a
  failed verification by editing the receipt.
- Verification compares file hashes. Rehearse restoring a test restaurant
  on a spare PC before relying on the media. See [replacement PC recovery](windows-install.md#replace-a-failed-server-from-a-production-backup).
