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

## Controls and troubleshooting

The only writable setting is Enabled on the existing RMS-Staging-Update, RMS-Production-Backup and RMS-Image-Retention tasks on this computer. The tool never registers tasks or updates approved hashes. No direct deploy, service restart or cleanup commands are provided.

An unavailable row means the task is missing, inaccessible or fails ownership or launcher checks. Verify the selected checkout, signed-in user and installed task version. Group controls require all three tasks. Changed or missing pinned files permit pausing but block re-enabling that task. Review changes on master before using the corresponding repository task installer to refresh approvals.

If a batch fails, the tool attempts to restore the previous flags. Inspect every row after refresh. If necessary check the same three names in Windows Task Scheduler. To print a read-only snapshot from the repository, run the following.

```powershell
dotnet run --project src/RestaurantManagementSystem.StagingManager -- --status "$PWD"
```
