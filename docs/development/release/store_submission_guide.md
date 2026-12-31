# Microsoft Store Submission Runbook — Single-Package Architecture

> **Status**: Active (v4.0.0.0+ unified single-package MSIX).
> Historical notes on the abandoned dual-track / optional-package proposal are archived in
> [store_optional_fluent_plan.md](../archive/store_optional_fluent_plan.md).

## 1. Current Shipping Artifact

Clickra ships as a single unified MSIX package to Microsoft Store:

| Package | Contents | Approximate Size | Runtime Dependency |
|---|---|---:|---|
| `Clickra.msix` | `ClickraLauncher.exe`, `Clickra.Desktop.exe` (NativeAOT Avalonia), `ClickraShell.dll`, CLI, resources, and package assets | ~40 MB (<= 50 MB target) | None (self-contained) |

`scripts/build_msix.ps1` builds the single Store-identity `Clickra.msix` using `packaging/msix/AppxManifest.xml`.

## 2. Automated Tag-Triggered Submission

1. Merge the release-preparation PR to `main` (versions synchronized via `scripts/bump_version.ps1`).
2. `ci.yml` (`auto-tag-release`) or an authorized release tag `vX.Y.Z.0` triggers `.github/workflows/release.yml`.
3. `release.yml` builds `Clickra.msix`, creates the GitHub Release, and calls `scripts/publish_store.py` to submit `Clickra.msix` to Partner Center.
4. `.github/workflows/store-release-enrichment.yml` reconciles the published Store package back onto the GitHub Release as `Clickra-store.msix`.

## 3. Partner Center Submission & Verification Notes

- **Identity**: `g1014308.Clickra`, Publisher `CN=CBF59877-21AD-4BC4-8F91-FE8DA520A138`, Version `X.Y.Z.0` (4th segment must always be `0`).
- **CommitStarted vs Certification**: `POST .../commit` returning `202 Accepted` (`CommitStarted`) is asynchronous. A submission is only formally in review once its status reaches `Certification`.
- **Listing checks**: Keep <= 7 keywords per listing, ensure at least 1 screenshot per active listing container, and map `zh-tw` screenshots (the `tw-*.png` files named in `docs/store/StoreListing_ZH.md`).
- **Gateway timeouts (HTTP 502/504)**: Retry with exponential backoff (15s -> 30s -> 60s -> 120s) and re-query submission state before retrying `PUT` or `POST`.
