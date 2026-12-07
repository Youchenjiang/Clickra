# ⚡ Clickra 專案行為準則 (AI Agent 專用)

> **文件定位**：本檔為 Clickra AI Agent 規範的唯一權威完整版；根目錄 [AGENTS.md](../AGENTS.md) 為入口與紅線摘要。新增或修改規則一律先改本檔，再視是否為紅線於 `AGENTS.md` 補一行摘要與章節連結；兩者不一致時以本檔為準。

## 0. 授權閘門（每次對話必須先套用）

- 只讀檢查預設允許；本地檔案修改只有在使用者要求修改時才允許。
- 建立/切換/刪除分支、commit、push/force-push、建立/修改/合併/關閉 PR、resolve review thread、建立/修改/刪除 release、dispatch/rerun/cancel workflow，以及 Microsoft Store/Partner Center 寫入，都必須在**當次對話**取得對應的明確授權。
- 授權是逐項的，不可推論擴張。例如「force-push `v3.6.3.0` tag」只授權該 tag 操作，不授權開分支、開 PR、改 workflow、合併 PR 或提交商店。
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
3. 繁體中文映射：zh-tw listing 必須正確映射 tw1.png/tw2.png。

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
- **Guarded GitHub inspection and publication**: Use `python scripts/pr_tool.py` as the default agent entry point. `prepare` runs lightweight policy preflight, `push` previews by default and performs one branch push only after fresh, explicit user approval plus exact `--authorize`, `create` separately previews/authorizes creation of exactly one PR, and `verify` checks remote HEAD, required CI, review threads and SonarQube issues together (do not routinely run `gh pr checks` after `verify`). `diagnose` retrieves failure details. `ready` remains an optional full local gate when no push follows; do not invoke `ready` immediately before an approved push because `push` executes the full versioned hook. If a temporary PR body was lost, recover it with `pr_tool.py body <PR> --output <new-file>` before `push` instead of invoking `gh pr view`. The lower-level `gh_guard.py` remains the read-only guard. Direct `gh`/GraphQL or manual push is an exceptional diagnostic/fallback only when the high-level wrapper cannot perform the operation (identify the missing diagnostic capability and record the reason; being read-only does not automatically justify bypassing `pr_tool.py`). Neither authorization flags nor these cooperative wrappers establish credential isolation or prove user consent.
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
- **PR 描述格式**：PR body 與 commit body 是兩套不同規則；必須使用 `.github/pull_request_template.md`。PR 必須包含簡潔的 `Summary` / `Changes` / `Validation` 以及包含六大面向的 `Review Checklist`。tag-triggered release workflow 會使用合併後的 PR body 作為 GitHub Release notes，因此請確保內容具備 public-facing、簡潔、聚焦整版變更的特性。不得把 provenance refs、commit-hash ledger、ancestry math、逐 job CI 流水帳或 rollout policy narration 塞進 PR body。
- **PR 標題規範**：PR 標題必須使用一般人能理解的描述性文字（例如 `refactor(cli): split dashboard event handlers`），嚴禁寫 roadmap 代號（如 `R1-3`）、內部編號或只有專案成員才懂的術語；roadmap 編號一律放在 milestone/labels 中，不得出現在標題或 body 開頭。標題同樣須符合 policy 的 `type(scope): subject` 格式與 72 字元限制。
- **CI 自動打標發布與分支規範**：PR 合併至 `main` 後，CI（`auto-tag-release` job）會自動檢查版本號；若為尚未建立的新版本，CI 會自動建立 `vX.Y.Z.0` Tag 並觸發 `release.yml` 執行打包與商店上架。因此無須再手動切換 release-preparation 分支或手動推送 Tag。嚴禁直接 push 到 `main` 分支。

## 2. 代碼穩定性
- **增量修改 (Incremental Only)**：優先保留原始代碼結構。若要「重構」，必須先在對話中向使用者說明重構理由與覆蓋範圍。
- **語系優先 (Localization)**：介面與處理器訊息嚴禁硬編碼 (Hardcode) 於 C# 或 AXAML 中。所有介面與核心文案須遵循 [ui_writing_guide.md](../docs/specs/ui_writing_guide.md) 並維護於五語系資源檔（`src/Clickra.Core/Resources/Locales/*.json` 與 `Clickra.Desktop` 在地化資源）。
- **動態路徑**：在 Shell Extension 中存取外部資源（如圖標、執行檔）時，必須使用 `ShellUtils` 獲取執行期路徑，嚴禁假設檔案位於 `%LocalAppData%`。
- **本地驗證**：修改 CLI 或核心邏輯後，須執行 `dotnet run --project src/Clickra.CLI -- [command]`、`tests/Clickra.Core.Tests` 與 `tests/Clickra.Desktop.Tests` 檢查輸出與測試；修改封裝邏輯後，須執行 `scripts/build_msix.ps1` 與 `scripts/reinstall_msix.ps1 -Launch` 驗證安裝套件。CI 會強制執行覆蓋率門檻（`scripts/measure_coverage.ps1 -CheckThresholds`）。
- **測試現況同步**：新增功能、修復 bug 或調整 CI 覆蓋率門檻時，必須同步更新 [docs/development/testing_status.md](../docs/development/testing_status.md)。
- **品質問題立即記錄**：發現品質/效能問題（靜態分析如圈複雜度、誤報、指標異常）但本次不改程式碼時，必須立即記錄到 `docs/ROADMAP.md` 的技術債清單並隨當次改動一起提交。條目須載明受影響檔案/方法、目前複雜度或發現細節、日期與延後原因，讓下次開分支可直接接手；工具誤報（如對 `volatile` 或執行期變動欄位建議 `readonly`）如實標記，不得為遷就工具而改寫可用程式碼。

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
- **視覺與色彩治理（Visual & Color Governance）**：Clickra 的命令色彩配置 100% 源自輸入來源檔案類型（`ConvertCommandMetadata.GetFileTypeForCommand`），絕不依目標輸出、分類或任意樣式決定：
  - `Word`（`.doc`, `.docx`）-> Word Blue（`#0078D4`）
  - `Excel`（`.xls`, `.xlsx`）-> Excel Green（`#107C41`）
  - `PowerPoint`（`.ppt`, `.pptx`）-> PPT Bright Orange（`#D83B01`）
  - `Markdown`（`.md`）-> Markdown Purple（`#6048A4`）
  - `Image`（`.png`, `.jpg`, `.webp`, `.heic`, `.gif`）-> Photo Teal（`#00828C`）
  - `PDF`（`.pdf`）-> PDF Slate Blue-Grey（`#475569`）
  - **Strict Invariant**：任何命令不得繞過此對照表；圖示、hover 光暈、卡片選取框與歷史標籤必須與此來源驅動色票保持 100% 同步。架構守衛 `TestCommandTagColorsFollowSourceFileGovernance` 會在 CI 強制檢查。

## 5. 溝通協議
- **禁止自主 Push**：除非使用者明確下達 `/auto_commit` 或 `git push` 指令，否則禁止推送。
- **Diff 摘要**：在結束 turn 之前，若有變動，必須簡述受影響的檔案與變動行數。

## 6. 問題解決策略
遇到錯誤、阻礙或反覆失敗時：
- **禁止暴力嘗試**：不要在不理解系統的情況下反覆換方法嘗試。每一次失敗的隨機嘗試都不會讓你更接近答案。
- **先觀察機制**：停下來，讀錯誤訊息、讀相關原始碼、讀文件。理解它**為什麼**失敗，再動手修。
- **歸一化問題**：把問題縮到最小的可驗證單元。例如：先用最簡單的輸入測試 API 有沒有回應，確認基本機制能運作後，再處理完整需求。
- **自我覺察**：問自己「我是在解決問題，還是在嘗試各種隨機解法？」前者有觀察，後者只有試驗。

## 7. 問題解決方法論：別暴力嘗試

> 一段可以貼進 Clickra agent 規則的行為規則。

### 可直接套用的規則

遇到問題時：
1. 不要立即嘗試修復。失敗的嘗試不會讓你更接近答案，只是消耗 token。
2. 先停下來，讀錯誤訊息、讀原始碼、讀文件，理解系統為什麼這樣運作。
3. 把問題縮到最簡單的形式（像 base case），先讓最小單元跑通，再往上堆疊。
4. 問自己：「我是在解決問題，還是在嘗試各種隨機解法？」

### 核心心法

**難題求一，得一求全。**

遇到問題時，不要急著嘗試解法。先把問題縮到最簡單的形式，看懂它的運作機制，再回來解決原本的問題。

### 為什麼你會卡住

想像你被關在一個黑箱裡，外面的人叫你「把開關打開」。你不知道箱子裡有什麼，所以你開始亂摸——碰到一個按鈕就按，碰到一條線就拉。每次失敗，你就換一個地方試。

這就是暴力嘗試的本質：**你在跟一個你不理解的系統搏鬥**。你假裝它有某種結構，但你從來沒有驗證過。

每一次失敗的嘗試都不是「接近答案一步」，而是「又一次在黑暗中摸索」。你沒有獲得任何關於系統運作方式的資訊，只是消耗了時間和 token。

真正該做的是：**先把箱子打開，看看裡面的齒輪怎麼轉。**

### 正確的思維模式

#### 類比一：物理學家的單位脈衝

工程師面對複雜的訊號系統，不會直接把完整訊號丟進去測試。他們會先丟一個「單位脈衝」——一個最簡單、瞬間的輸入。因為單位脈衝的反應能告訴你系統的全部特性。

你在解問題時也是一樣：不要一開始就丟完整需求進去試，先找到那個「單位脈衝」——問題的最簡單形式。

#### 類比二：程式設計師的 Base Case

寫遞迴的人一定知道 base case。如果沒有 base case，遞迴就會無限展開直到爆掉。你不會說「我先隨便跑幾次看看會不會停」；你會先定義最簡單的情況下答案是什麼。

遇到問題時也是一樣：**先把參數設為最小值，看看會發生什麼。**

#### 類比三：最小可驗證單元

寫測試的人知道單元測試的價值。不要先寫整合測試再看著它失敗；先把最小功能單位驗證通過，確認它真的能運作，再往上堆疊。

遇到問題時：**找到那個最小的、可以獨立驗證的單元，先讓它跑通。**

### 你該問自己的問題

不是指令，是幫助你看見自己在做什麼：

- **「我有真正理解過這個系統嗎？」** 還是我只是在嘗試各種隨機解法？
- **「如果我把問題縮到最小，我能看到什麼？」** 那個最簡單的形式長什麼樣？
- **「我是在嘗試解決問題，還是在嘗試各種隨機解法？」** 兩者的差別在於：前者有觀察，後者只有試驗。

### 對比案例

**問題**：你的 agent 嘗試呼叫某個 API，每次都失敗。

**暴力嘗試**：
1. 嘗試不同的 endpoint → 失敗。
2. 嘗試不同的參數格式 → 失敗。
3. 嘗試加上 header → 失敗。
4. 嘗試換一個 API → 失敗。
5. 結論：「這個框架真難用」。

**歸一縮放構造法**：
1. 停下來，不要嘗試新的 API 呼叫。
2. 問自己：這個框架的 API 呼叫機制是什麼？去讀文件或原始碼。
3. 發現它需要先初始化 session，所有呼叫都要帶上 session token。
4. 先用最簡單的請求驗證 session 機制能運作。
5. 確認理解後，把這個邏輯套用到原本的需求。
6. 結論：「原來如此，我之前根本不知道它需要 session。」

差別不在於最後有沒有解決問題，而在於第二種方式讓你獲得了關於系統的知識。下次遇到類似問題，不需要再從頭摸索。

---

## 視覺與色彩治理紀律（Visual & Color Governance Discipline - Non-negotiable）

- **100% 來源檔案驅動原則（Source File-Driven Policy）**：
  Clickra 的所有卡片色彩、邊框、光暈與歷史標籤，必須 100% 嚴格依賴「輸入來源檔案類型」（`ConvertCommandMetadata.GetFileTypeForCommand`）。絕對嚴禁依目標產出物、動作分類或個人隨機喜好填色。
- **來源領域專屬色彩定義**：
  - `Word`（`.doc`, `.docx`）➜ Word 經典藍（`#0078D4`）
  - `Excel`（`.xls`, `.xlsx`）➜ Excel 經典綠（`#107C41`）
  - `PowerPoint`（`.ppt`, `.pptx`）➜ PPT 亮橘色（`#D83B01`）
  - `Markdown`（`.md`）➜ Markdown 官方深紫（`#6048A4`）
  - `Image`（`.png`, `.jpg`, `.webp`, `.heic`, `.gif` 等）➜ 相片青碧色（`#00828C`）
  - `PDF`（`.pdf`）➜ PDF 冷靜石墨藍灰（`#475569`）
- **硬性架構守門約束**：
  全數 20 項指令皆由測試守門 `TestCommandTagColorsFollowSourceFileGovernance` 自動稽核。任何試圖覆寫個別指令顏色的代碼變更將在 CI 與本地測試中被直接阻擋。
