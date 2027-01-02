# Clickra CI/CD Release Pipeline Guide

> **Document role**: this file describes the release pipeline that is implemented by
> `.github/workflows/release.yml` and `scripts/build_msix.ps1`. It is not the authority
> for deciding *when* a release may start, which version to choose, or whether a Store
> publication gate has cleared.

## 1. Current automated Store artifact and GitHub Release state

The current release workflow builds one Store shipping artifact:

| Artifact | Contents | Release target |
|---|---|---|
| `Clickra.msix` | NativeAOT `ClickraLauncher.exe`, `Clickra.Desktop.exe`, `ClickraShell.dll`, CLI, resources, and package assets | Microsoft Store |

`scripts/build_msix.ps1` publishes the Desktop UI, CLI, Shell, and Launcher as NativeAOT binaries and
assembles them with `packaging/msix/AppxManifest.xml`. The tag workflow uploads this
Store-identity MSIX as an internal workflow artifact for the independent `store-publish` job, and
`.github/workflows/store-release-enrichment.yml` later reconciles the published package onto the
GitHub Release as `Clickra-store.msix`.

GitHub direct-download packaging support remains available through the provider-neutral
`scripts/build_github_msix.ps1` and `scripts/verify_msix_signature.ps1` helpers, but direct
unsigned/self-signed MSIX publication is disabled until a production signing path is integrated.

The historical dual-track optional-package proposal has been retired and archived in
`docs/development/archive/store_optional_fluent_plan.md`.

## 2. Trigger behavior

`release.yml` supports two trigger modes with intentionally different effects:

1. **Tag push (`v*`)** — real release.
   - Builds and validates `Clickra.msix`.
   - Uploads the MSIX as a workflow artifact.
   - Creates the GitHub Release with release notes only; no direct MSIX asset is attached while production direct signing is not integrated.
   - Publishes the Store-identity workflow artifact to Microsoft Store through `scripts/publish_store.py`.
2. **Manual `workflow_dispatch`** — package validation only.
   - Builds and uploads the MSIX workflow artifact.
   - Does **not** create a GitHub Release.
   - Does **not** submit anything to Microsoft Store.

The workflow's `Detect Release Trigger` step is the single implementation switch for this
behavior. Do not infer a Store submission from a successful manual dispatch run.

## 3. GitHub Release notes

For a tag-triggered release, the workflow extracts the `What's new in this version` section from
`docs/store/StoreListing_EN.md` as the GitHub Release notes (shared with the English Microsoft
Store release notes). Because any PR that modifies release paths bumps the version and triggers
this workflow on merge, `StoreListing_*.md`, `CHANGELOG.md`, and PR bodies should summarize the
changes cleanly in public-facing language without guaranteeing unchanged scope.

Until the planned SignPath Foundation direct-signing integration is complete, GitHub Release
is metadata/release-history only and must not imply that a direct-download MSIX is available.

## 4. Microsoft Store submission

The `store-publish` job runs only for a tag-triggered release. It:

1. Downloads the already-built `Clickra.msix` artifact.
2. Creates `scripts/local_store_config.json` from repository secrets.
3. Runs `python scripts/publish_store.py`.

A successful workflow means the submission step completed; it does **not** prove that the
Store later reached `Published`. Publication/certification state must be verified separately
before any later release boundary that requires a `Published + no pending submission` gate.

### Automatic Store package reconciliation

The separate `.github/workflows/store-release-enrichment.yml` workflow reconciles the
Microsoft Store-signed package back to the matching GitHub Release. It has two trigger modes:

1. **Scheduled check (hourly, at minute 17)**
   - Selects only the latest non-draft, non-prerelease GitHub Release.
   - Does nothing if `Clickra-store.msix` is already attached.
   - Uses the Partner Center submission API in read-only mode to confirm that the current
     `lastPublishedApplicationSubmission` has status `Published` and that its non-deleted
     package-version set is exactly the target release version.
   - Only after that gate passes does it acquire the same version from Microsoft Store
     catalog/FE3, run the existing identity/version/hash/signature verification, and attach
     `Clickra-store.msix` idempotently.
2. **Manual `workflow_dispatch` fallback**
   - Accepts an explicit four-part release tag.
   - Runs the existing reconciliation path directly for operator-requested retries or
     qualification.

The scheduled path deliberately does not scan older releases. FE3 testing demonstrated that
once a newer Store version becomes current, older Clickra package versions may no longer be
enumerated, so N-1/N-2 backfill is not considered reliable.

## 5. Publishing the .NET tool

A tag-triggered release publishes the .NET tool to GitHub Packages after the asset check. Then it calls
`.github/workflows/publish-dotnet-tool.yml`, which publishes the same version to nuget.org. When one of
these did not work, do not run the release again: that would submit to Microsoft Store a second time.
Run `publish-dotnet-tool.yml` by hand instead.

- By hand, it takes an existing four-part release tag (`workflow_dispatch`).
- It builds the package from that tag, so later changes on `main` are not included.
- A version that is already listed is left alone, so running it twice changes nothing.
- It fails unless GitHub Packages lists the version, and unless the tool can be installed from nuget.org
  without an account. NuGet drops a last part of 0, so `v4.2.1.0` is listed as `4.2.1`.
- It cannot change the GitHub Release and has no Store secrets.

### What is in the package

`scripts/pack_dotnet_tool.sh` packs two builds, and `dotnet tool install` picks the right one:

- `tools/net8.0/win-x64` is the Windows build, which draws PDF pages and reads HEIC with Windows.
- `tools/net8.0/any` is for Linux x64 and Apple Silicon. On other computers it starts, but PDF
  pages cannot be drawn.

CI installs the package on Windows, Linux and macOS with `scripts/test_dotnet_tool.sh`.

### nuget.org

- No key is stored. nuget.org trusts this repository and the file name `publish-dotnet-tool.yml`
  (Trusted Publishing) and gives the run a key that is valid for one hour. Renaming the file, the
  repository or its owner needs a new policy at nuget.org first.
- A new policy must publish once within 7 days, or the owner has to activate it again at nuget.org.
- A version at nuget.org can be hidden from search but never deleted, and its number can never be used
  again. Tags up to `v4.8.1.0` cannot be published this way: they name the wrong license and lack
  `scripts/pack_dotnet_tool.sh`, so the run stops before it publishes anything.
- The package page shows `src/Clickra.CLI/PACKAGE.md`, not the README of the repository.

## 6. Source-of-truth boundaries

- **Pipeline implementation**: `.github/workflows/release.yml`,
  `.github/workflows/store-release-enrichment.yml`,
  `.github/workflows/publish-dotnet-tool.yml`, `scripts/build_msix.ps1`,
  `scripts/check_store_release_published.py`, `scripts/enrich_store_release.py`.
- **Version format and synchronized version surfaces**: `release_guideline.md`.
- **Archived optional-package proposal**: `docs/development/archive/store_optional_fluent_plan.md`.
- **Historical release observations** are evidence only; they do not replace a fresh check of
  the current GitHub workflow, remote repository, or Partner Center state.
