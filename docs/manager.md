# Restaurant System Manager preview

This first Windows x64 preview checks releases on demand. It cannot install
software, run PowerShell or Docker, change a configuration, or restart a service.
The restaurant runs independently of this window.

## Run

After a successful master CI run, download the **RMS-Manager-Preview** artifact
from GitHub Actions. Extract the entire folder and open
RestaurantManagementSystem.Manager.exe. Keep the accompanying files. This
self-contained preview is a developer build, separate from the restaurant
installation kit. It is not an Authenticode-signed installer.

The default configuration is D:\RMS\.env. The Manager reads only the configured
RMS_VERSION value for display. It does not report live container health.
Missing or ambiguous versions appear as Unknown. On the development laptop,
run from the repository root to select its Production configuration explicitly.

~~~powershell
dotnet run --project src/RestaurantManagementSystem.Manager -- --checkout
~~~

Or run the extracted preview executable with --checkout from the repository
root. No environment file contents are uploaded. Closing the window cancels
a pending check and leaves services running.

## Check a release

Click **Check for updates**. An internet connection is needed for GitHub and
Sigstore trust material. A failed check leaves the local version visible.
The preview uses anonymous requests to this public repository. A private
repository will require a dedicated distribution strategy.

- **Unsigned** is expected for v1.0.10. Do not use it as a signed update.
- **Verified** means the signed checksums and release metadata passed, including
  version, image repository, digest format, source commit and migration list.
  The Manager compares the signed ZIP hash with the digest reported by GitHub.
  It does not download the ZIP or inspect Docker images. Always verify actual
  downloaded files before using them.
- **Older** blocks a downgrade. It does not change the installed version.
- **Blocked** means verification failed. Stop and inspect the release workflow.
  No fallback to an unsigned release is allowed.
- **Offline**, **Unavailable** or **Limited** indicate a connectivity, access
  or rate limit problem. Retry later. No release is cached as trusted.

## Signing and first promotion

The merged Production workflow uses GitHub OIDC and Cosign to sign the exact
checksums.txt bytes. The bundle includes the signing certificate and transparency
evidence. The Manager requires the GitHub issuer and the exact production.yml
workflow identity on refs/heads/production. The workflow verifies that same
identity before publishing. No long-lived signing key or token belongs on a PC.

After merging into master, test Staging, then follow
[Production promotion](production-releases.md). Check that the next published
release includes checksums.sigstore.json. Confirm that the Manager shows the
expected verified version before using any release asset. Neither the master
build nor a draft PR can exercise the Production signing identity.

For manual verification on a trusted maintenance computer with Cosign 3,
download all four assets from the same stable release into a new directory.
Run these commands there. Never copy release assets over a live installation.

~~~powershell
cosign verify-blob --bundle checksums.sigstore.json --certificate-identity "https://github.com/BakhtiyorSharipov/RestaurantManagementSystem/.github/workflows/production.yml@refs/heads/production" --certificate-oidc-issuer https://token.actions.githubusercontent.com checksums.txt
if ($LASTEXITCODE) { throw 'Signature verification failed.' }
foreach ($name in 'release.json','RMS-Windows.zip') {
    $hash = (Get-FileHash -LiteralPath $name -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
    if ((Get-Content -LiteralPath checksums.txt) -cnotcontains "$hash  $name") { throw "Mismatch for $name" }
}
~~~

The legacy PowerShell installer and updater still rely on manual verification.
No release asset is automatically applied. Protect the production branch and
review changes to its workflow before merging.

## Tests

Run dotnet test tests/RestaurantManagementSystem.Manager.Tests. Unit tests use
a fake network and controlled signature responses plus rejection of a malformed
bundle by the real verifier. Production signing requires a real merged promotion.
