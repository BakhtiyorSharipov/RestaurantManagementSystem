# Local Docker image retention

The optional RMS-Image-Retention Windows task runs daily at 03:00 local time
while the Docker Desktop user is signed in. It requests a missed run when
available and three scheduler retries 15 minutes apart. Temporary Docker
or maintenance failures also retry inside the task after 30, 90 and 180
seconds. Each pass releases both locks before waiting, then checks fresh
inventory and receipts. Manual previews never sleep or write reports.

After the Staging updater or a receipt-based Production deployment records
a verified release and releases its lock, it requests the existing v2
scheduled task. The registered scope applies to each run. On a laptop using
Both, either release requests a check of both environments. Disabled, busy,
wrong-folder and out-of-scope tasks are skipped. A failed cleanup
cannot roll back a successful deployment. Preview, rollback and no-op checks
do not request cleanup. Fresh Windows setups only register the image task
when image retention was selected.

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
  Unrecorded gaps, newer candidates and custom aliases such as latest,
  migration-test, backup and rollback are preserved.
- Skip image IDs used by any running or stopped container. Before each
  removal, check the reference and usage again. There is no force or prune.
- A digest-only local GHCR reference must match an expired release receipt
  and have no remaining tagged use. This never removes packages from GitHub.
  Multiple references can share one image, and cached layers may still use disk.
- Keep backup files, release receipts, volumes, containers and build cache.
  The separate backup retention task has its own policy.

## Status and control

Scheduled runs save image-retention-status.json in each selected environment's
log folder. Counts are local references removed across the run, not unique
images or recovered disk bytes. Pause the task in Manager or Staging Manager to
prevent future starts. Let an active run finish before changing Docker tags
manually. Preview again after a failure, because earlier removals may already
have completed.
