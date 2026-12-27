# Shared operations core (Phase 8.1)

The .NET 10 library in `src/RestaurantManagementSystem.Operations.Core` is referenced only by Manager tests during Phase 8.1. Existing installers, Managers, release packages and scheduled tasks retain their current behavior. No migration or scheduler registration is required.

## Integration contract

- Construct a Restaurant from an explicit deployment and the configured numeric version. Keep the project, image, volume, port and mutex mappings aligned with both Compose files and scripts/environment.ps1.
- Supply DesktopProbes with the absolute docker.exe path resolved by the host from Docker Desktop. It targets the local Windows Docker Desktop Linux pipe. Missing CLI, engine failure and unsupported platform are distinct outcomes. Never pass raw inspect output to a logger.
- Use DockerHealth.CheckAsync for a point-in-time snapshot. Default to one attempt for refresh. Startup can request up to ten engine attempts with capped backoff and a caller cancellation token. This check never launches Docker or restarts services. Database and API readiness come from container health checks. Frontend readiness requires HTTP 200 on the selected loopback port without redirects.
- Consume Diagnostic events for structured reporting. The host owns display, log persistence and retention. Keep per-service error codes visible even when the other services are healthy.
- Installation.CheckAsync compares a file with a digest supplied by the caller. Establish trust through signed release verification first. A missing file and a modified file require separate repair decisions. Recheck before use because filesystem state can change.
- MaintenanceGate.RunAsync holds the existing deployment mutex across awaited work. Do not nest it around scripts that acquire the same mutex. Inside the gate recheck the configured version, pending release marker, container IDs and operation-specific preconditions before any future mutation. Busy and interrupted operations require a fresh inspection.

## Verification

Run `dotnet test RestaurantManagementSystem.sln -c Release`. OperationsCoreTests uses synthetic Docker responses, a unique test mutex and a temporary file. No live Docker daemon, restaurant data, scheduler or network connection is required for these tests.

Phase 8.2 will connect the Manager to the library. Keep the existing verification and packaging requirements until the replacement is complete and upgrade tests cover existing installations.
