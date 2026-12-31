# Local Docker image retention

The optional image retention task runs daily at 03:00 local time while the
Docker Desktop user is signed in. Restaurant PCs name it
RMS-Restaurant-Image-Retention; the developer PC names it RMS-Image-Retention.
It requests a missed run when available, and Task Scheduler restarts a failed
run up to three times, 15 minutes apart. There is no retry inside a run.
Manual previews never write reports.

On the developer PC, a successful scheduled Staging deployment also starts the
RMS-Image-Retention task once, if it is enabled and idle, so the version two
releases back is removed right away instead of at 03:00. The task's registered
scope, pin and pause state still apply. A failed cleanup cannot roll back a
successful deployment. With scope Both, each environment is checked on its own:
a Production problem is reported but does not stop the Staging cleanup.
Fresh restaurant setups only register the image task when image retention was
selected.

## Where the job runs

- Restaurant PCs: RMS-Agent runs it for Production when image retention was
  selected in Setup. Manager Overview shows the task state and latest result.
- Development PC: Staging Manager runs it (`--scheduled Images Both`). Use
  **Maintenance → Review expired tags** for a manual preview and removal.

## Selection rules

- Check the local Docker Desktop engine, deployment locks, pending markers,
  configured version, Compose project, running images, health and frontend.
- Keep the running release and the previous version recorded by its successful
  deployment. A missing current receipt preserves all images for that environment.
  If one or both previous tags are missing, preserve that environment and
  report missing rollback images. The other environment may proceed. No
  image is guessed or downloaded. A later verified update normally makes
  today's running pair the new rollback pair. Changed tracked tags, pending
  deployments and unsafe identity checks still block the run.
- Select older numeric API and client tags in the exact RMS repositories.
  Before receipt tracking began, only complete older version pairs qualify.
  A newer release that was rolled back (it has a rollback receipt) is also
  selected, because it can never be a rollback target. Unrecorded gaps, other
  newer candidates and custom aliases such as latest, migration-test, backup
  and rollback are preserved.
- Skip image IDs used by any running or stopped container. Before each
  removal, check the reference and usage again. There is no force or prune.
- Each deployment pulls `ghcr.io/bakhtiyorsharipov/rms-{api,client}@sha256`
  and then tags it. When an expired tag is removed, its pulled copy is removed
  too once no plain tag names that image; otherwise the image would stay on disk.
  Untagged pulled copies older than two days and not used by any container are
  also removed: by Staging Manager on the developer PC and by the Agent on a
  restaurant PC. Newer ones may belong to a deployment that will retry. This
  never removes packages from GitHub.
- Keep backup files, release receipts, volumes, containers and build cache.
  The separate backup retention task has its own policy.

## Status and control

Scheduled runs save image-retention-status.json in each selected environment's
log folder. Counts are local references removed across the run, not unique
images or recovered disk bytes. Pause the task in Manager or Staging Manager to
prevent future starts. Let an active run finish before changing Docker tags
manually. Preview again after a failure, because earlier removals may already
have completed.
