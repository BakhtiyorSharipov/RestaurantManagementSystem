# Install a new Windows restaurant server

> **Native kit**. New releases contain a scripts/kit-format.txt marker and release manifest. Use the verified RMS-Setup.exe for installation and Resume, Manager for updates and backups, and the installed Agent for scheduled work. Instructions below that run PowerShell scripts from the kit apply only to older packages. Never copy those scripts into a native installation.

Use one dedicated x64 PC per restaurant. Check the approved version in
scripts\restaurant-release.json. No developer checkout, Rider, Git, Node or .NET SDK is needed.
Use the update workflow for existing servers. Never copy another restaurant's
.env, volumes, logs or backups.

## Existing installations

To upgrade a v1.0.19 Manager, close Manager and use a verified v1.0.20 or
later RMS-Setup.exe. Expect **Existing restaurant detected** and **Update
Manager only**. Stop if a fresh installation wizard appears. Follow the
[Manager upgrade checklist](manager.md#first-update-from-1019) in the repository.

Setup and Manager look under both Program Files\Docker\Docker and the current
account's LocalAppData\Programs\DockerDesktop. The Docker CLI fallback affects
only the process and its children. No global Windows PATH changes are required.

## Resume, repair or remove from v1.0.21

Use verified standalone Setup outside the restaurant directory or **Software
updates → Repair or remove** in an installed Manager. Close Manager and finish
all orders first. Keep internet access for release verification. Use a trusted
Windows PC with Docker running under the installing account.

- **Resume** handles failures after services, migrations and the Admin account
  exist. It checks the signed original kit, running images, database and uploads,
  verifies the web endpoint and creates a validated manual backup.
  Tick any missing schedules and sign-in option you want to add. Existing tasks
  stay unchanged. It restores Manager and missing shortcuts without reseeding
  the owner or reapplying migrations. Check Overview, backup history, sign-in
  and one existing order. For earlier interruptions or changed kit files,
  preserve the installation and inspect the failing step.
- Supported initial kits start at 1.0.20. The running app must match the original
  or latest signed version. Manager upgrades keep existing pinned kit scripts.
  Scheduled native backups retry Docker readiness up to three times.
- **Delete RMS** is for retiring a working installation. First make a separate
  verified backup away from the PC. Remove the RMS LAN rule under Connect
  devices if present. Expand the removal section, type **DELETE RMS DATA** and
  confirm. Setup stops the web client and validates a fresh backup before
  unregistering owned tasks, removing containers, local release tags, network,
  live database and uploads volumes, installed kit and Manager files, matching
  sign-in registration and desktop links. In-use or shared registry references
  can remain. Docker Desktop, WSL, PostgreSQL and Alpine base images stay.
  Protect the drive-local RMS-Removed-* archive. It includes configuration
  secrets, backups, logs and any unrecognized files. This is not secure erasure.
  If removal stops partway, inspect the archive, tasks and Docker inventory
  before retrying. Never prune Docker to clear a failed installation.

## Guided installation for a fresh PC

1. Install Docker Desktop with Linux containers and Compose 2.20 or later.
   Enable virtualization and WSL 2 if required, restart Windows if prompted,
   sign in and wait for Docker to start. Keep internet access during setup.
2. Download RMS-Setup.exe from the latest Production release. Verify its
   detached bundle before launch using Cosign on a trusted computer.

       cosign verify-blob --bundle RMS-Setup.exe.sigstore.json --certificate-identity https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/.github/workflows/production.yml@refs/heads/production --certificate-oidc-issuer https://token.actions.githubusercontent.com RMS-Setup.exe

3. Run the verified EXE. Choose C:\RMS or D:\RMS. Keep 10 GiB free on
   the Windows and installation drives. Setup checks its embedded ZIP
   against the signed release. If stale, download the current installer.
4. Set and confirm a unique password for username admin, role Admin.
   Review the nightly backup and image retention options, then confirm.
   Leave the PC on until setup verifies login and the initial backup.
5. Open the Manager and sign in to the restaurant at http://localhost:8080.
   Test after Windows sign-in and Docker startup. Follow the device checks
   below using your chosen drive. If setup fails, preserve all files and
   volumes for diagnosis. Never rerun fresh setup over an installation.

## Repair Manager independently

Close Manager and open the latest verified RMS-Setup.exe. Choose **Repair Manager**
to replace Manager and its companion Agent, including installations missing the
old maintenance.ps1. Internet access is required for signature verification.
Docker can stay offline. The existing restaurant version, Windows tasks, data
and sign-in preference are preserved. Resume is for interrupted setup.

## Scheduled maintenance and network interruptions

Windows Setup creates selected tasks after installing Manager and Agent.
**Resume** adds missing selections and preserves existing schedules, including
disabled tasks. Manager-only upgrades leave legacy tasks in place. For the
first test, verify the task actions in Task Scheduler and check the backup
receipt and image status after their scheduled runs. The installing Windows
account must be signed in. Keep Docker Desktop running.

Setup retries temporary registry failures when reading image metadata or
pulling images. It waits 5 seconds and then 10 seconds, with three attempts
total. Check the connection and registry permissions if it stops. Never delete
an existing database to retry a download.

## Sign-in startup and recovery

On the owner page, opt into **Start Agent at sign-in** to enable automatic
recovery. The installed RMS-Agent.exe runs under the installing account after
Windows sign-in, independently of the Manager window. It uses the existing
RMS-RestaurantStartup entry. Windows Startup apps policy can block this entry.
Setup leaves Windows login, sleep, lid and Docker Desktop preferences unchanged.
New Windows tasks launch separate Agent processes. Disabling sign-in monitoring
leaves those tasks enabled. Keep the laptop awake while serving orders.

**Disable at sign-in before deliberately stopping Docker or RMS.** This stops
the Agent for this account and removes its startup command. Enable it again in
Manager and sign in again to restart monitoring. Earlier Manager installations
retain their existing check-only startup command after upgrade. Disable and
re-enable it once to opt into monitoring. An unrelated command in the same
registry value blocks changes.

### Restart acceptance test

1. On a spare PC with test data, record a test order, close Manager, reboot
   and sign in with the installing Windows account. Leave Docker and Manager closed.
2. Allow up to three minutes for the Docker engine, then service health checks.
   The Agent launches Docker Desktop when needed and starts only verified stopped
   containers in database, API, frontend order. No container is recreated.
3. Open http://localhost:8080 and check the test order. Check phone access.
   Open Manager, refresh Overview and inspect Agent events in Logs.
4. In a disposable installation, stop the client container. Two consecutive
   failed one-minute checks should trigger recovery. Verify the existing
   container ID and order again. Disable monitoring before maintenance.
5. Check that disabling sign-in stops monitoring. Docker's own startup and
   restart policies remain independent. Use **Recover services** for manual recovery.

On an unresolved failure, inspect the alert and the local Production agent.log.
The Agent keeps checking without repeatedly starting services until health returns.
Pending releases and active maintenance defer recovery. Missing containers,
wrong volumes, paused services and other installation identities require review.
Preserve data and backups. Use verified Setup for missing Agent files.

## Connect the cashier, kitchen and hall

1. Use a dedicated staff router or an isolated staff network. Keep guest
   devices separate. Reserve the server IPv4 address in the router and keep
   the server awake. Never forward port 8080 to the internet. HTTP traffic,
   including logins, is unencrypted. Do not use an untrusted network.
2. On the final Setup screen or in Manager Overview choose **Connect devices**.
   Select the physical adapter connected to the staff router. Links require
   a private IPv4 address, a Windows Private profile and a local HTTP 200.
   The tool never changes network profiles, DHCP or router settings.
3. Choose Cashier (/cashier), Kitchen (/kitchen), Hall (/hall) or Owner
   (/admin). Scan the QR code or copy the link to the device browser.
   Sign in with the corresponding Cashier, Cook or Admin account. If login
   redirects to another page, reopen the link. Hall has a public display
   route. A TV needs a browser or a connected computer.
4. First test from the second device. If blocked, review client isolation,
   network selection and firewall policy. On a trusted staff subnet only,
   **Allow staff subnet** asks for confirmation and Windows administrator
   approval. It adds an inbound Private TCP 8080 rule limited to the selected
   interface, local IP and IPv4 subnet. Every device on that subnet can reach
   the entire website. Existing Docker and Windows rules may already permit
   wider access. **Remove RMS rule** removes only the Manager rule.
5. Keep the router powered and disconnect its internet uplink on the test
   network. Reload all three screens. Place a test order, check kitchen and
   hall updates and verify uploaded images. Weather, updates and installation
   downloads require internet. Reconnect the uplink after testing.
6. Address changes trigger a rescan while the window is open. Refresh after
   a profile change. Review old rules, then rescan links and update bookmarks.
   Confirm a guest device cannot reach the site before using real data.

## ZIP fallback on D drive

### 1. Prepare the friend's test laptop

Use test data only. Get the owner's permission for Docker Desktop, startup at
sign-in, the two scheduled tasks and the new folders on D. Back up their
important files first. Keep the laptop plugged in. Avoid using a work-managed
computer without its administrator's approval.

Open Windows PowerShell and run these read-only checks.

~~~powershell
Get-Volume -DriveLetter C,D | Select-Object DriveLetter,FileSystem,DriveType,@{Name='FreeGiB';Expression={[math]::Round($_.SizeRemaining/1GB,1)}}
Get-NetTCPConnection -State Listen | Where-Object LocalPort -eq 8080
Get-Item D:\RMS,D:\RMS-Backups,D:\RMS-Logs -ErrorAction SilentlyContinue
Get-ScheduledTask -TaskPath '\' | Where-Object TaskName -like 'RMS-*'
wsl.exe --version
~~~

The first command must show both fixed drives. The next three should return
nothing. If D is missing, removable, a DVD drive or already contains RMS data,
stop. Do not repartition a borrowed laptop or delete anything to pass setup.
If WSL is missing or outdated, follow the
[Docker Desktop Windows setup guide](https://docs.docker.com/desktop/setup/install/windows-install/)
and reboot if requested.

1. Install Docker Desktop with Linux containers and Compose 2.20 or later.
   Start it as the Windows account that will operate the restaurant. Enable
   startup on sign-in. Keep this account signed in and disable sleep during
   operation and overnight maintenance. Verify that Docker starts after reboot.
2. Use Windows PowerShell 5.1, a fixed NTFS D drive and at least 10 GiB free on
   both C and D. Have internet access to Docker Hub and GHCR during installation.
   If the packages are private, sign in to GHCR with read-only package access.
   The kit contains no registry credentials.
3. Only use a trusted artifact. Keep the
   LAN private. Port 8080 serves HTTP on the PC's network interfaces. Do not
   forward it through the router.

In Docker Desktop open Settings > General, enable **Start Docker Desktop when you
sign in to your computer** and apply the change. Wait for the engine to start.
This is a per-user setting. The server is unavailable at the Windows login screen
after a reboot. No automatic Windows login is configured. Once signed in, locking
the screen is fine. Signing out or sleeping can interrupt service.

~~~powershell
docker version --format '{{.Server.Os}}/{{.Server.Arch}}'
docker compose version
docker buildx version
docker ps -a --filter name=rms-
docker volume ls --filter name=restaurantmanagementsystem
~~~

Expect linux/amd64, Compose 2.20 or newer, Buildx and no existing RMS containers
or volumes. Do not proceed on your development laptop.

## 2. Download and preview

On your own computer open the repository's
[Production releases](https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/releases).
Select the approved version and download **RMS-Windows.zip**, **checksums.txt**
and **checksums.sigstore.json**. Verify the signed checksums on your own PC
before transferring the kit. With Cosign 3 installed, run the following command
from the folder containing those files.

~~~powershell
cosign verify-blob --bundle checksums.sigstore.json --certificate-identity "https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/.github/workflows/production.yml@refs/heads/production" --certificate-oidc-issuer https://token.actions.githubusercontent.com checksums.txt
~~~

Stop if the signature is missing or verification fails.
Compare the output of `Get-FileHash .\RMS-Windows.zip` with its SHA-256 entry
before extracting. Stop if it differs. Use only the trusted release page.
Transfer only this ZIP to the test laptop. Extract All to a new
folder such as Downloads\RMS-Setup. Do not extract to D:\RMS. Open that folder
in Explorer, type powershell in the address bar and press Enter.

~~~powershell
Test-Path .\scripts\install-restaurant.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-restaurant.ps1
$LASTEXITCODE
~~~

Expect True, the fresh Production plan and exit code 0. Stop on any error.
The preview checks registry metadata and does not create an installation.

## 3. Install

Run this command once. Omit -Apply for a read-only preflight.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-restaurant.ps1 -Apply
$LASTEXITCODE
~~~

Enter a unique admin password twice at the masked prompts. Use 14 to 64 letters,
digits or the characters ._!@%+-. Save it in a password manager. Setup generates
separate random PostgreSQL and JWT secrets. The protected D:\RMS\.env contains
service secrets. The owner password is passed over stdin and is absent
from the installed .env. Limit local admin and Docker access. Never share
the installed folder. Only the original CI kit is suitable for another site.

Setup creates the Production project, applies EF migrations before API startup,
checks image identities, migration IDs, frontend and admin login, then makes a
validated backup and registers daily tasks for this account. The first installation
has no previous version. Automatic rollback becomes possible after a compatible
managed upgrade.

Wait for the installation verified message and exit code 0. If either is missing,
go to step 6. Do not run the command again after files have been installed.

## 4. Verify the server

~~~powershell
Set-Location D:\RMS
docker ps -a --filter name=rms- --format 'table {{.Names}}\t{{.Image}}\t{{.Status}}'
docker exec rms-api curl -fsS http://localhost:8080/health/ready
(Invoke-WebRequest http://localhost:8080 -UseBasicParsing -TimeoutSec 10).StatusCode
Get-ScheduledTask -TaskName RMS-Production-Backup,RMS-Image-Retention | Select-Object TaskName,State
Get-ChildItem D:\RMS-Backups\Production -Directory
~~~

Expect rms-db and rms-api healthy, rms-client running, Healthy, HTTP 200,
two enabled tasks and a backup folder. Open the newest backup directory and
check for database.dump, uploads.tar.gz, images.txt and rms-backup.json.

- Open http://localhost:8080 and sign in as admin. Configure restaurant
  settings and individual employee accounts.
- Verify the cashier, kitchen and hall devices using http://SERVER-LAN-IP:8080.
  Reserve the server address in the router. If required, allow inbound TCP 8080
  only from the trusted restaurant subnet on the Private firewall profile.
  The installer leaves firewall and router rules unchanged.
- Check D:\RMS-Backups\Production and D:\RMS-Logs\Production. Live database and
  upload volumes are in Docker Desktop storage. Backups on D alone cannot cover
  loss of the PC. Keep an encrypted off-device copy and rehearse isolated recovery.
- Verify RMS-Production-Backup at 02:00 with 15-minute catch-up checks and
  RMS-Image-Retention at 03:00 local time. See [nightly backups](nightly-backups.md).
  Five nightly backups and three pre-release backups are retained. Image cleanup
  protects the current and previous versions. No Staging updater is installed.
- Reboot, sign in, then test LAN use without internet. Recheck the first scheduled
  backup the next morning. A signed-out account cannot run these interactive tasks.

## 5. Test restart and offline operation before using a real restaurant

1. Create a test product with an image and a test order. Record their names and
   order number. Test the cashier, kitchen and hall from another device on the
   same Wi-Fi. Use ipconfig to find the server's Wi-Fi or Ethernet IPv4 address.
   For example, open http://192.168.1.50:8080 if that is the server's address.
2. Leave the three containers running. Restart Windows normally. Do not stop
   containers, quit Docker first or pull the power plug.
3. Sign in to the same account. Do not launch Docker or the installer manually.
   Wait for Docker Desktop to finish starting and repeat step 4. Record the time
   until another device can open the site. Refresh any screens that did not
   reconnect. Verify the test order, product and uploaded image are still there.
4. On a test network, keep the router and local Wi-Fi running while disconnecting
   internet access. Repeat the restart test. Reconnect internet after testing.
   Avoid disrupting anyone else's network.
5. Leave the server awake overnight. Check both tasks the next day.

~~~powershell
Get-ScheduledTask -TaskName RMS-Production-Backup,RMS-Image-Retention |
    Get-ScheduledTaskInfo | Select-Object TaskName,LastRunTime,LastTaskResult,NextRunTime
~~~

Check the run times, result 0 and a verified backup for the expected date.
Before a real installation, rehearse an isolated restore. Use the original ZIP
on the next PC and choose a different admin password. Never clone the test PC.

## 6. Troubleshooting

| Symptom | Next action |
|---|---|
| Docker cannot connect | Sign in to the installing account. Start Docker Desktop, wait for Linux containers and retry docker version. Check WSL and virtualization if the engine fails. |
| Registry denied or pull failed | Check internet, clock, DNS and access to both GHCR packages and Docker Hub. A public repository can have private packages. Never paste a token into chat or the installer. |
| Existing data, tasks or port conflict | Stop and identify the owner. An existing server needs an update or repair. Do not remove other software or Docker resources. |
| Migration, login, backup or scheduler failure | Preserve the installation. Run the diagnostics below. Keep the server out of service until the failed step has been repaired and verified. |
| Only other devices fail | Check local HTTP 200 first, then server IPv4, router isolation and inbound firewall scope. Do not disable the firewall. |
| Data appears missing | Stop taking orders. Check the server address and volume names, preserve backups and inspect an isolated recovery before changing live data. |

Read-only diagnostics after a partial install or failed restart

~~~powershell
docker ps -a --filter name=rms-
docker volume ls --filter name=restaurantmanagementsystem
docker logs --tail 40 rms-db
docker logs --tail 40 rms-api
docker logs --tail 40 rms-client
Get-ChildItem D:\RMS-Logs\Production -ErrorAction SilentlyContinue
Get-ScheduledTask -TaskName RMS-* | Select-Object TaskName,State
~~~

Missing containers are possible during incomplete setup. Review logs locally.
Share only the failing step, exit code and redacted error. Never share .env,
passwords, tokens, customer records or complete Docker inspection output.

If a previously working server has manually stopped containers, first verify
that both original volumes and all three containers still exist. Start only
the stopped containers below, in order. Wait for each health check to succeed
before continuing. If any container is missing, unhealthy or repeatedly
restarting, stop and diagnose instead of recreating it.

~~~powershell
docker start rms-db
docker inspect --format '{{.State.Health.Status}}' rms-db
docker start rms-api
docker inspect --format '{{.State.Health.Status}}' rms-api
docker start rms-client
~~~

Repeat step 4. For a failed later upgrade, preview the prior version with
the rollback command below. Fresh installs have no rollback target. Never use
Docker factory reset, volume pruning or Compose down with volumes as a repair.

## 7. Maintenance

From D:\RMS preview a newer tested release using the approved release.json
downloaded from the same release page. Verify its SHA-256 before use.
Replace X.Y.Z with the release version without the leading v.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update.ps1 -Version X.Y.Z -ReleaseFile D:\release.json
~~~

Add -Apply during closed hours after reviewing the preview. Keep matching migration
files for recovery checks after schema changes. Preview rollback with
.\scripts\rollback.ps1 -Environment Production. The tasks verify the installed
files before running. Editing the pinned kit pauses maintenance until reviewed
tasks are registered again.

If setup stops, keep the directories and volumes. Check Docker Desktop, the
reported step, docker ps -a and Get-ScheduledTask -TaskName RMS-*.
Before installation files exist, fix the cause and repeat the command.
After partial installation, inspect the running services and backup records
before completing any missing steps. Do not clear volumes or rerun the fresh
installer against existing data. A failed backup or task registration is not a
successful installation.

## Replace a failed server from a Production backup

Use **Restore from backup** on a clean replacement PC. Keep the old server off
the restaurant network during cutover. Never use repair, removal or a Docker
reset to prepare a PC containing restaurant data.

1. Locate a trusted timestamped folder with database.dump, uploads.tar.gz,
   images.txt and rms-backup.json. Keep a second untouched copy. The receipt
   checks for damage. Anyone able to replace all four files could forge it.
   A PostgreSQL dump can contain executable SQL. Reject untrusted media.
2. Install Docker Desktop for Linux containers and verify the latest signed
   RMS-Setup.exe as described above. Internet is required. Leave enough space
   on Windows and Docker storage for expanded data and a new backup.
3. Choose **Restore from backup** and select rms-backup.json. Check the
   timestamp and restaurant source. Select the local destination. Do not
   rename the timestamped directory or place it inside a reserved RMS path.
4. Choose **Check this PC**, review the maintenance and sign-in choices,
   then **Restore**. Keep power, network and media connected. Setup refuses
   existing RMS installations and resources. It verifies the receipt, file
   hashes and Production metadata, creates new local secrets and restores
   into empty volumes. Only a recognized migration history prefix can be
   upgraded to the signed release. The original accounts are preserved.
5. Check the initial local backup and Manager health. Sign in with the
   existing Admin credentials. Compare orders, totals, employees, settings
   and images with the source. Sessions must sign in again. Reconnect
   printers and devices, review firewall access, configure USB copies again
   and test sign-in after reboot before accepting orders.

If a step fails, preserve the source, local folders, logs and Docker resources.
Stop and review the failed step. Resume only covers the existing post-install
checks when services and accounts already work. It cannot resume an interrupted
database import. Application rollback does not undo a database restore.
The isolated restore script remains a separate read-only rehearsal for the
source backup. It never promotes a sandbox to the live restaurant.
