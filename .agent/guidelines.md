# ⚡ Clickra 專案行為準則 (AI Agent 專用)

> **文件定位**：本檔為 Clickra AI Agent 規範的唯一權威完整版；根目錄 [AGENTS.md](../AGENTS.md) 為入口與紅線摘要。新增或修改規則一律先改本檔，再視是否為紅線於 `AGENTS.md` 補一行摘要與章節連結；兩者不一致時以本檔為準。

## 0. 授權閘門（每次對話必須先套用）

- 只讀檢查預設允許；本地檔案修改只有在使用者要求修改時才允許。
- 建立/切換/刪除分支、commit、push/force-push、建立/修改/合併/關閉 PR、建立里程碑、修改 PR 的里程碑、resolve review thread、建立/修改/刪除 release、dispatch/rerun/cancel workflow，以及 Microsoft Store/Partner Center 寫入，都必須在**當次對話**取得對應的明確授權（其中建立里程碑與修改 PR 的里程碑僅能經由 `python scripts/pr_tool.py milestone` 執行）。
- 授權是逐項的，不可推論擴張。例如「force-push `v3.6.3.0` tag」只授權該 tag 操作，不授權開分支、開 PR、改 workflow、合併 PR 或提交商店。使用者也可明確給予單一分支範圍的持續推送授權（例：2026-12-27 授權 `feat/unix-arch-coverage` 在合併前可自由透過 `pr_tool.py push` 推送，但仍不含 force-push、合併、version bump、tag、release、Store 寫入、rerun workflow、resolve thread）；此類授權僅限所指名的分支，不得類推至其他分支。
- **使用者意圖嚴格解讀（Strict Intent Interpretation）**：使用者給出「修」、「改」、「處理」等指令時，其授權範圍**嚴格限定於本地程式碼編輯與修復**。嚴禁將其推論為關閉既有 PR、放棄分支、建立替代 PR 或執行其他生命週期操作。
- **嚴禁擅自關閉或廢棄 PR（PR Lifecycle Red Line）**：既有 PR 除非使用者在對話中以明確字眼要求（例如「關閉 PR」、「close PR」、「放棄 PR」），否則**嚴禁自主執行 `gh pr close` 或廢棄分支**。CI 失敗、靜態分析報錯、Reviewer 反饋一律在原分支追加修復 commit。
- **外部變更操作零容忍自主執行**：嚴禁自主執行未經授權的外部變更指令（包括但不限於 `gh pr close`、`gh pr edit`、`gh pr merge`、`git push --delete`、`git push --force`）。
- 每次外部寫入前，先列出「使用者授權涵蓋的精確操作」與「即將執行的單一操作」；未涵蓋的下一步必須停下來詢問。
- **外部供應商選型閘門**：能力需求不得自行推導成具名供應商決策。例如「需要 publicly trusted code signing」只定義能力，不代表 Azure Artifact Signing、SignPath、DigiCert 或任何其他服務已被選定。凡是要在 repo、workflow、文件或 secrets/variables 中新增或綁定具名雲端服務、簽章供應商、憑證平台、付款帳號或第三方整合，必須先列出候選方案與影響，並取得使用者對該**供應商本身**的明確選擇；一般的「ok／開始／繼續」不得被解讀為新的 provider 選型授權。未選定 provider 時，只能實作 provider-neutral contract，或維持該能力 disabled / fail-closed。
- 授權操作失敗而需要新增分支、PR、合併或改 workflow 才能繼續時，必須停下回報證據，不得自行升級處理範圍。
- 使用者表示反對或撤回授權後，立即停止；不得自行 revert、刪除、取消 workflow 或 force-push 進行清理。
- **推送前本機實測閘門（Local Verification Prior to Push）**：在請求授權推送分支（`pr_tool.py push`）或建立 PR 之前，必須先主動協助使用者於本機編譯、安裝 MSIX 套件並啟動測試（`powershell -ExecutionPolicy Bypass -File scripts/build_msix.ps1` → `powershell -ExecutionPolicy Bypass -File scripts/reinstall_msix.ps1 -Launch`），讓使用者能親自在本機進行實測與確認；未經詢問使用者本機驗證與測試前，絕不可倉促推送分支或建立 PR。
- **Preflight steps**：每次外部操作前，必須：（1）引用或摘要使用者授權並列出涵蓋的操作；（2）檢查當前目標（repository、branch、tag、PR、workflow、release）；（3）若下一步操作未被明確涵蓋則停下詢問；（4）每次只執行一個授權操作，回報結果後再考慮下一個。

## 0.1 PDF 翻譯審核產物規則

要求使用者審核 PDF 翻譯時，只能提供由實際設定的翻譯供應商在目標語言中產出的 PDF。identity、synthetic-cjk、英文來源 PDF、版面診斷和其他測試引擎輸出僅為內部測試檔案，絕不可作為可審核的翻譯結果呈交。若真實供應商尚未成功完成，應聲明目前尚無可審核的翻譯 PDF。

## 0.2 Microsoft Store Ingestion API 生命週期與狀態定義

Microsoft Ingestion API 操作高度非同步。不要信任暫態 HTTP 回應成功碼或簡單的狀態字串輸出，必須驗證 Microsoft Partner Center 內的實際狀態。

### A. CommitStarted 陷阱（關鍵）
* 含義：當 API 收到 POST .../commit 請求時，立即回應 202 Accepted 並將 submission 狀態設為 CommitStarted。這不代表應用程式已進入認證。
* 背景處理：Microsoft 後端會排隊處理複製套件檔案、分發在地化 CDN 螢幕截圖和執行靜態二進位掃描。
* 危險：若背景處理失敗，submission 會靜默停留在 CommitStarted 或回退為 PendingCommit（Draft）。
* 真正認證狀態：submission 只有在狀態變更為 Certification 時才正式提交人工審查。

### B. 提交前的預防檢查清單
1. 關鍵字上限：每個 listing 物件最多 7 個關鍵字。遞迴清理整個 JSON payload 中的 Keywords 和 keywords。
2. 螢幕截圖完整性：每個活躍 listing 容器至少包含 1 張螢幕截圖。0 張截圖會導致 submission 停留在未完成。
3. 繁體中文映射：zh-tw listing 必須使用 `docs/store/StoreListing_ZH.md` 列出的 `tw-*.png`。

### C. 處理 API Gateway 逾時（HTTP 502/504）
* Microsoft Dev Center Ingestion API 在大型 metadata 更新時容易發生 gateway 逾時。
* 處理策略：使用指數退避重試（15s -> 30s -> 60s -> 120s），連線逾時設定至少 180 秒。
* 驗證：PUT 或 POST 逾時後，必須重新查詢應用程式狀態再決定是否重試。

## 1. Git 完整性
- **禁止 Nuke-and-Pave**：嚴禁刪除舊檔案再新增同名檔案。改名必須使用 `git mv`。
- **Enforcement-file references**：Commit/PR 規範的權威執行點為 `.github/workflows/policy.yml`（CI）與 `scripts/hooks/commit-msg`（本地 hook，透過 `scripts/install-hooks.sh` 安裝）；人類可讀參考為 `docs/development/local_build_notes.md`。type/scope allowlist 必須在所有位置保持同步。
- **禁止 fixture Git 身分進入專案歷史**：`scripts/hooks/commit-msg` 會拒絕 effective `user.email` 落在保留的 `.invalid` 網域（例如 `fixture@clickra.invalid`）。測試 fixture 只能在自己的 throwaway repository 內設定假身分；不得把 fixture 的 `user.name`／`user.email`／`commit.gpgsign` 寫到 Clickra shared `.git/config`。
- **原子化提交（Atomic Commits & Domain Isolation）**：一個 Commit 只做一件事。嚴禁將多個不相干的邏輯修改（如版號同步、工作流修改、規則更新、跨子系統修復）合併到同一個 Commit 中。嚴禁跨領域混雜提交（例如 `scripts/` 工具修復、`src/` 核心/相容性修改與 `tests/` 測試守衛不得打包在同一 Commit）。嚴禁無差別整批暫存（禁止 `git add -A` 或 `git add .`），必須明確指定檔案路徑（如 `git add <特定檔案>`；同一檔案內用 `git add -p` 只暫存相關 hunks）並分開提交，確保每個 Commit 異動內容最小化且語意單一。**可獨立還原（Revert Independence）**：若兩個修改針對不同的 review finding、靜態分析規則，或屬於可各自獨立 revert 而不影響對方的層（例如邏輯修正 vs 註解清理、工具腳本 vs 核心架構），必須分開提交。
- **PR review thread comment prohibition & mandatory closure protocol**: Never create, reply to, edit, repost, or delete GitHub PR review/conversation comments, and do not use comments to announce a fix. Whenever `pr_tool.py verify` reports unresolved review threads (`ready: false`), the agent must NEVER declare the PR as passed or clean. Review threads never resolve automatically; after pushing verified fixes and verifying CI is green, the agent must immediately and proactively list every open thread (whether active or outdated), cite the commit that fixed it, and explicitly request user authorization to resolve that thread ID via `pr_tool.py resolve` — never wait for the user to notice or remind about open threads. Only after a verified fix and explicit authorization for the exact thread-resolution operation may an agent call GraphQL `resolveReviewThread`; if unresolved or uncertain, report locally and stop. This rule overrides conflicting historical examples in PR skills.
- **分支命名政策 (Branch Naming Policy)**：分支名稱必須遵循 `prefix/suffix` 結構，嚴格由 `scripts/branch_policy.py` 與 CI 門禁檢核：
  1. **允許前綴與語意規範 (Allowed Prefixes & Intent)**：`feat`, `feature`, `fix`, `refactor`, `hotfix`, `chore`, `docs`, `test`, `perf`, `style`。
     - `hotfix/`：線上緊急修復或封裝缺失補編（強制要求遞增版本號）。
     - `feat/`, `feature/`：新增功能。
     - `fix/`：既有功能缺陷修復。
     - `refactor/`：架構與內部重構（不改行為）。
     - `chore/`：內部工具、linter、設定等免發布維護。**鐵律**：`chore/` 嚴禁遞增 `Directory.Build.props` 或發布版本包，違者由 preflight 直接阻擋。
     - `docs/`, `test/`, `perf/`, `style/`：文檔、測試、效能、格式。
  2. **後綴單詞數限制**：後綴以連字號 `-` 分隔，**嚴格限制為 2 至 3 個英文單詞**（例如 `feat/batch-export`、`refactor/usecase-options`、`fix/startup-crash`）。
  3. **後綴字元長度限制**：後綴長度（不含前綴與斜線）**嚴禁超過 25 個字元**。
  4. **嚴禁內容**：嚴禁包含版本號（如 `v1.0.0`）、嚴禁包含 PR 序號或過渡標記（如 `-pr1`、`post-nine`、`phase-1`）、嚴禁使用模糊空泛詞（`cleanup`、`updates`、`misc`）、嚴禁複合多主題串接、嚴禁在後綴重複前綴。
  5. **禁止把分支當成單一 Commit 拆細（No Over-Splitting）**：同一目標且同性質的多批工作（例如同一份測試計畫下的各批測試、同一功能的連續子步驟）必須留在**同一個分支**、以多個 atomic commits 區分，嚴禁每小批就另開新分支或 PR；只有在語意類型或影響層面確實不同時（例如 `test/...` 與 `chore/...`）才另開分支。
  6. **開分支前先報名稱與字元數（Pre-Branch Agreement）**：建立或推送任何分支前，必須先在對話中明確報出預計的分支名稱與後綴字元數。
- **Guarded GitHub inspection and publication**: Use `python scripts/pr_tool.py` as the default agent entry point. `prepare` runs lightweight policy preflight, `sync` fetches `origin` (with optional `--prune`) and fast-forwards local `main` via `process_guard` when on clean `main` (or updates `origin/main` only when on another branch), `push` previews by default and performs one branch push only after fresh, explicit user approval plus exact `--authorize`, `create` separately previews/authorizes creation of exactly one PR, and `verify` checks remote HEAD, required CI, review threads and SonarQube issues together (do not routinely run `gh pr checks` after `verify`). `diagnose` retrieves failure details. `ready` remains an optional full local gate when no push follows; do not invoke `ready` immediately before an approved push because `push` executes the full versioned hook. If a temporary PR body was lost, recover it with `pr_tool.py body <PR> --output <new-file>` before `push` instead of invoking `gh pr view`. The lower-level `gh_guard.py` remains the read-only guard. Direct `gh`/GraphQL or manual push is an exceptional diagnostic/fallback only when the high-level wrapper cannot perform the operation (identify the missing diagnostic capability and record the reason; being read-only does not automatically justify bypassing `pr_tool.py`). Neither authorization flags nor these cooperative wrappers establish credential isolation or prove user consent.
- **PR publication gate**：不得從 stale historical/stacked base 直接 push/open PR。若本輪工作有 active rollout/publication plan，其 canonical PR gate 是唯一流程權威，本文件不複製另一套步驟；至少必須在公開 PR 前 fresh fetch `origin/main`、依該 gate 只重建本 PR 自己的 scope/range、完成 required validation，並在 push/open PR 前再次確認 remote main 沒有前進。若 main 已前進，先重新 rebuild/revalidate，不得先開 PR 再補 base。
- **Public PR 禁止隨意改寫 history**：branch 一旦已 push 並建立 public PR，後續預設只能用 normal fast-forward push 加新的 atomic follow-up commits。不得只為了整理 commit history、壓縮 commits、移除已公開但無害的中間過程、讓 PR 看起來更乾淨，或避免一顆 revert/fixup commit，就 force-push 改寫已公開 history。
- **Force push 只作最後手段**：只有在不改寫 history 就無法安全完成該 PR 時才可考慮，例如已公開 commit 含敏感資料、不應繼續存在的大型 binary/history 污染、branch ancestry/base 已損壞且普通 follow-up/revert/merge 無法恢復正確 PR，或其他能明確證明「不用 rewrite 就過不了」的情況。一般 review finding、錯誤判斷、scope 收斂、commit 不夠漂亮，都優先用新的修正/revert commit處理。
- **Force push 前置條件**：若 public PR 確實非 history rewrite 不可，必須先在對話中說明為何 normal follow-up / revert 不足、確認 remote 沒有他人的新 commits、取得使用者對該次 rewrite 的明確授權，且只允許 `git push --force-with-lease`，禁止裸 `--force`。rewrite 後必須重新跑完整 PR validation / CI，舊 head 的任何綠燈不得沿用。`--force-with-lease` 只是最低安全機制，不是 force 的授權理由。
- **Commit 訊息格式規範**：每個 Commit 訊息必須符合本地 Commit Hook 與 CI policy 的格式限制：
  1. Header 必須遵循 `type(scope): subject` 或 `type: subject`，長度必須小於等於 72 字元，不可用句號結尾；若使用 scope，必須使用 allowlist 中有意義的範圍。
  2. 允許的 `type` 包括：`feat`, `fix`, `refactor`, `docs`, `test`, `chore`, `style`, `perf`, `security`。
  3. 允許的 `scope` 包括：`cli`, `core`, `shell`, `msix`, `docs`, `ci`, `deps`, `store`, `agent`。
  4. Body 必須與 Header 留空一行，且必須是以英文寫成的編號列表並以 `1. ` 開頭（例如：`1. Add helper method.`）。
- **版本號同步與 PR 門禁 (Auto-Tag-Release)**：依據 `pr_preflight.py` 與 CI (`.github/workflows/ci.yml`) 的自動發布架構，凡是有修改 `src/` 或 `packaging/` 影響發布二進位內容的 PR，**必須在該 PR 內直接執行版號遞增**（透過 `scripts/bump_version.ps1`，不可停留在遠端已釋出的 Tag 版本），並同步更新 manifests、`CHANGELOG.md` 及 `StoreListing_*.md`。純文件、腳本或 CI 工具修改則不強制升版。版本格式與同步 surfaces 以 `docs/development/release/release_guideline.md` 為準。
- **禁止未授權升版**：嚴禁在未經使用者明確同意前自行決定升版類型。任何版號變更——包括執行 `scripts/bump_version.ps1` 的級別（Major / Minor / Patch）——都必須先在對話中向使用者說明升版理由與影響範圍，取得明確授權後方可執行。若使用者未表態，一律視為不同意，不得擅自升版。
- **PR 描述格式與發布文字把關**：PR body 與 commit body 是兩套不同規則；必須使用 `.github/pull_request_template.md`。PR 必須包含簡潔的 `Summary` / `Changes` / `Validation` 以及包含六大面向的 `Review Checklist`。不得把 provenance refs、commit-hash ledger、ancestry math、逐 job CI 流水帳或 rollout policy narration 塞進 PR body。`.github/workflows/release.yml` 是從 `docs/store/StoreListing_EN.md` 的「What's new in this version」區段取文字作為 GitHub Release notes（與 Store 英文新功能一份兩用），而不是使用 PR body。
- **發布文字定稿與對照紅線**：版號可以早升，但三份對外文字（PR 內文、`CHANGELOG.md` 當前版本區段、5 個語系的 `docs/store/StoreListing_*.md`「What's new」）的定稿是「轉為正式 PR 之前」的固定步驟；轉正式前必須重跑發布文字檢查（N1–N6）。說明文字只寫改了什麼，不得保證未變更的範圍（例如「維持不變」「不受影響」）。回報「可以合併」之前，必須實際讀過 PR 內文、`CHANGELOG` 當前區段與 5 個語系的「What's new」，與該 PR 的 `feat`／`fix` commit 清單逐項對照，並在回報中寫出對照結果。
- **升版確認紅線**：升版類型（Major／Minor／Patch）必須單獨向使用者提出並取得同意，不得與推送、開 PR 等其他授權合併在同一次確認中。提出版本號之前，必須先對照使用者已定下的版本條件（例如「某版本之前必須完成某事」）；有衝突時先指出衝突，再請使用者決定。
- **本機安裝版本確認紅線**：本機打包安裝（`build_msix` → `reinstall_msix`）所用的版本必須是已確定的版本；版本尚未經使用者單獨確認時，不得建置並安裝到使用者的電腦，因為 MSIX 已安裝的高版本無法直接降回。
- **PR 標題規範**：PR 標題必須使用一般人能理解的描述性文字（例如 `refactor(cli): split dashboard event handlers`），嚴禁寫 roadmap 代號（如 `R1-3`）、內部編號或只有專案成員才懂的術語；roadmap 編號一律放在 milestone/labels 中，不得出現在標題或 body 開頭。標題同樣須符合 policy 的 `type(scope): subject` 格式與 72 字元限制。
- **CI 自動打標發布與分支規範**：PR 合併至 `main` 後，CI（`auto-tag-release` job）會自動檢查版本號；若為尚未建立的新版本，CI 會自動建立 `vX.Y.Z.0` Tag 並觸發 `release.yml` 執行打包與商店上架。因此無須再手動切換 release-preparation 分支或手動推送 Tag。嚴禁直接 push 到 `main` 分支。

## 2. 代碼穩定性
- **增量修改 (Incremental Only)**：優先保留原始代碼結構。若要「重構」，必須先在對話中向使用者說明重構理由與覆蓋範圍。
- **語系優先 (Localization)**：介面與處理器訊息嚴禁硬編碼 (Hardcode) 於 C# 或 AXAML 中。所有介面與核心文案須遵循 [ui_writing_guide.md](../docs/specs/ui_writing_guide.md) 並維護於五語系資源檔（`src/Clickra.Core/Resources/Locales/*.json` 與 `Clickra.Desktop` 在地化資源）。
- **動態路徑**：在 Shell Extension 中存取外部資源（如圖標、執行檔）時，必須使用 `ShellUtils` 獲取執行期路徑，嚴禁假設檔案位於 `%LocalAppData%`。
- **本地驗證**：修改 CLI 或核心邏輯後，須執行 `dotnet run --project src/Clickra.CLI -- [command]`、`tests/Clickra.Core.Tests` 與 `tests/Clickra.Desktop.Tests` 檢查輸出與測試；修改封裝邏輯後，須執行 `scripts/build_msix.ps1` 與 `scripts/reinstall_msix.ps1 -Launch` 驗證安裝套件。CI 會強制執行覆蓋率門檻（`scripts/measure_coverage.ps1 -CheckThresholds`）。
- **測試現況同步**：新增功能、修復 bug 或調整 CI 覆蓋率門檻時，必須同步更新 [docs/development/testing_status.md](../docs/development/testing_status.md)。
- **ROADMAP 功能帳本規則**：[docs/ROADMAP.md](../docs/ROADMAP.md)（見開頭「文件角色」與「里程碑規則」）為單一功能帳本，每個功能一個固定編號（`F1` 介面／操作、`F2` 轉檔／處理能力、`F3` 診斷／維護／引擎、`F4` PDF 無障礙、`R1` 重構／測試／工具），記錄完成版本與各階段狀態；已完成或已移除的功能不刪除（已移除者加註移除版本）、編號不重用、不跳號；精簡只縮短敘述、不減少項目。除 `docs`/`chore`/`release`/`hotfix`/`deps` 標籤外，每個 PR 必須掛一個存在於 `ROADMAP.md` 的里程碑（PR 標題不寫編號），且該里程碑未完成時必須在同一個 PR 更新 `ROADMAP.md`；新編號須符合三條件並先提議獲使用者同意後才使用。
- **品質問題立即記錄**：發現品質/效能問題（靜態分析如圈複雜度、誤報、指標異常）但本次不改程式碼時，必須立即記錄到 `docs/ROADMAP.md` 的技術債清單並隨當次改動一起提交。條目須載明受影響檔案/方法、目前複雜度或發現細節、日期與延後原因，讓下次開分支可直接接手；工具誤報（如對 `volatile` 或執行期變動欄位建議 `readonly`）如實標記，不得為遷就工具而改寫可用程式碼。
- **靜態分析抑制規範（No Abuse of SuppressMessage）**：嚴禁為了繞過靜態分析門禁而對可重構的程式碼（例如 `S3776` 認知複雜度、`S107` 參數過多、`S1192` 重複字串）加上 `[SuppressMessage]` 或 `#pragma warning disable`；這類問題必須透過拆出輔助函式、參數物件（record/struct）或常數實際重構解決。只有明確屬於工具誤報或框架／Native Interop 結構限制（例如 Avalonia XAML 繫結必須使用執行個體屬性 `S2325`、`avares://` 內嵌資源 URI `S1075`、Native Interop `unsafe`/生命週期指標 `S6640`/`S1450`），才允許加上 `[SuppressMessage]` 並註明具體理由。
- **PR 靜態分析與審查留言清零（Zero Leftover Debt per PR）**：每個 PR 必須在合併前清完自己引入的所有靜態分析問題、重複程式碼與審查留言，不得以登記技術債的方式延後；確實無法在該 PR 解決者，須先取得使用者明確同意。
- **分析工具問題清單完整性**：回報任何分析工具（SonarCloud、DeepSource 等）的問題清單時，必須完整取得全部項目（含分頁）後才能回報，不得以「只看得到前幾筆」作結。
- **外部分析服務統一入口與真實瀏覽器原則**：外部分析服務的結果一律透過 `pr_tool` 取得；工具取不到時先修工具，不得以未經驗證的理由（例如「需要登入」）回報無法取得。讀取第三方網站時只能由真實瀏覽器載入頁面，不得偽造請求、標頭、Cookie 或 CSRF 權杖。

## 3. 命名規範
- **方法命名**：遵循 verb-noun 模式，如 `GetLogicalWidth`、`ProcessFile`、`ValidateExtensions`。
- **屬性命名**：使用 PascalCase，如 `_dpiScale`、`_activeTab`。
- **常數命名**：Win32 P/Invoke 與常數保持在所屬基礎設施或 Shell 類別內（以 PascalCase 命名，如 `SemFailCriticalErrors`）。
- **色彩常數**：依賴來源檔案類型治理（見第 4 節）與桌面端主題樣式資源（`src/Clickra.Desktop/Styles/`），不另設寫死色彩常數檔。
- **檔案命名**：Partial class 使用 `ClassName.Part.cs` 格式，如 `TestSuite.ConvertFlow.cs`。
- **避免單字元變數**：在長方法中使用描述性名稱，如 `inputLabelW` 而非 `w1`。

## 4. 架構規則
- **架構權威**：current component / packaging / execution-path architecture 只以 `docs/architecture/spec/clickra_architecture.md`（或 `docs/architecture/`）與實際 project/workflow/manifest 為準；不要從本文件維護第二份「三層架構」摘要。`Clickra.Core` 持有共享轉換/儲存契約，`Clickra.Desktop`、`Clickra.CLI`、`ClickraLauncher`、`ClickraShell` 的邊界依 architecture document。
- **Partial Class 拆分**：大檔案按功能拆分，每個 partial class 檔案職責單一。
- **Processor 繼承**：單一檔案處理繼承 `SingleFileProcessorBase`，多檔案處理繼承 `MultiFileProcessorBase`。
- **視覺與色彩治理**：見 [§7 視覺與色彩治理](#7-視覺與色彩治理)。

## 5. 溝通協議
- **禁止自主 Push**：除非使用者明確下達 `/auto_commit` 或 `git push` 指令，否則禁止推送。
- **Diff 摘要**：在結束 turn 之前，若有變動，必須簡述受影響的檔案與變動行數。

## 6. 問題解決策略
遇到錯誤、阻礙或反覆失敗時：
- **禁止暴力嘗試**：不要在不理解系統的情況下反覆換方法嘗試。每一次失敗的隨機嘗試都不會讓你更接近答案。
- **先觀察機制**：停下來，讀錯誤訊息、讀相關原始碼、讀文件。理解它**為什麼**失敗，再動手修。
- **歸一化問題**：把問題縮到最小的可驗證單元。例如：先用最簡單的輸入測試 API 有沒有回應，確認基本機制能運作後，再處理完整需求。
- **自我覺察**：問自己「我是在解決問題，還是在嘗試各種隨機解法？」前者有觀察，後者只有試驗。
- **完整方法論與案例**：見 [problem_solving.md](problem_solving.md)（別暴力嘗試、歸一縮放構造法與對比案例）。

## 7. 視覺與色彩治理

- **100% 來源檔案驅動原則（Source File-Driven Policy）**：Clickra 的所有命令色彩配置、卡片邊框、hover 光暈與歷史標籤，必須 100% 嚴格源自「輸入來源檔案類型」（`ConvertCommandMetadata.GetFileTypeForCommand`），絕不依目標輸出、動作分類或任意樣式決定。
- **來源領域色彩對照表**：
  - `Word`（`.doc`, `.docx`）→ Word 經典藍（`#0078D4`）
  - `Excel`（`.xls`, `.xlsx`）→ Excel 經典綠（`#107C41`）
  - `PowerPoint`（`.ppt`, `.pptx`）→ PPT 亮橘色（`#D83B01`）
  - `Markdown`（`.md`）→ Markdown 官方深紫（`#6048A4`）
  - `Image`（`.png`, `.jpg`, `.webp`, `.heic`, `.gif` 等）→ 相片青碧色（`#00828C`）
  - `PDF`（`.pdf`）→ PDF 冷靜石墨藍灰（`#475569`）
  - `Text`（同一個動作適用 Word、純文字、Markdown 與字幕，例如簡繁轉換）→ 中性灰（`#5C5C5C`）
- **Strict Invariant（硬性架構守門約束）**：任何命令不得繞過此對照表；圖示、卡片選取框、hover 光暈與歷史標籤必須與此來源驅動色票保持 100% 同步。全數註冊指令由測試守衛 `TestCommandTagColorsFollowSourceFileGovernance` 自動稽核，任何試圖覆寫個別指令顏色的代碼變更將在 CI 與本地測試中被直接阻擋。
