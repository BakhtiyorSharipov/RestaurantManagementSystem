# Windows script dependencies

New Agent jobs and migrated developer schedules run in C# through the Docker CLI. See [Windows pilot checks](windows-native-pilot.md) before switching any tasks. The repository also supports scheduled jobs, older installed kits and release packaging. Files below are in `scripts/` unless otherwise noted. Groups overlap where several entry points share a dependency.

| Consumer | Files still required | Migration boundary |
| --- | --- | --- |
| Scheduled Staging deployment | `install-staging-task.ps1`, `update-staging.ps1`, `environment.ps1`, `deploy.ps1`, `backup.ps1`, `image-policy.ps1` | Legacy tasks still invoke this launcher. The native runner uses the same release checks as manual Staging deployment. |
| Scheduled backups and retention | `install-nightly-backup.ps1`, `nightly-backup.ps1`, `backup-policy.ps1`, `staging-retention.ps1` | Preserve the current account, enabled state, missed runs, backup markers and retention rules. |
| Image retention | `install-image-retention.ps1`, `image-retention.ps1`, `image-policy.ps1` | Legacy jobs use these scripts. The native Agent and migrated tasks only remove eligible version tags. Registry digest references can remain and retain disk space. |
| Legacy portable kit and recovery commands | `windows-kit.ps1`, `install-restaurant.ps1`, `restaurant-tasks.ps1`, `restore.ps1`, `update.ps1`, `rollback.ps1`, `rollback-policy.ps1` and shared scripts above | Check the kit allowlist, installed file pins and compatibility with earlier releases together. |
| Build and promotion tooling | `docker-download.sh` | CI and the Production workflow use `src/RestaurantManagementSystem.Release` (`rms-release production`, `export-kit`, `build-setup`). Staging Manager prepares the RMS-STAGING line. New native-v2 archives include Compose, two guides, the release manifest, format marker and listed migrations. They ship no PowerShell scripts. Existing installations still verify their original signed inventory. `production-release.ps1` remains only for the legacy `deploy.ps1` and `update.ps1`. |
| LAN firewall | None | Manager uses Windows network providers and Firewall COM. Only confirmed writes request elevation. |

The PowerShell and shell fixtures under `tests/` exercise those paths in CI. Native Staging maintenance scenarios are in `StageLifecycleTests.cs` and `NativeMaintenanceTests.cs`. Release promotion and kit packaging are in `ReleasePromotionTests.cs`.

For a scheduler migration, first exercise a native runner with disposable fixtures and compare results against the existing job. Switch one job at a time only after reviewing the registered definition and preserving a rollback path. Removing or editing pinned scripts before the switch can prevent existing jobs from running.
