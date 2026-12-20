# Manual application rollback

Run from the repository root on the restaurant PC during a maintenance window.
Stop taking orders and check that the older application can read data written by
the newer version. Equal EF migration IDs alone cannot prove compatibility.

Preview the recorded previous release first. Substitute Staging for Production
to rehearse on the laptop.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\rollback.ps1 -Environment Production
```

Only proceed after reviewing the preview and confirming the maintenance window.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\rollback.ps1 -Environment Production -Apply
```

Confirm the interactive prompt. The command backs up the database and uploads,
switches the API and client to the recorded local images, checks health and
migration history, then saves the version. Expect brief downtime. It never
restores the database, runs migrations or replaces uploads. Check login, orders,
payments and product images before reopening.

Both image pairs must still exist and match the recorded IDs. The migration
history must match before and after deployment and at rollback time. Older
receipts lack this evidence. Each environment needs a successful managed release
with these scripts before its first rollback. An optional -Version X.Y.Z asserts
the expected previous version. It cannot select an arbitrary release.

Review D:\RMS-Logs\<environment> for release and rollback JSON records. On failure,
preserve the backup and logs. If pending.json (Staging) or pending-release.json
(Production) remains, compare running image IDs, configured version and migration
history with the receipts before further changes. Do not delete the marker or
blindly retry. Staging skips the rejected commit and allocates a fresh version
for the next eligible commit. Use a fresh version for the next Production release.

After merging changes to pinned deployment and backup scripts, review the diff
and refresh the registered tasks before relying on automatic updates.
