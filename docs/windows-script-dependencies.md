# Windows script dependencies

Manual Staging Manager operations run in C# through the Docker CLI. The repository also supports scheduled jobs, older installed kits and release packaging. Files below are in `scripts/` unless otherwise noted. Groups overlap where several entry points share a dependency.

| Consumer | Files still required | Migration boundary |
| --- | --- | --- |
| Scheduled Staging deployment | `install-staging-task.ps1`, `update-staging.ps1`, `environment.ps1`, `deploy.ps1`, `backup.ps1`, `image-policy.ps1` | A native runner must preserve CI selection, receipt history, rejected commits, locking, timeouts and exit codes. |
| Scheduled backups and retention | `install-nightly-backup.ps1`, `nightly-backup.ps1`, `backup-policy.ps1`, `staging-retention.ps1` | Preserve the current account, enabled state, missed runs, backup markers and retention rules. |
| Image retention | `install-image-retention.ps1`, `image-retention.ps1`, `image-policy.ps1` | The Agent still launches the retention script. A replacement needs to protect shared images and both environments' rollback pairs. |
| Portable kit and recovery commands | `windows-kit.ps1`, `install-restaurant.ps1`, `restaurant-tasks.ps1`, `restore.ps1`, `update.ps1`, `rollback.ps1`, `rollback-policy.ps1` and shared scripts above | Check the kit allowlist, installed file pins and compatibility with earlier releases together. |
| Build and promotion tooling | `prepare-production.ps1`, `production-release.ps1`, `promotion.ps1`, `build-setup.ps1`, `docker-download.sh` | CI builds, validates and publishes artifacts. The release selection code also ships in the kit. |
| Restaurant Manager network settings | `src/RestaurantManagementSystem.Manager/lan-firewall.ps1` | Preserve private adapter selection, subnet restrictions, elevation, ownership checks and conflict handling before replacing this embedded helper. |

The PowerShell and shell fixtures under `tests/` exercise those paths in CI. Native Staging maintenance scenarios are in `StageLifecycleTests.cs` and `NativeMaintenanceTests.cs`.

For a scheduler migration, first exercise a native runner with disposable fixtures and compare results against the existing job. Switch one job at a time only after reviewing the registered definition and preserving a rollback path. Removing or editing pinned scripts before the switch can prevent existing jobs from running.
