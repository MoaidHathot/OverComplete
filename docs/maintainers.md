# Building and publishing

Run these commands in a fresh PowerShell 7.4+ session with PSResourceGet supporting `Compress-PSResource`:

```powershell
$api = ./tools/host-api.ps1
./build.ps1 -Pack -OverShellDir $api
pwsh -NoProfile -File tests/package.ps1
```

This downloads and checksum-verifies the pinned OverShell 0.18 release for compile-time references. Without `-OverShellDir`, `./build.ps1` builds only the standalone module. Release ZIPs, PSResourceGet `.nupkg` and checksums go to `artifacts/release`. Use a clean checkout when producing packages. Test the native presenter against the released host as described in [the extension guide](overshell.md).

Run `./tools/update-index.ps1` to refresh the bundled Figxit index before a release. Review and commit the resulting tool names and immutable revision. Existing installs only download definitions selected in setup.

## Publishing

The Website workflow deploys `site/` with GitHub Pages set to GitHub Actions. To regenerate the gallery, run `python tools/render_gallery.py --studio` followed by `python tools/site_assets.py --record` on Windows with the documented test dependencies, Pillow, ImageMagick, FFmpeg and Cascadia Mono installed. The recordings replay actual ConPTY output from the isolated sample sessions. `python tests/website.py` checks both layouts and every gallery image with Playwright and Chrome.

For a release, update `Directory.Build.props`, `module/OverComplete.psd1`, release notes and download links together. Push the matching `v` tag only after Checks passes. The release workflow runs Checks, rebuilds and verifies the packages, generates GitHub provenance attestations and creates a GitHub release. The prerelease suffix is mandatory for unsigned builds. To verify a downloaded asset, use `gh attestation verify <file> --repo MoaidHathot/OverComplete`.

For Authenticode, configure the GitHub `release` environment with an Azure Artifact Signing profile, GitHub OIDC federation, the `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_SIGNING_ENDPOINT`, `AZURE_SIGNING_ACCOUNT`, `AZURE_SIGNING_PROFILE` secrets and set `OVERCOMPLETE_SIGN=true`. The workflow checks signatures before packaging. Stable releases require signing. PowerShell Gallery publication additionally requires the `PSGALLERY_API_KEY` secret and `OVERCOMPLETE_GALLERY=true`. The workflow accepts neither a user-provided repository URL nor a custom signing command.
