# Clickra Agent Rules

This file is the entry point for all AI agents working in Clickra.

The complete, authoritative rules are in [.agent/guidelines.md](.agent/guidelines.md).

## Mandatory Authorization Gate

- Before every tool call, check whether it is read-only, a requested local edit, or an external mutation authorized for this specific operation.
- Read-only inspection is allowed by default; local edits require a user request.
- External mutations require explicit authorization per operation; authorization is not transitive.
- A capability requirement must never be converted into a vendor/provider decision. Introducing or binding the repo to a named external provider requires the user's explicit provider choice first.
- Before each external write, state the exact authorized operation and the single operation to execute.
- If the user objects or withdraws authorization, stop immediately; do not perform cleanup.

## Mandatory Local Verification Prior to Push (Non-negotiable)

- **Local Verification Prior to Push**: Before asking for authorization to push any branch (pr_tool.py push) or create a PR, the agent MUST ALWAYS offer to build and reinstall the package locally (powershell -ExecutionPolicy Bypass -File scripts/build_msix.ps1 -> powershell -ExecutionPolicy Bypass -File scripts/reinstall_msix.ps1 -Launch) so that the user can manually test the changes on their local machine first.
- Never rush directly into pushing the branch or creating a PR without explicitly asking the user to verify and test locally.

The complete, authoritative rules are in [.agent/guidelines.md](.agent/guidelines.md).

- Use `python scripts/pr_tool.py` as the default PR operations entry point: `prepare` for fast preflight, `push` for separately authorized branch publication, `create` for separately authorized PR creation, `verify` for combined CI/reviews/SonarQube acceptance, and `diagnose` for failure details. `ready` remains an optional **full** local gate when no push follows; do not run it immediately before an approved push because `push` always executes the full versioned hook. Direct `gh`/GraphQL or manual push is an exceptional diagnostic/fallback only when the wrapper cannot perform the operation; explain and record that exception. See `docs/development/tools/pr_tool.md`. These are cooperative rules, not credential isolation or OS-enforced command interception.
For PR acceptance, `pr_tool.py verify` now includes each check's live status,
required flag and URL in `checks`. Do not routinely run `gh pr checks` after it.
Use `pr_tool.py diagnose` for failures. Before exceptional native `gh`, identify
the specific missing diagnostic capability and record the reason; being
read-only does not automatically justify bypassing the high-level tool.
If the temporary PR body was lost, use `pr_tool.py body <PR> --output <new-file>`
to recover it before `push`, instead of invoking `gh pr view` directly.

## PR Lifecycle Red Line & Intent Interpretation (Non-negotiable)

- **Strict Intent Interpretation**: User instructions such as "修" (fix), "改" (change), or "處理" (handle) mean strictly editing local code and fixing the reported issues. Never interpret them as authorization to close, abandon, recreate, or start a new branch/PR.
- **Never autonomously close or abandon PRs**: An active PR must NEVER be closed (`gh pr close`), abandoned, or replaced with a new branch unless the user explicitly and verbatim commands it (e.g. "關閉 PR", "close PR", "放棄此 PR"). All review findings, CI failures, and static analysis issues must be resolved by adding atomic follow-up commits to the existing branch.
- **Zero-tolerance for unauthorized PR mutation commands**: Never invoke `gh pr close`, `gh pr edit`, `gh pr merge`, `git push --delete`, or `git push --force` autonomously. Direct PR mutations require explicit, separate, per-operation authorization.

## PR Review Safety & Closure Protocol (Non-negotiable)

- Never create, reply to, edit, repost, or delete GitHub PR review comments or conversation comments. The user explicitly prohibits autonomous replies. Do not use comments to announce a fix.
- **Mandatory Review Thread Closure Protocol**:
  - Whenever `pr_tool.py verify` reports `"ready": false` due to open review threads, the agent **MUST NEVER report the check as "passed" or "clean"**.
  - Review threads never resolve automatically; after pushing verified fixes and verifying CI is green, the agent **MUST immediately and proactively** list every open thread (whether active or outdated), cite the commit that fixed it, and explicitly request user authorization to resolve that thread ID via `pr_tool.py resolve`.
  - Never wait for the user to notice or remind about open threads.
- After verifying a finding is fixed, only resolve the existing review thread via GitHub GraphQL, and only with explicit authorization for that exact thread-resolution operation. If unresolved or uncertain, report locally and stop.
- Before proposing any PR, fresh-fetch `origin/main`, reconstruct the next scope on top of it, run the full push gate, and re-check the remote base. Do not reuse a stale stacked branch.

## Atomic Commit Discipline (Non-negotiable)

- **Domain Isolation**: Changes across disparate subsystems (e.g. `scripts/` tooling, `src/` core logic/compatibility, and `tests/` architecture guards) must NEVER be bundled into a single commit.
- **Strict Staging**: Never run bulk staging (`git add -A` or `git add .`). Always stage explicitly by target file or path.
- **Revert Independence**: If two changes address different review findings, static analysis rules, or layers that can be reverted independently, they MUST be committed separately.

## Branch Scope & Naming Discipline (Non-negotiable)

- **Single Scope Rule**: Every branch must address exactly ONE focused capability or problem. If a task requires addressing multiple unrelated topics, it MUST be split into multiple PRs.
- **No Over-Splitting (Branches Are Not Commits)**:
  - **Same goal/type = ONE branch, multiple atomic commits**: Multi-batch work under the same goal and branch type (e.g., multiple test batches of a coverage plan, or sequential sub-tasks of a single feature/fix) MUST stay on **one branch** with separate atomic commits. NEVER treat a branch or PR as a single commit by opening a new branch/PR for each small batch.
  - **Split only by distinct concern or branch type**: Open a separate branch only when the semantic intent or affected concern genuinely differs (e.g., `test/...` for test suites vs. `chore/...` for CI gates/scripts, or unrelated features/fixes).
- **Allowed Prefixes**: The branch prefix must be one of the allowlisted types defined in `scripts/branch_policy.py`: `feat`, `feature`, `fix`, `refactor`, `hotfix`, `chore`, `docs`, `test`, `perf`, `style` (e.g., `feat/`, `fix/`, `refactor/`, `feature/`).
- **Semantic Intent Matrix**:
  - `hotfix/`: Production emergency fixes or packaging repairs requiring an immediate release package (requires version bump).
  - `feat/`, `feature/`: New user-facing capabilities or tools.
  - `fix/`: Bugfixes to existing features.
  - `refactor/`: Structural or architectural cleanup without behavior changes.
  - `chore/`: Developer tooling, linter, gitignore, or non-release maintenance only. **Strict Invariant**: A `chore/` branch must NEVER bump `Directory.Build.props` or trigger a release package; preflight strictly enforces this.
  - `docs/`, `test/`, `perf/`, `style/`: Documentation, test suites, performance benchmarks, or code formatting only.
- **No Compound Suffixes**: Never concatenate multiple unrelated topic words with hyphens (e.g. `architecture-integrity-shared-classifiers` is strictly forbidden).
- **Strict Word & Length Limits**:
  - The branch suffix must consist of **2 to 3 words** only, separated by hyphens (e.g., `feat/modern-icons`, `refactor/usecase-options`).
  - The branch suffix length must **NOT exceed 25 characters** (e.g., `feat/modern-icons` suffix is 12 chars, `refactor/usecase-options` is 15 chars, `refactor/module-guards` is 13 chars).
- **Forbidden Identifiers**: Never include version identifiers (`vX.Y`), PR sequence tags (`-pr2`, `post-nine`, `phase-1`), or vague words (`cleanup`, `updates`, `misc`). Do not duplicate the prefix in the suffix.
- **Pre-Branch Agreement**: Before creating or pushing any branch, state the proposed name and character count clearly to the user.

## Visual & Color Governance Discipline (Non-negotiable)

- **100% Source File-Driven Policy**: Clickra's color palette strictly derives from the input source file type (`ConvertCommandMetadata.GetFileTypeForCommand`). Colors NEVER represent target outputs, categories, or ad-hoc action styles.
- **Source Domain Color Mapping**:
  - `Word` (.doc, .docx) -> Word Blue (`#0078D4`)
  - `Excel` (.xls, .xlsx) -> Excel Green (`#107C41`)
  - `PowerPoint` (.ppt, .pptx) -> PPT Bright Orange (`#D83B01`)
  - `Markdown` (.md) -> Markdown Purple (`#6048A4`)
  - `Image` (.png, .jpg, .webp, .heic, .gif) -> Photo Teal (`#00828C`)
  - `PDF` (.pdf) -> PDF Slate Blue-Grey (`#475569`)
- **Strict Invariant**: No command may bypass this mapping. Icons, hover glows, card selection borders, and history tags must remain 100% synchronized with this source-driven palette. Architecture guards strictly enforce this in CI (`TestCommandTagColorsFollowSourceFileGovernance`).
