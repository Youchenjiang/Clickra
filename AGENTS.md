# Clickra Agent Rules

This file is the entry point for all AI agents working in Clickra.

The complete, authoritative rules are in [.agent/guidelines.md](.agent/guidelines.md).

**Rule Maintenance**: Always add or modify rules in [.agent/guidelines.md](.agent/guidelines.md) first; only add a one-line summary with a link to the corresponding section here if the rule is a red line. If this file and `.agent/guidelines.md` ever diverge, `.agent/guidelines.md` governs.

## Mandatory Authorization Gate (Red Line)

- Read-only inspection is allowed by default; local edits require a user request.
- External mutations (branch push, PR create/close/edit/merge, thread resolution, tag/release, Store write) require explicit per-operation authorization; authorization is not transitive.
- A capability requirement must never be converted into a named external provider decision without explicit user provider selection.
- Before each external write, state the exact authorized operation and the single operation to execute. If the user objects or withdraws authorization, stop immediately without cleanup.
- **Local Verification Prior to Push**: Before asking for authorization to push any branch (`pr_tool.py push`) or create a PR, always offer to build and reinstall locally (`scripts/build_msix.ps1` → `scripts/reinstall_msix.ps1 -Launch`) when applicable.
- Default PR tooling: `python scripts/pr_tool.py` (`prepare`, `sync`, `push`, `create`, `verify`, `diagnose`, `resolve`, `body`). See [.agent/guidelines.md](.agent/guidelines.md#1-git-完整性) and [docs/development/tools/pr_tool.md](docs/development/tools/pr_tool.md).

## PR Lifecycle & Review Thread Red Lines

- **Strict Intent Interpretation**: Instructions like "修", "改", or "處理" authorize local edits only—never closing, abandoning, or replacing an active PR/branch.
- **Zero-tolerance for unauthorized PR mutations**: Never invoke `gh pr close`, `gh pr edit`, `gh pr merge`, `git push --delete`, or `git push --force` autonomously.
- **Never post/reply/edit/delete PR comments**. When `pr_tool.py verify` reports `"ready": false` due to open review threads, never report as "passed/clean"; list every open thread, cite the fixing commit, and request authorization to resolve via `pr_tool.py resolve`.

## Atomic Commit & Branch Scope Discipline

- **Atomic Commits**: Never bundle disparate subsystems (`scripts/`, `src/`, `tests/`, `docs/`) into one commit; never run `git add -A` or `git add .` (always stage explicitly by path).
- **Single Scope & No Over-Splitting (Branches Are Not Commits)**:
  - **Same goal/type = ONE branch, multiple atomic commits**: Multi-batch work under the same goal and branch type MUST stay on **one branch** with separate atomic commits.
  - **Split only by distinct concern or branch type**: Open a separate branch only when semantic intent or affected concern genuinely differs (e.g., `test/...` vs. `chore/...`).
- **Branch Naming**: Allowed prefixes (`feat`, `feature`, `fix`, `refactor`, `hotfix`, `chore`, `docs`, `test`, `perf`, `style`); suffix must be 2–3 hyphenated words, <= 25 characters, no version/PR tags or vague words (`cleanup`, `updates`, `misc`). State proposed name and character count before creating/pushing. Full matrix in [.agent/guidelines.md](.agent/guidelines.md#1-git-完整性).

## Visual & Color Governance Red Line

- Clickra's command palette strictly derives from input source file type (`ConvertCommandMetadata.GetFileTypeForCommand`), enforced in CI (`TestCommandTagColorsFollowSourceFileGovernance`). See [.agent/guidelines.md](.agent/guidelines.md#7-視覺與色彩治理).

## Release Text Governance Red Line

- `release.yml` uses `docs/store/StoreListing_EN.md` ("What's new in this version") for GitHub Release notes, not PR body.
- Finalize PR body, `CHANGELOG.md`, and all 5 `StoreListing_*.md` before marking a PR ready (re-run N1–N6); never guarantee unchanged scope; cross-check all 3 texts against `feat`/`fix` commits before reporting ready to merge. See [.agent/guidelines.md](.agent/guidelines.md#1-git-完整性).
- Version bumps (Major/Minor/Patch) must be proposed and approved separately from push/PR authorizations, and must be checked against existing version milestones/conditions first.
- Never run `build_msix`/`reinstall_msix` with an unconfirmed version (installed MSIX cannot downgrade in place).
