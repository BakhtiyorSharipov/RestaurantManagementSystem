# Publish a tested restaurant release

The default branch is master. CI tests PRs into master and publishes the API
and client to GHCR only after a successful master push. Publishing a GitHub
Release is a separate step. It never connects to a restaurant or runs a live
Production deployment.

## One-time setup

Create production at the approved master revision immediately before the pipeline
PR. Push that baseline before merging the pipeline PR so the first promotion
has a real diff. The branch starts with no GitHub Release. Keep master as default.

Configure these repository settings. The workflow file alone cannot enforce
them, because a release PR supplies its own copy of the workflow:

- A branch rule for production requiring a PR, successful **verify** and
  **setup** checks from the Production release workflow, and no force pushes
  or deletions. Do not require a branch to be up to date if that would merge
  production back into master. Use merge commits and keep master after merging.
- A branch rule for master requiring the CI checks (**backend**, **frontend**,
  **staging-config**, **staging-updater**, **images**) before merging.
- An environment named **production** (Settings → Environments) with a
  required reviewer and a deployment branch rule allowing only production.
  The publish job waits there for approval before it signs anything.

Enable each check in its rule once it has run. Direct pushes do not publish.

GitHub Actions needs read access to both GHCR packages and permission for the
publish job to write repository contents. The workflow uses the built-in token.
No personal token, .env, database, uploads or local backup paths belong in a PR.

## Promote a version

1. Merge the feature PR into master. Wait for its push CI run to finish.
2. Wait for Staging to deploy the commit. If scheduled Staging deployment is
   paused, use **Deploy now** in [Staging Manager](staging-manager.md).
3. Test login, orders, payment, kitchen and hall views, uploads and backups.
   Check the migration plan, especially when skipping earlier versions.
4. In Staging Manager open **Releases** and click **Prepare Production release**.
   It is enabled only when Staging runs the latest passing master. The check is
   read-only: it compares the running containers, image IDs and revision labels
   with the release receipt, the deployed checkout's EF migrations and the
   frontend, then copies the RMS-STAGING line to the clipboard.

5. Choose to open the link. It pre-fills a master to production PR with the
   tested version, master SHA and API/client digests. If GitHub drops the body,
   paste only the single RMS-STAGING line. Keep the line intact on its own,
   with no Markdown bullets or indentation. Add release notes separately.
   Never paste the full local receipt. Review the version and both digests.
6. Wait for **verify** and **setup** and merge the PR using **Create a merge commit**.
   **verify** checks the Staging images and prepares the kit on Linux. **setup**
   builds and checks RMS-Setup.exe on Windows from that exact kit.
   If master advances, retest that revision and regenerate the line. The PR
   line is the operator's attestation of Staging testing. GitHub cannot
   independently observe a private restaurant network.
7. The workflow verifies the release again on merge. It checks master CI,
   the merged file tree, GHCR commit tags, platform, labels, and image digests.
   It reuses the exact images. It checks that the Staging number is greater
   than 1.0.7 and any existing numeric vX.Y.Z tag. Gaps are allowed. Never
   recycle a number or remove the GHCR images used by an approved release.
8. Check [Releases](https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/releases).
   Approve the waiting **production** deployment first. The release tag points
   to the production merge and release.json identifies the tested master commit.
   The assets are RMS-Setup.exe and RMS-Setup.exe.sigstore.json for installing,
   repairing and updating Manager, RMS-Windows.zip (the kit inside Setup),
   release.json for updates, checksums.txt for the kit, and checksums.sigstore.json
   for the publisher signature. The publish job signs the checksum file using
   GitHub OIDC and verifies the exact Production workflow identity before publishing.
   A signing error blocks publication. Never disable verification to retry.
   See [Manager verification](manager.md) and [Windows installation](windows-install.md).
   The legacy release v1.0.10 has no signature.

If publication fails, inspect the run and any existing draft or tag first.
Retry a transient failure while the merge is still the production tip and
the artifacts are available. A full rerun rebuilds the kit from the same
commit. An existing published version must never be overwritten. Fix code
through master and promote a newer tested version if necessary.

## Update a restaurant PC

Use Manager **Software updates** on the restaurant PC during closed hours. See
[Update an existing site](manager.md#update-an-existing-site). Installations
from before the native kit (1.0.20-1.0.26) are not supported: back them up,
remove them and install fresh. Check the release receipt in
D:\RMS-Logs\Production, API health, login, menu images and the cashier,
kitchen and hall screens before reopening.

## If anything fails

- Before migration, fix the reported issue and preview again. Pulled layers
  and matching tags can be reused. Conflicting tags are never overwritten.
- From migration onward, D:\RMS-Logs\Production\pending-release.json records
  the old version, candidate, digests and backup path. A remaining marker
  blocks another Production deployment, even after an application rollback.
  Use Manager **Resolve interrupted update**: it finishes the update when the
  database was already migrated, and otherwise restores the previous applications.
  See [Manager](manager.md#interrupted-update).
- Check actual containers, service health, RMS_VERSION and EF migration history.
  Automatic application rollback is conditional on unchanged migration history
  and known deployment state. Database changes are never automatically undone.
- Keep the restaurant closed if state is uncertain. Test the backup in an
  isolated recovery sandbox before deciding.
  Preserve the marker as an incident record outside its active path only after
  a responsible operator has reconciled the live state. Never blindly retry
  migrations or restore over the active database.
