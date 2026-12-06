# Local Build Notes

> **Agent & Developer Documentation Index**:
> - [ARCHITECTURE](../architecture/README.md): .NET 8 baseline, roll-forward policy, and interactive maps ([overview.html](../architecture/diagrams/overview.html)).
> - [windows_sandbox_compatibility.md](shell/windows_sandbox_compatibility.md): Win10/Win11 context-menu and packaged storage notes.
> - [troubleshooting_guide.md](troubleshooting_guide.md): troubleshooting history and prior fixes.
> - [ci_cd_release_guide.md](release/ci_cd_release_guide.md): current automated release pipeline and source-of-truth boundaries.

## Windows SDK Tools
This project requires `makeappx.exe` and `signtool.exe`. On this machine, the
Windows SDK tools are located at:
`C:\Windows Kits\10\bin\10.0.26100.0\x64`

The `scripts/build_msix.ps1` script has been updated to automatically detect this path.

## Packaging Requirements

## Current MSIX Architecture

The automated release pipeline ships one unified production MSIX:

- **`Clickra.msix`**: Single self-contained package containing `ClickraLauncher.exe` (NativeAOT entry router), `Clickra.Desktop.exe` (NativeAOT Avalonia 12 UI + compact progress window), `Clickra.CLI` (headless console CLI), and `ClickraShell.dll` (NativeAOT Explorer integration).

### Build & Test Scripts
- `scripts/build_msix.ps1` — canonical MSIX build used locally and by `release.yml`.
- `scripts/reinstall_msix.ps1 -Launch` — reinstall the locally built MSIX and launch Clickra for manual verification.
- `scripts/measure_coverage.ps1 -Configuration Release -CheckThresholds` — collect coverage across `Clickra.Core.Tests` + `Clickra.Desktop.Tests` and enforce the CI gate (`Core >= 76.72% / 56.44%`, `Desktop >= 30.93% / 32.15%`).
- `scripts/ui_smoke.ps1` — local-only headless UI smoke screenshot check (64 light/dark captures under `tmp\ui-smoke\run-<timestamp>\`).

### Launcher Routing
`ClickraLauncher.exe` (NativeAOT, zero dependency) is the MSIX entry point:
1. It launches `Clickra.Desktop.exe` (forwarding any command-line / right-click arguments).
2. If `Clickra.Desktop.exe` is absent (CLI-only layout), it falls back to the headless CLI.

### Key Files
- `packaging/msix/AppxManifest.xml` — current MSIX manifest.
- `.github/workflows/release.yml` — current tag/manual release behavior.
- `scripts/build_msix.ps1` — current MSIX package build.
- `docs/development/testing_status.md` — ongoing test coverage and gap tracker.

- Version revision number (4th digit) MUST be `0` for Microsoft Store.

## Technical Context (For AI Handoff)
- **Architecture**: `Clickra.Core` holds shared domain workflows, processors, and storage; `Clickra.Desktop` (Avalonia 12 NativeAOT) owns `MainWindow`, `CompactProgressWindow`, and quiet mode; `Clickra.CLI` is headless console-only; `ClickraLauncher` routes packaged launches; `ClickraShell` is the NativeAOT COM context-menu handler.
- **Office Detection in MSIX**: Standard `Type.GetTypeFromProgID` fails inside the MSIX container. Use direct registry checks (`HKLM\SOFTWARE\Classes\PowerPoint.Application`).
- **Cross-process Sync & Locking**: Named Mutexes (`OfficeEngineLock` for PowerPoint/LibreOffice, `Local\ClickraLogMutex_v1` for centralized `ClickraLog`) and `TaskQueueStore` / `ClickraStorage` handle cross-process safety.
- **bump_version.ps1 Encoding**: `bump_version.ps1` reads release metadata through `[System.IO.File]` APIs and preserves each target file's existing UTF-8 BOM state. Run version preparation as a single-writer operation on a clean checkout.

## How to Build & Test (Manual Compilation)
To build the four NativeAOT products and assemble the MSIX package, run:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build_msix.ps1
```

Or build/run individual test suites:

```powershell
dotnet run --project tests\Clickra.Core.Tests\Clickra.Core.Tests.csproj -c Release
dotnet run --project tests\Clickra.Desktop.Tests\Clickra.Desktop.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File scripts\measure_coverage.ps1 -Configuration Release -CheckThresholds
powershell -ExecutionPolicy Bypass -File scripts\ui_smoke.ps1 -Configuration Release
```

### 本地開發與 Windows 渲染目標說明 (Target Framework & Windows PDF / WIC Engine)

當在本機使用 `dotnet run` 或 `dotnet build` 且**未帶 `-r`**（RuntimeIdentifier）參數時：
- 專案評估為通用 `net8.0` 目標，不會定義 `WINDOWS` 編譯符號。
- 此時 PDF 預覽、PDF 轉圖片、列印透過 PdfPig 繪製文字版面疊圖並嘗試繪製可解碼之內嵌點陣圖，但無法完整光柵化複雜向量圖形、表格框線與背景色塊，此為純 `net8.0` 跨平台環境之**正常降級行為**。
- 若要在本機測試或使用 Windows 系統內建的 PDF 渲染引擎（`Windows.Data.Pdf`）與 WIC 圖片解碼器，請加上 `-r win-x64`：

```powershell
# CLI 本地執行（啟用 Windows 內建 PDF 引擎與 WIC）
dotnet run --project src/Clickra.CLI/Clickra.csproj -r win-x64 -- pdf2img "sample.pdf"

# Desktop 桌面端本地執行（啟用 Windows 內建 PDF 引擎與 WIC）
dotnet run --project src/Clickra.Desktop/Clickra.Desktop.csproj -r win-x64
```

## Automated Packaging & Versioning Scripts
The project provides built-in PowerShell scripts for automated version bumping and MSIX packaging:

> [!IMPORTANT]
> `bump_version.ps1` is used to bump version surfaces for PRs that modify `src/` or `packaging/`. Any PR touching release code must increment the version so `pr_preflight.py` passes and CI can perform `auto-tag-release` upon merge to `main`. For version-surface rules see [`release_guideline.md`](release/release_guideline.md).

*   **Bump Version & Build**:
    By default, the script increments the `patch` version (3rd digit) and resets the `revision` (4th digit) to `0` for Microsoft Store compatibility.
    ```powershell
    powershell -File scripts/bump_version.ps1 -Build
    ```
    *   `-Type`: Optional. Specifies the version component to increment (`major`, `minor`, `patch`). Avoid using `revision` as it generates a non-zero 4th version digit, which is rejected by the Microsoft Store.
    *   `-Build`: Invokes the canonical MSIX build, signs the package, and generates the final `Clickra.msix` in the root directory.
*   **Standalone MSIX Packaging**:
    If you only want to rebuild the MSIX package without bumping the version:
    ```powershell
    powershell -File scripts/build_msix.ps1
    ```
    The script performs a clean NativeAOT publish of CLI + Shell + Launcher, assembles the Main package layout, signs it, and writes `Clickra.msix` at the repository root.
    > [!NOTE]
    > **Automated Certificate Validation**: The packaging script automatically checks whether the local `ClickraDev.pfx` matches the Publisher identity defined in `AppxManifest.xml` (e.g. `CN=CBF59877-21AD-4BC4-8F91-FE8DA520A138`). If it detects a mismatch or if the certificate is missing, it will automatically call `scripts/setup/create_dev_cert.ps1` to regenerate a matching certificate. You do not need to manually manage local development PFX certs.

> [!IMPORTANT]
> **Publisher CN Must Be Consistent Across All Manifests**: Every XML/manifest file that declares a `Publisher` or `publisher` attribute must use the same CN value: `CN=CBF59877-21AD-4BC4-8F91-FE8DA520A138`. This includes:
>
> - `packaging/msix/AppxManifest.xml`
> - `src/resources/AppxManifest.xml`
> - `src/resources/ClickraShell.dll.manifest`
> - `src/resources/Clickra.exe.manifest`
>
> A mismatch will cause MSIX signing failures because the certificate subject must match the Identity Publisher. CI enforces this automatically ??any PR that introduces an inconsistent CN will fail the `Validate publisher CN consistency across manifests` step.

> [!NOTE]
> The source manifests intentionally keep the Microsoft Store package identity above. GitHub direct-download packaging support is provider-neutral: `scripts/build_github_msix.ps1` can temporarily substitute an explicitly supplied production-signing Publisher across the direct build's package and sparse-identity manifests, rebuild the NativeAOT binaries and MSIX unsigned, and restore the checked-in Store identity files. `scripts/verify_msix_signature.ps1` then requires a trusted signature whose signer subject exactly matches the packaged Publisher. Do not replace the checked-in Store Publisher CN with a direct-distribution Publisher.
>
> No production code-signing provider is currently selected for GitHub direct downloads. The tag-triggered workflow therefore creates release notes without attaching `Clickra.msix`. Direct MSIX publication must remain disabled until a provider is explicitly selected, integrated, and validated; unsigned or untrusted direct assets must never be published.
>
> GitHub direct-download builds use the same unified NativeAOT + `Clickra.Desktop` single-package architecture.

#### vswhere / VS Installer PATH Requirement (NativeAOT link failure)

- **Symptom**: Running `build_msix.ps1` from a shell whose `PATH` lacks the Visual Studio Installer directory (e.g. Git Bash) makes the CLI NativeAOT publish fail at the link step with `error MSB3073: ... exited with code 123` and a link command polluted by `'vswhere.exe' is not recognized ...`.
- **Root cause**: VS2019's `vcvarsall.bat` calls `vswhere.exe` by bare name. When `C:\Program Files (x86)\Microsoft Visual Studio\Installer` is not on `PATH`, the "not recognized" error text leaks into .NET NativeAOT's `findvcvarsall.bat` output, which MSBuild then uses as the C++ toolchain directory, producing a broken `link.exe` invocation.
- **Fix**: `build_msix.ps1` now prepends the VS Installer directory to `PATH` automatically (same pattern as the Windows SDK detection). If you still hit this, run the build from a normal PowerShell/CMD window.

## How to Add New Features

Adding a new conversion command (e.g. `excel2pdf`) requires changes across **6 layers and 13+ files**. Missing any step will cause silent failures ??the feature may compile but not appear in the right-click menu, not execute, or produce no output.

### Checklist: Adding a New Conversion Command

Use this checklist every time you add a new file conversion command. The Excel to PDF implementation (`feature/excel-to-pdf`) serves as the reference example.

---

#### Layer 1: Core Processor

| # | File | What to do |
|---|------|------------|
| 1 | `src/Clickra.Core/Processors/<New>Processor.cs` | Create processor class extending `SingleFileProcessorBase` or `MultiFileProcessorBase`. Implement `GetOutputSuffix()` and `ProcessSingleFile()`. |
| 2 | `src/Clickra.Core/FileProcessor.cs` | Add a public static method (e.g. `ConvertExcelToPdf`) that instantiates your processor and calls `Process()`. |

#### Layer 2: CLI Command Routing

| # | File | What to do |
|---|------|------------|
| 3 | `src/Clickra.CLI/Cli/ClickraCli.cs` | Add `case "newcmd":` in the main switch (line ~113). Validate extensions, call `FileProcessor.ConvertXxx()` in quiet mode or `ProgressWindow.Show()` in GUI mode. |
| 4 | `src/Clickra.CLI/Cli/ClickraCli.cs` | **Line 46**: Add your command to the help/version string: `"Commands: ppt2pdf, word2pdf, newcmd, ..."` |
| 5 | `src/Clickra.CLI/Cli/ClickraCli.Arguments.cs` | **Line 37-44**: Add your command to the `ExpandDirectoryArguments()` switch: `"newcmd" => new[] { ".ext1", ".ext2" }`. Without this, passing a folder as CLI input silently returns 0 files. |

#### Layer 3: Progress Window (GUI Execution)

| # | File | What to do |
|---|------|------------|
| 6 | `src/Clickra.CLI/Progress/ProgressWindow.Process.cs` | **Line ~58 switch**: Add `case "newcmd":` calling `FileProcessor.ConvertXxx()`. **Without this, right-click conversion does NOTHING** ??the progress window shows "completed" but no file is created. |
| 7 | `src/Clickra.CLI/Progress/ProgressWindow.Process.cs` | **Line ~232 `GetOutputPath()`**: Add your command to the output path switch so history logs the correct output file path. |

#### Layer 4: Dashboard UI

| # | File | What to do |
|---|------|------------|
| 8 | `src/Clickra.CLI/Dashboard/DashboardWindow.State.cs` | Add your command string to the `ConvertCommands` array at the correct index. |
| 9 | `src/Clickra.CLI/Dashboard/DashboardWindow.Convert.cs` | **Line ~105 `HandleDroppedFiles()`**: Add an `else if` branch for your file extensions so drag-and-drop auto-selects the correct card. |
| 10 | `src/Clickra.CLI/Dashboard/DashboardWindow.Paint.Overview.cs` | **Line ~32**: Add a `DrawEngineRow()` call for your engine status (e.g. `IsOfficeInstalled("Excel")`). Also shift the Statistics section Y-coordinates down by ~20px to make room. |
| 11 | `src/Clickra.CLI/Dashboard/DashboardWindow.Paint.About.cs` | **Line ~182 `IsOfficeInstalled()`**: If your engine uses Office COM, add a new case to the progId switch (e.g. `"Excel" => "Excel.Application"`). |
| 12 | `src/Clickra.CLI/Dashboard/DashboardWindow.Paint.History.cs` | Add `case "newcmd":` in the history tag color switch with an appropriate color. |

#### Layer 5: Localization (5 Languages)

| # | File | What to do |
|---|------|------------|
| 13 | `src/Clickra.Core/Localization/Localization.cs` | Add keys in **all 5 language dictionaries** (zh-TW, zh-CN, en-US, ja-JP, ko-KR): `cmd_xxx` (card label), `engine_xxx` (status row label). |

#### Layer 6: Windows Shell Extension (Right-Click Menu)

| # | File | What to do |
|---|------|------------|
| 14 | `src/ClickraShell/ComMethods.cs` **Line 26 `MenuKeys`** | Add your menu resource key (e.g. `"Menu_NewCmd"`) at the correct index. |
| 15 | `src/ClickraShell/ComMethods.cs` **Line 27 `SubArgs`** | Add your CLI sub-command (e.g. `"newcmd"`) at the **same index** as MenuKeys. |
| 16 | `src/ClickraShell/ComMethods.cs` **Line 97-111 `IsSupported()`** | Add a case for your index mapping file extensions. |
| 17 | `src/ClickraShell/ComMethods.cs` **Line 125-128 `GetState()`** | If your command requires a minimum file count (e.g. merge requires 2+), add it to the `countOk` switch. **WARNING**: After inserting a new command, ALL existing indices shift ??update the indices for existing commands too. |
| 18 | `packaging/msix/Strings/*/Resources.resw` (5 files) | Add `Menu_NewCmd` resource string in all 5 languages (en-us, zh-tw, zh-cn, ja-jp, ko-kr). |

---

### Common Pitfalls (Lessons Learned)

| Pitfall | Symptom | Root Cause |
|---------|---------|------------|
| Missing `ProgressWindow.Process.cs` case | Right-click shows progress then "completed" but **no output file created** | Switch falls through without executing any code |
| Missing `ExpandDirectoryArguments` case | CLI: `Clickra newcmd C:\Folder` returns "?曆??啣????獢? | Directory expansion yields 0 files for unknown commands |
| Wrong `GetState` indices | Menu item doesn't appear or appears for wrong file types | Inserting a new command shifts all subsequent indices |
| Missing `engine_xxx` key | Dashboard crashes or shows raw key name | Localization dictionary missing key for all 5 languages |
| Missing `GetOutputPath` case | History log shows output path as directory instead of file | Default case returns `outputDir` instead of specific file path |
| Missing `IsOfficeInstalled` progId | Engine status always shows "?芸?鋆? even when Office is installed | Registry check uses wrong ProgID |

### Index Management Rule

The `ComMethods.cs` arrays (`MenuKeys`, `SubArgs`) and the `IsSupported()`/`GetState()` index switches are **positionally coupled**. When you insert a new command at index N:

1. All commands at index >= N shift right by 1
2. Update `IsSupported()` cases for all shifted commands
3. Update `GetState()` count-check cases for all shifted commands
4. Update `DashboardWindow.State.cs` `ConvertCommands` array order to match
5. Update `DashboardWindow.Convert.cs` `HandleDroppedFiles()` index references

**Always verify the index mapping by counting from 0 after your change.**

## Git & Development Workflow
To keep the `main` branch stable, direct pushes to `main` are prohibited. All changes must be made via **Pull Requests (PR)**.
*   **Branch Prefixes**: Must use one of the allowlisted types defined in `scripts/branch_policy.py`: `feat/`, `feature/`, `fix/`, `refactor/`, `hotfix/`, `chore/`, `docs/`, `test/`, `perf/`, `style/`.
*   **Branch Suffixes**: Lowercase kebab-case strictly containing 2 to 3 meaningful words describing the capability or problem (e.g. `feat/modern-icons`, `fix/startup-crash`, `refactor/usecase-options`). Suffix length must not exceed 25 characters. Prohibited: version numbers (`vX.Y`), PR sequence markers (`-pr1`, `post-nine`), and vague suffixes (`cleanup`, `updates`, `misc`).
*   **Merge Rules**: Once development and PR preflight are done, push your branch and open a PR. Merge into `main` after review and green CI checks.
*   **Git Tags & Releases**: When a PR modifying release code merges into `main`, the CI `auto-tag-release` job automatically creates the Git tag `vX.Y.Z.0` and triggers the release workflow (`release.yml`). Direct branch pushes and manual tag pushes are strictly prohibited.

### AI Agent Authorization Gate

The workflow rules above do not grant an agent permission to perform the workflow autonomously. Every external state change requires explicit, operation-specific authorization from the user in the current conversation. This includes branch creation or switching, commits, pushes and force-pushes, tag changes, PR creation or merge, review-thread resolution, release changes, workflow dispatch/rerun/cancel, and Microsoft Store submissions.

Authorization is not transitive: authorization to push a tag does not authorize creating a branch, opening or merging a PR, changing the workflow, deleting a release, or submitting to Partner Center. If an authorized operation fails and a new operation is needed, stop and ask. After the user objects or revokes permission, stop all mutations; do not perform automatic rollback or cleanup.

### GitHub CLI operation guard

Prefer `python scripts/pr_tool.py status 177` or `python scripts/pr_tool.py review 177` for contextual read-only inspection. The lower-level `gh_guard.py` rejects ordinary write verbs and all raw `gh api` requests, especially comment creation/replies. Its only write route is `resolve-thread`, which validates the exact PR and `PRRT_` ID, queries the thread, and calls only GraphQL `resolveReviewThread` when the thread remains unresolved and current. Preview: `python scripts/gh_guard.py resolve-thread --repo Youchenjiang/Clickra --pr 177 --thread PRRT_EXAMPLE`. Only after explicit per-thread user authorization and verified repair: `python scripts/gh_guard.py resolve-thread --repo Youchenjiang/Clickra --pr 177 --thread PRRT_EXAMPLE --execute --authorize 177:PRRT_EXAMPLE`. The confirmation string is not proof of user authorization. Never use this route to post comments or to hide unresolved findings.

The authorization argument is a caller confirmation, **not independent proof of user consent**. This cooperative wrapper cannot intercept direct `gh`, REST calls or other tools given unrestricted GitHub credentials; actual enforcement requires separately restricted execution permissions. CI tests both allowed resolution and denied mutations without contacting GitHub.

### Post-merge PR publication gate

Before preparing the next PR, fetch the latest `origin/main`. Reconstruct **only the next PR scope** on top of that exact commit in a clean worktree, not an obsolete stacked branch. Verify ancestry, patch scope, commit policy, PR body format, all required local tests and NativeAOT publishing. Recheck the actual remote `main` SHA before push and before creating a PR; if it changed, rebuild and retest. Set `CLICKRA_PR_BODY_FILE` to the finalized PR body draft (external path is allowed), run `python scripts/pr_preflight.py --check --body-file <path>`, and use the installed `pre-push` hook. The hook fails closed without a body draft or `test_pdfs` fixtures. It executes the governance tests, project builds, guards, functional and fixture tests, icon checks, Store tests and three NativeAOT publishes. This is intentionally slow; do not bypass it to save time. All external writes still require specific authorization. After a PR is public, prefer additive repair commits, not history rewrites.

**Review threads:** Never post, reply to, edit, repost, or delete PR comments. Check analysis findings, fix and test before explicitly authorized GraphQL-only Resolve. Do not resolve outstanding defects for appearance. GitHub-hosted reviews are post-push gates and cannot be certified by a local script.

**PR body:** Keep `Summary`, `Changes`, `Validation`, optional `Scope`, and `PR Metadata` per `.github/pull_request_template.md`. Avoid internal commit ledgers. Fill metadata before opening a PR. The PR body is not a commit message.

### Pull Request Convention

Use the canonical [pull request template](../../.github/pull_request_template.md).
The template is authoritative for PR body structure; commit body rules do not
replace it.

**Title** ??follow Conventional Commits, keep at or under 72 chars:

```
<type>(<scope>): <description>
or
<type>: <description>
```

- For release PRs, include version: `feat(cli): v3.4.0.0 - Excel to PDF conversion`
- Scope is optional. When present, it must be one of `cli`, `core`, `shell`, `msix`, `docs`, `ci`, `deps`, `store`, or `agent`.
- Always English, no mixed languages

**Description** — required for every PR, even 1-line fixes. Keep ordinary PR bodies concise and reviewer-facing instead of scaling their length with file count.

**Section rules**:

| Section | Rules |
|---------|-------|
| `## Summary` | 1-2 sentences: what changed + why. No file-name inventory. |
| `## Changes` | Short reviewer-relevant bullets describing behavior/contracts. Do not reproduce the commit ledger. |
| `## Validation` | Summarize meaningful build/test/manual validation. Do not enumerate every CI job unless a specific result matters to review. |
| `## Scope` | Optional. Use only for important exclusions or ownership boundaries. |

**Language**: Always English, consistent with title.

**Do not include internal rollout evidence**: provenance refs, source/rebased tip hashes, ancestry math, exhaustive per-job CI output, Store-gate narration, and historical reconstruction stay in internal rollout records rather than the PR body.

**Metadata** ??validated by the Repository Policy workflow:
- **Assignee**: set one (the workflow auto-assigns the author if empty).
- **Labels**: at least one, matching the title scope when possible.
- **Milestone**: required unless the PR is a `release` / `hotfix` / `dependencies` PR.
- **Development**: link the issue(s) this PR closes, if any.

**Release notes**: The tag-triggered release workflow uses the PR associated with the tagged merge commit as GitHub Release notes; the PR body should therefore summarize the release concisely and in public-facing terms.

**What to avoid** (from past mistakes):
- Empty body (PR #1, #3)
- Title over 72 chars (CI policy enforces the 72-char limit)
- Mixed Chinese/English (PR #2)
- Using `####` for top-level sections (PR #10)
- Scope always `release` regardless of content (PR #12)
- Marketing language like "Key Achievements" (PR #4, use "Key Changes" instead)

### Commit Message Convention

This project follows [Conventional Commits](https://www.conventionalcommits.org/). Every commit message must use the format:

```
<type>(<scope>): <description>

1. <English numbered detail>
2. <English numbered detail>
```

**Type** (required):

| Type | When to use |
|------|-------------|
| `feat` | A new feature (new command, new UI element, new processor) |
| `fix` | A bug fix (correct logic, fix crash, fix layout) |
| `refactor` | Code restructuring without changing behavior (extract method, rename, split file) |
| `docs` | Documentation only (README, ROADMAP, inline comments) |
| `test` | Adding or updating tests |
| `chore` | Build scripts, CI/CD, dependency updates, version bumps |
| `style` | Formatting, whitespace, no logic change |
| `perf` | Performance improvement |
| `security` | Security hardening or vulnerability fixes |

**Scope** (optional; use it when it adds useful context):

| Scope | Area |
|-------|------|
| `cli` | `Clickra.CLI` (dashboard, progress window, CLI args) |
| `core` | `Clickra.Core` (processors, storage, localization) |
| `shell` | `ClickraShell` (Windows context menu, COM) |
| `msix` | MSIX packaging and manifests |
| `docs` | Documentation and project guidance |
| `ci` | GitHub Actions and automation |
| `deps` | Dependency updates |
| `store` | Microsoft Store metadata and publishing |
| `agent` | AI-agent instructions and project automation skills |

**Examples**:
```
feat(core): add Excel to PDF conversion processor
fix(shell): correct GetState index offset after inserting excel2pdf
refactor(core): extract paragraph analysis helpers
docs: update v3.3.3.0 milestones
chore(deps): update NuGet packages to latest versions
docs: update cross-cutting project guidance
docs(agent): update AI-agent instructions
```

**Rules**:
- Description must be in **English**, lowercase after the colon, no period at the end
- Body is required by the local commit-msg hook: an English numbered list starting with `1. ` (e.g. `1. Add helper method.`)
- One commit = one logical change (atomic commits)
- Use `git mv` for file renames, never delete-then-recreate
- The type/scope allowlists are enforced by CI in `.github/workflows/policy.yml` and the local hook in `scripts/hooks/commit-msg`; keep both in sync when changing them. Install the hook once per clone with `scripts/install-hooks.sh` (or `git config core.hooksPath scripts/hooks`).

### Commit Granularity Rules

Each commit must contain **only one type of change**. Do NOT mix different change types in a single commit.

**By change type ??separate commits for each**:

| Change type | What it means | Example |
|-------------|---------------|---------|
| **Add** | Adding new files or new code to existing files | `feat(excel): add ExcelToPdfProcessor` |
| **Modify** | Changing existing logic without adding/removing files | `fix(shell): correct GetState index offset` |
| **Delete** | Removing files or removing code from existing files | `refactor(cli): remove obsolete ClickraCli.cs` |

**Refactoring ??split into multiple commits**:

When refactoring that involves **deleting whole files with no replacement** (e.g. removing a deprecated module), that's its own commit:

```
# CORRECT ??delete standalone, add new standalone:
refactor(pdf): remove monolithic FileProcessor
  (deletes FileProcessor.cs)

feat(pdf): add individual processor classes
  (adds ImageToPdfProcessor, PdfMergeProcessor, etc.)
```

When **moving/extracting code between files** (the code still exists, just relocated), this is ONE logical change ??**ONE commit**:

```
# CORRECT ??one commit, two file changes:
refactor(pdf): extract paragraph helpers to PdfParagraphAnalysis
  (modifies FileProcessor.cs to remove the method AND adds PdfParagraphAnalysis.cs with the method)
```

The key question: **does the code still exist after the change?**
- Yes ??one commit (move/extract)
- No ??separate commit (delete)

**By concern ??separate commits for each**:

If a change touches multiple concerns (e.g. refactoring + fixing a bug + adding a feature), split into separate commits:

```
# WRONG ??three concerns in one commit:
feat(excel): add excel2pdf, fix GetState index, add engine status

# CORRECT ??three separate commits:
feat(excel): add Excel to PDF conversion support
fix(shell): correct GetState index offset after inserting excel2pdf
feat(dashboard): add Excel engine status row to overview tab
```

**Quick reference**:

| Scenario | How to commit |
|----------|---------------|
| Rename a file | `git mv` ??1 commit: `refactor(core): rename X to Y` |
| Rename + change logic | 2 commits: first rename, then modify logic |
| Extract method from A to new file B | 1 commit: `refactor(core): extract X from A to B` |
| Delete entire file + add replacement (same code, different location) | 1 commit: `refactor(core): move X to Y` |
| Delete file with no replacement | 1 commit: `refactor(core): remove unused X` |
| Add new feature with 3 files | 1 commit if same concern: `feat(excel): add Excel to PDF support` |
| Add feature + fix unrelated bug | 2 commits: one `feat`, one `fix` |

---

## Partner Center API ??Known Behaviors & Gotchas

These notes were discovered through extensive testing of `scripts/publish_store.py`
against the Microsoft Store Submission API (`manage.devcenter.microsoft.com`).

### Authentication
- OAuth2 client_credentials flow with resource `https://manage.devcenter.microsoft.com`.
- Token TTL is ~60 min; the script acquires once per run.

### Submission Lifecycle (Status Flow)
```
(POST) ??Draft ??PendingCommit ??CommitStarted ??PreProcessing ??Certification ??Published
                                                                   ??CommitFailed
```
- **CommitStarted ??submitted.** It only means the backend *started* processing the
  commit.  The script MUST poll until `PreProcessing` / `Certification` / `Published`
  to confirm real acceptance.  Checking for `CommitStarted` alone is a false positive.
- The API returns `202` with `{"status":"CommitStarted"}` immediately ??this is async.
- Typical processing time: 15??0 minutes.  The post-commit verification loop runs
  9 checks ? 20 s = 3 min; it may time out before the backend finishes, which is
  normal and not a failure.

### Creating a Submission (POST)
- `POST /v1.0/my/applications/{productId}/submissions` with **empty body** (`b''`).
  - Using `b'{}'` causes HTTP 400: *"The size of Listings must be 1 or more"*.
- The response clones the last *published* version's listings and packages.
- Returns `fileUploadUrl` (Azure Blob SAS URL) for the ZIP upload.
- **409 Conflict** means a pending submission already exists ??delete it first.

### Uploading the Package (PUT to SAS URL)
- Upload a single ZIP containing: MSIX + screenshots + any other assets.
- All files go to the root of the ZIP (no subdirectories).
- Response: `201 Created`.

### Updating Metadata (PUT)
- `PUT /v1.0/my/applications/{productId}/submissions/{submissionId}` with the full
  submission JSON.
- **Key casing**: The API returns **camelCase** keys (`releaseNotes`, `baseListing`,
  `images`), NOT PascalCase (`ReleaseNotes`, `BaseListing`, `Images`).  The script
  must match camelCase when reading/writing to avoid creating duplicate keys.
- PUT response `200` means accepted; does not guarantee persistence ??the commit
  may still reject changes.

### Package References (`applicationPackages`)
- The cloned submission has one package with `fileStatus: "Uploaded"` and a real `id`.
- The API **requires** keeping existing package entries.  You must:
  1. Copy each existing package, set `fileStatus: "PendingDelete"` (preserve `id`).
  2. Append a new entry: `{fileName: "Clickra.msix", fileStatus: "PendingUpload"}`.
- Omitting old entries ??HTTP 400: *"Please keep all file entries for existing packages."*
- During commit, the backend removes the old package and processes the new one.
  Both entries may temporarily coexist with the same filename ??this is normal.

### Screenshot / Image References (`images` in `baseListing`)
- **Key behavior**: The API **silently ignores** `PendingDelete` on screenshots that
  have `fileStatus: "Uploaded"` from a previous published submission.  You cannot
  replace or delete them via the API.
- **Working strategy**: Keep all existing images untouched and **append** new
  `PendingUpload` screenshots.  The backend uploads the new ones and gives them real
  IDs.  Old screenshots remain alongside.
- **Cleanup**: Old/redundant screenshots must be removed manually in the Partner
  Center UI.
- Screenshot requirements: `.png` format, ??50 MB, recommended ??1366?768 pixels.
  Smaller sizes (e.g. 1140?733) are accepted but not ideal.

### `zh-cn` Listing
- The cloned submission may not include a `zh-cn` listing.
- The script creates one via `add_missing_zh_cn()` (deep-copied from `zh-tw` with
  cleared content).  This works because the new listing has no pre-existing screenshots,
  so the API accepts `PendingUpload` entries without conflict.

### Retry / Timeout
- Microsoft's ingestion gateway is slow and unreliable.  GET requests frequently
  time out (504) or take 60??80 seconds.
- The `api_request()` helper uses exponential backoff (5 retries, starting at 15 s).
- For critical calls (GET submission, PUT metadata), a minimum timeout of 180 s
  is recommended.
- DELETE also times out frequently; retry with 15 s intervals.

### Error Patterns
| HTTP Code | Meaning | Action |
|-----------|---------|--------|
| 400 | Bad request (missing listings, missing package IDs, etc.) | Fix the JSON payload |
| 409 | Conflict ??pending submission exists | Delete existing submission first |
| 504 | Gateway timeout | Retry after 15??0 s |
| 202 | Accepted (commit started) | Normal ??poll for final status |

## Windows 11 Context-Menu Development Workflow

The shell extension is a NativeAOT shared library loaded by Explorer. The
runtime path is:

```text
Explorer selection
  -> MSIX identity
  -> ClickraShell.dll
  -> DllGetClassObject / ClassFactory
  -> IExplorerCommand and IEnumExplorerCommand
  -> ClickraLauncher.exe
  -> Clickra.Desktop.exe (CompactProgressWindow or quiet mode)
```

When changing the context menu, keep these project boundaries in mind:

- `src/ClickraShell` owns COM identity, vtables, selection handling, and menu
  command routing.
- `src/Clickra.Desktop` owns `MainWindow`, `CompactProgressWindow`, and quiet-mode
  execution.
- `src/Clickra.CLI` owns headless console execution.
- `src/resources/AppxManifest.xml` and `packaging/msix/AppxManifest.xml` must
  agree on identity, CLSID, version, and supported Windows versions.
- `src/Clickra.Core/Resources/Locales/*.json` and `Clickra.Desktop` localization
  resources contain the five supported languages; update all locales when adding a command.

### Build and package verification

For a fast compile check:

```powershell
dotnet build src\Clickra.Desktop\Clickra.Desktop.csproj -c Release -r win-x64
```

For a shell or packaging change, use the full pipeline:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build_msix.ps1
powershell -ExecutionPolicy Bypass -File scripts\reinstall_msix.ps1 -Launch
```

The script publishes the NativeAOT products (`Clickra.Desktop`, CLI, Shell, Launcher),
assembles the MSIX layout, creates `Clickra.msix`, and signs it when a matching
development certificate is available. Restart Explorer after reinstalling if
necessary so it reloads `ClickraShell.dll`.

### Context-menu change checklist

1. Add the command key and CLI argument at the same index in
   `src/ClickraShell/ComMethods.cs`.
2. Update `IsSupported()` and `GetState()` for shifted command indices.
3. Add the command to CLI routing, directory expansion, progress processing,
   output-path selection, and history labels.
4. Add all five localized resource strings.
5. Build the shell DLL and CLI, install the package, and verify submenu
   enumeration plus one real invocation.
6. If Explorer never calls the DLL, follow the staged checks in
   [`shell_diagnostic_guide.md`](shell/shell_diagnostic_guide.md)
   before changing COM code.

Do not use a legacy HKCU registry-verb installer as a substitute for the
Sparse Package/MSIX path. Such scripts do not exercise the same Explorer
integration used by the shipped application.
