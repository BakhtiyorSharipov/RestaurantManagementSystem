# Shared operations core (Phase 8.1)

The .NET 10 operations library is shared by Manager and Agent. Existing scheduled task definitions are unchanged.

## Phase 8.4 scheduled jobs

Windows Setup uses Task Scheduler COM with create-only registration under the current interactive account. Resume checks both names before adding selected missing tasks. An unexpected action, account, working directory or busy task stops recovery. The backup trigger starts at 02:00 local time and checks every 15 minutes for one day. The retention trigger starts at 03:00 with three retries 15 minutes apart. Both allow battery operation and ignore overlapping runs.

Scheduled Agent commands run independently of the sign-in monitor. Each action carries the digest of the signed installation kit with the selected drive substitution. Keep RestaurantSchedule and Get-KitFiles in sync when changing the archive. The Agent checks its local integrity marker, pending release state and kit digest before handing off to the existing backup or retention script. Scripts still own the maintenance locks, backup receipts and retention reports. The standalone ZIP installer keeps its PowerShell registration path. Setup removal still unregisters tasks within its existing post-backup removal sequence.

CI and Setup limit transient image download failures to three attempts with 5 and 10 second delays. CI can repeat a local image build on a BuildKit registry transport failure. Publishing, database migrations, seeding and service startup are outside these retry loops. Run the shell fixture with bash tests/docker-download.sh.

## Integration contract

- Construct a Restaurant from an explicit deployment and the configured numeric version. Keep the project, image, volume, port and mutex mappings aligned with both Compose files and scripts/environment.ps1.
- Supply DesktopProbes with the absolute docker.exe path resolved by the host from Docker Desktop. It targets the local Windows Docker Desktop Linux pipe. Missing CLI, engine failure and unsupported platform are distinct outcomes. Never pass raw inspect output to a logger.
- Use DockerHealth.CheckAsync for a point-in-time snapshot. Default to one attempt for refresh. Startup can request up to ten engine attempts with capped backoff and a caller cancellation token. This check never launches Docker or restarts services. Database and API readiness come from container health checks. Frontend readiness requires HTTP 200 on the selected loopback port without redirects.
- Consume Diagnostic events for structured reporting. The host owns display, log persistence and retention. Keep per-service error codes visible even when the other services are healthy.
- Installation.CheckAsync compares a file with a digest supplied by the caller. Establish trust through signed release verification first. A missing file and a modified file require separate repair decisions. Recheck before use because filesystem state can change.
- MaintenanceGate.RunAsync holds the existing deployment mutex across awaited work. Do not nest it around scripts that acquire the same mutex. Inside the gate recheck the configured version, pending release marker, container IDs and operation-specific preconditions before any future mutation. Busy and interrupted operations require a fresh inspection.

## Verification

Run `dotnet test RestaurantManagementSystem.sln -c Release`. OperationsCoreTests uses synthetic Docker responses, a unique test mutex and a temporary file. No live Docker daemon, restaurant data, scheduler or network connection is required for these tests.

The Manager uses ServiceControl under MaintenanceGate for confirmed recovery and restart.
It checks the Compose working directory and pins container IDs before changes.
Only restart and start are supported. Manager uses the existing backup and deployment
scripts through KitMaintenance until those workflows migrate. The deployer owns
the rollback mutex and confirmation. Scheduled jobs retain their existing launchers.
See [Manager repair](manager.md#recover-an-installed-restaurant) for upgrades.
