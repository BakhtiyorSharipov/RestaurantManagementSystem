# Publish a tested restaurant release

The default branch is master. CI tests PRs into master and publishes the API
and client to GHCR only after a successful master push. Publishing a GitHub
Release is a separate step. It never connects to a restaurant or runs a live
Production deployment.

## One-time setup

Create production at the approved master revision immediately before the pipeline
PR. Push that baseline before merging the pipeline PR so the first promotion
has a real diff. The branch starts with no GitHub Release. Keep master as default.

Configure a GitHub branch rule for production requiring a PR, successful
**verify** status from the Production release workflow, and no force pushes
or deletions. Do not require a branch to be up to date if that would merge
production back into master. Use merge commits and keep master after merging.
Restrict who can merge releases. Enable the check in the rule once it has run.
The YAML enforces the publication gate even without this optional repository
configuration. It cannot prevent someone with write access from bypassing a PR
and changing an unprotected branch. Direct pushes do not publish.

GitHub Actions needs read access to both GHCR packages and permission for the
publish job to write repository contents. The workflow uses the built-in token.
No personal token, .env, database, uploads or local backup paths belong in a PR.

## Promote a version

1. Merge the feature PR into master. Wait for its push CI run to finish.
2. Sync the laptop to master. If scheduled Staging deployment is disabled,
   follow [Staging updates](staging-updates.md) to preview and manually deploy
   the exact commit to Staging. No scheduler refresh is required for this change.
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
6. Wait for **verify** and merge the PR using **Create a merge commit**.
   If master advances, retest that revision and regenerate the line. The PR
   line is the operator's attestation of Staging testing. GitHub cannot
   independently observe a private restaurant network.
7. The workflow verifies the release again on merge. It checks master CI,
   the merged file tree, GHCR commit tags, platform, labels, and image digests.
   It reuses the exact images. It checks that the Staging number is greater
   than 1.0.7 and any existing numeric vX.Y.Z tag. Gaps are allowed. Never
   recycle a number or remove the GHCR images used by an approved release.
8. Check [Releases](https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/releases).
   The release tag points to the production merge and release.json identifies
   the tested master commit. The assets are RMS-Windows.zip for new PCs,
   release.json for updates, checksums.txt for both, and checksums.sigstore.json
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

## Preview on an existing restaurant PC

Verify the downloaded files as described in [Manager verification](manager.md).
The existing PowerShell updater does not enforce Sigstore signatures itself.
Save the verified release.json at D:\release.json. Replace the example version
with the release number. Use the restaurant's installed scripts, existing
Production Compose file and .env. The update requires registry access.

~~~powershell
Set-Location D:\RMS
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update.ps1 -Version 1.0.9 -ReleaseFile D:\release.json
~~~

The default preview and -Apply -WhatIf are read-only. They check Production
identity, disk space, health, volumes, migration history and remote image
metadata. Both images must identify the same commit and the expected
repository. Registry access is required even with cached images.

## Apply during a closed maintenance window

Stop taking orders and confirm there is a recent recoverable backup. Run this
only after checking the preview and reviewing migration compatibility.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\update.ps1 -Version 1.0.9 -ReleaseFile D:\release.json -Apply
~~~

Review the version and answer the interactive Production confirmation. The
deployer pulls both digests, verifies the local image identities, prepares
versioned Production tags and records a mandatory pre-release backup. It runs
the migration bundle, switches the API and frontend and verifies health. It
updates only RMS_VERSION in the local Production .env after verification.
Never automate the confirmation. A live release can interrupt service.

Check the exit code, release receipt, API health, login, menu images and the
cashier, kitchen and hall screens before reopening.

~~~powershell
$LASTEXITCODE
Get-Content D:\RMS-Logs\Production\release-1.0.9.json
docker ps --filter name=rms- --format 'table {{.Names}}\t{{.Image}}\t{{.Status}}'
(Invoke-WebRequest http://localhost:8080 -UseBasicParsing).StatusCode
~~~

## If anything fails

- Before migration, fix the reported issue and preview again. Pulled layers
  and matching tags can be reused. Conflicting tags are never overwritten.
- From migration onward, D:\RMS-Logs\Production\pending-release.json records
  the old version, candidate, digests and backup path. A remaining marker
  blocks another Production deployment, even after an application rollback.
- Check actual containers, service health, RMS_VERSION and EF migration history.
  Automatic application rollback is conditional on unchanged migration history
  and known deployment state. Database changes are never automatically undone.
- Keep the restaurant closed if state is uncertain. Use restore.ps1 with the
  previous revision and backup ID to validate a separate recovery sandbox.
  Preserve the marker as an incident record outside its active path only after
  a responsible operator has reconciled the live state. Never blindly retry
  migrations or restore over the active database.
