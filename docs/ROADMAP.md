# Clickra 發展規劃 (Roadmap)



**規劃週期**：2026 年 12 月起

本文件定義了 Clickra 後續的功能擴張與架構演進方向。

> **文件角色**：
> - **本文件是功能帳本**：每個功能一個固定編號（`[Fx-y]`／`[Rx-y]`），記錄完成版本與各階段狀態。
> - **只加註不刪除**：已完成的項目不刪除；已移除的功能加註移除版本，不刪除；編號不重用、不跳號。
> - **為什麼不只列未完成的**：早期功能沒有規格文件，`CHANGELOG.md` 依版本排列，只有這裡能依功能看到完整脈絡。
> - **精簡原則**：要精簡時，縮短敘述，不減少項目。
> - **非即時狀態權威**：本文件不是 live Git／PR／release／Store 狀態的權威來源。文中的版本、PR、日期、「目前」「最高優先級」等敘述若帶有時間背景，均視為該時間點的 planning snapshot；執行 branch、release 或 Store 操作前必須重新查目前 repository／GitHub／Store evidence 與當次 rollout governance。

> **里程碑對應**：各子項標題前的編號（如 `[F2-1] Word to PDF`）即 GitHub 里程碑，命名與 GitHub 一致。

> **里程碑規則**（與 `scripts/pr_preflight.py` 同步）：
> - 每個 PR 必須掛一個里程碑；標籤為 `docs`、`chore`、`release`、`hotfix`、`deps`（或 `dependencies`）者可免。
> - PR 掛的里程碑必須在本文件找得到。
> - 該里程碑在本文件仍是未完成（`[ ]`）時，該 PR 必須更新本文件（記錄進度或打勾）。
> - PR 標題不寫編號，編號只放在里程碑欄位。
> - 一份規格可以對應多個編號。

> **何時給新編號、何時歸在現有編號**：
> - **給新編號**（三項都成立）：(1) 有自己的目標，能用一句話說出做完是什麼樣子；(2) 可以獨立完成與發行，不需要等另一個項目；(3) 現有項目的標題都沒有涵蓋它。
> - **歸在現有編號底下當階段**：(1) 是朝該項目的目標前進的一步（做完後該項目離打勾更近）；(2) 是同一個功能的延伸、補強或後續階段；(3) 沒有該項目，它單獨存在沒有意義。
> - **不給編號也不加階段**：修 bug、文字調整、版面微調；PR 掛該功能的里程碑即可，必要時在該項補一行。
> - 新編號須先提議、經使用者同意後才使用。

> **系列的定義**：`F1` 使用者看得到的介面與操作方式；`F2` 新的轉檔或處理能力；`F3` 診斷、維護、轉檔引擎；`F4` PDF 無障礙；`R1` 使用者感覺不到變化的重構、測試、工具。

> **帳本編號與版本號是兩套標準**：版本號看「使用者多了什麼能力」（見 [release_guideline.md](development/release/release_guideline.md) 第 1 節），帳本編號看「是不是一個獨立追蹤的目標」，結果不一定一致。例如：主視窗排隊在版本上是 Patch（`4.0.1.0`），在帳本上是新項目 `[F1-18]`。

> **單一檔案原則**：本文件不拆成多個檔案；推送檢查與整潔度測試都以單一 `docs/ROADMAP.md` 為準。

## 目前待辦順序

依目前規劃順序執行（實際版本號於開 PR 時依 [release_guideline.md](development/release/release_guideline.md) 決定）：

1. **跨平台剩餘項目（規則為 4.2 之前完成）：已於 4.2.1.0 完成**（PR #281，2026-12-29 發布）：Intel Mac（`osx-x64`）、ARM64 Linux（`linux-arm64`）、macOS／Linux GIF 輸出、macOS HEIC／TIFF 支援；仍不做項目為 Linux HEIC（無相容授權方案）與 macOS 簽章（維持未簽章預覽），見下方 `[F1-17]` 與 [unix_arch_coverage_plan.md](specs/unix_arch_coverage_plan.md)。
2. **技術債清理（`refactor/tech-debt`）：已完成**：技術債表的 `D4`、`D5`、`D12–D21` 全部結案（2026-12-29），轉檔結果不變；同一分支另修正翻譯沒有使用當次所選服務的問題，以及發布流程的附件檢查。使用者另指示一併清完 SonarCloud 的 302 個與 DeepSource 的 42 個舊問題（`D29`、`D30`），並處理沒人呼叫的程式（`D31`）；架構圖仍是 3.x 版面，需在 Windows 重畫（`D32`）。
3. **Office 改走 COM（`refactor/office-com-direct`）：已於 4.2.3.0 發布（PR #284，2026-12-29）**：Word／Excel／PowerPoint 轉 PDF 與右鍵完成通知都不再啟動 PowerShell（見下方 `[F3-6]` 及 [office_com_direct_plan.md](specs/office_com_direct_plan.md) 第 5 節）。使用者已在自己的 Windows 上確認真正的 Office 轉檔正常（2026-12-29）；右鍵完成通知還沒確認。
4. **補測試與商店版缺檔（`refactor/test-seams`）：已完成**，發現的兩個問題中 `D34` 已修正，`D35` 待處理：
   - 補齊受測接縫：引擎狀態（PowerPoint 忙碌、沒有 Office 工具）、印表機來源、外部開啟、關閉視窗時的詢問都已可替換並補上測試（`refactor/test-seams`，見 [testing_status.md](development/testing_status.md) 第 2 節）；檔案挑選視窗在畫面的程式碼裡，仍不測。原本列在這裡的兩個無人呼叫的檔案已於 `refactor/tech-debt` 移除。
   - 商店版沒有附 `vcruntime140.dll`（`D33`）：已改為隨附，並在 CI 檢查。
5. **體積再裁剪與精簡視窗記憶體（`perf/smaller-package`，4.8.1.0）：已實作**：拿掉重複與用不到的程式碼，右鍵精簡視窗的記憶體跟著減少，功能、外觀與轉檔結果不變。字型維持原樣，會改變外觀或使用方式的做法另外列出（見 [package_size_plan.md](specs/package_size_plan.md)）。
6. **合併縮圖與預覽、功能圖示（4.0 延後的項目）**：整合共用頁面縮圖與放大預覽元件，並提升 16 px 與深色背景下的功能圖示識別度（詳見 [feature_icon_recognition_plan.md](specs/feature_icon_recognition_plan.md)）。這是 [4.0 上線前清單](specs/v4_cross_platform_master_plan.md) 第 12、14 項與原訂順序第 7 步，縮小 4.0 範圍時延後；做完後 `[F1-17]` 才打勾。

**待在 Windows 上實機確認**（不擋後面的項目，有問題就先修）：

- 右鍵選單轉檔完成後的通知，以及點通知開啟 Clickra（[office_com_direct_plan.md](specs/office_com_direct_plan.md) 第 5 節第 7、8 項）。
- 用過右鍵選單後關閉 Clickra，沒有留下背景程序（[testing_status.md](development/testing_status.md) 第 3.4 節）。
- 輸出檔名相同時的自動編號（4.2.1.0）。
- 密碼欄在中文輸入法下直接打出英文，離開後恢復（[testing_status.md](development/testing_status.md) 第 3.4 節）。
- 在資料夾按右鍵轉換與批次重新命名（[testing_status.md](development/testing_status.md) 第 3.4 節）。
- 用真正的 Word 轉換簡繁（[testing_status.md](development/testing_status.md) 第 3.4 節）。
- 用真正的 Word 打開 Markdown 轉成的新 Word 檔，並把真正的 Word 檔轉成 Markdown（[testing_status.md](development/testing_status.md) 第 3.4 節）。
- 在檔案總管對照片與 PDF 按右鍵旋轉，並在框選畫面用滑鼠裁切（[testing_status.md](development/testing_status.md) 第 3.4 節）。
- 從商店更新後出現「新」標記，用過以後消失（[testing_status.md](development/testing_status.md) 第 3.4 節）。
- 對幾份自己的論文按右鍵轉成 Markdown（[testing_status.md](development/testing_status.md) 第 3.4 節）。

## 1. 視覺體驗與使用者介面 (Visuals & GUI)

4.0 起以統一的 `Clickra.Desktop`（Avalonia）作為桌面介面與右鍵精簡視窗（Windows 10/11）；以下依時間順序記錄各版介面演進與現況：



- [x] **[F1-1] Menu Visibility Optimization**：選單動態過濾（v3.0.6）。

    - **精確顯示**：已實作 `GetState` 邏輯，確保在不支援的檔案上完全隱藏選單。

- [x] **[F1-2] Native Dashboard Implementation**：Native 儀表板實作（v3.0.6；已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - 基於 Native Win32 與 AOT 實作，整合 Office 狀態偵測。

- [x] **[F1-3] GUI with Options**：具備設定選項的 GUI（v3.0.8；舊 Dashboard 介面已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **轉換設定與歷史**：提供 Dashboard 設定介面，顯示轉換歷史紀錄。

    - [x] **進度可視化**（v3.0.7）：處理過程中顯示動態進度條與完成通知。

- [x] **[F1-4] Startup Experience**：Windows 啟動體驗（v3.0.6）。

    - 已實作基本啟動顯示（暫不開發額外的現代化介面）。

- [x] **[F1-5] GUI & Layout Fixes**：Dashboard 視窗與佈局修復（v3.0.9；舊 Dashboard 介面已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **最大化佈局修復**：修正視窗最大化後佈局未自適應縮放、背景出現大片黑色空區塊與元件重複重疊繪製的問題。

    - **最小化與系統匣整合**：實作最小化按鈕隱藏至 Windows 系統匣（System Tray / NotifyIcon）的功能，支援雙擊系統匣圖示恢復視窗。

    - **高 DPI 模糊修正 (High DPI Awareness)**：修正高解析度螢幕（2K/4K 等）下畫面模糊的問題，宣告 DPI 感知（DPI Aware）並在 Win32/GDI+ 繪製與佈局計算中動態套用 DPI 縮放因子。

- [x] **[F1-6] Dashboard Minor Enhancements**：Dashboard 細部功能優化（v3.0.9；舊 Dashboard 介面已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **偏好設定自訂路徑**：於設定頁面新增可開啟 Windows 原生資料夾瀏覽器 (FolderBrowserDialog) 的按鈕，允許使用者設定任意自訂的預設輸出目錄。

    - **歷史紀錄卡片展開**：轉換歷史項目支援點擊展開顯示詳細資訊，包括輸入路徑、輸出路徑、原始檔名、轉換起訖時間與精確的轉換耗時。

    - **關於與說明頁面**：新增獨立的說明分頁，展示專案說明、一鍵診斷回報機制說明與協作開發指引。

    - **快速轉檔流程優化**：改為「檔案優先」互動流程，使用者先拖入/選取檔案，系統自動識別類型後，動態標註 (Highlight) 可用的轉檔動作，並停用 (Disable) 不支援的動作。

- [x] **[F1-7] Window Behavior & System Tray Optimization**：視窗行為與系統匣最佳化（v3.1.0；舊 Dashboard／進度視窗已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **系統匣支援調整**：新增進度視窗的最小化至系統匣支援（顯示轉換進度 % 與通知），並由進度視窗作為主要的系統匣承載介面。

    - **單一實例檢查**：主 Dashboard 啟動時強制進行單一實例（Single Instance）Mutex 檢查，重複啟動時直接還原並啟動已有視窗，避免累積多個失效圖示。

    - **進度視窗取消與關閉確認**：進度視窗支援關閉/取消防呆提示，關閉時主動寫入 Failed 歷史狀態（原因標註為 User Aborted）並清理進行中任務，解決歷史遺留 `Converting` 卡死的問題。

    - **歷史日誌拆分儲存**：批次轉換任務在歷史中全面拆分為個別獨立的檔案紀錄行（One Row Per File），在 UI 中移除「X files」欄位，改為直接清晰地顯示每個檔案的名稱與結果。

    - **右鍵選單優化**：當選取項目僅為「單個 PDF」時，在右鍵選單中隱藏 Clickra 主選單，避免出現空的子選單。

- [x] **[F1-8] Dashboard History Layout Optimization**：儀表板歷史排版優化（v3.2.0；舊 Dashboard 介面已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **歷史紀錄與檔名寬度自適應**：實作歷史紀錄排版自適應與檔名寬度自適應，優化設定介面文字排版以消除重疊。

    - **「錯誤/取消」精準化判定**：歷史紀錄欄錯誤狀態「錯誤/取消」精準化判定，修復使用者中途取消卻被判定為成功的 bug。

    - **翻譯目標語言簡化**：移除多餘且暫不可用的 PDF 翻譯目標語言，僅保留下拉式選單與繁體中文選項。

- [x] **[F1-9] Progress Window Inline Input Optimization**：進度視窗內嵌輸入框優化（v3.3.0；舊右鍵進度視窗已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **內嵌式密碼輸入**：實作於進度視窗內繪製與管理 Win32 Edit 控制項，實現無閃爍且支援 Enter 鍵送出、Esc 鍵取消的內嵌密碼輸入。

    - **加密狀態預檢**：自動判定 PDF 是否有加密，無加密檔案直接顯示提示不進行重複要求。

- [x] **[F1-10] Fluent Dashboard Migration (WinUI 3)**：Fluent 主介面與右鍵進度遷移（已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - Dashboard、Settings、History 與右鍵轉換進度已移至 `Clickra.Fluent`，直接重用 `Clickra.Core`、既有設定格式與歷史格式。

    - Explorer 透過 packaged activation 啟動 Fluent；NativeAOT Shell 維持輕量 COM 邊界，舊 Win32 UI 保留為 NativeAOT 軌道 fallback（見 F1-11）。

- [x] **[F1-11] Dual-Track Distribution (Fluent / NativeAOT)**：雙軌發行（雙軌與舊介面已於 4.0.0.0–4.0.2.0 退場移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - 2026/08 決定維持兩條軌道：本機有 .NET 8+ 與 Windows App Runtime → 安裝 Fluent；任一缺失 → 安裝 NativeAOT（零依賴）。

    - 新增 `ClickraLauncher.exe`（NativeAOT bootstrapper）自動偵測 runtime 並安裝對應軌道；新增 `Clickra.msix (Main)` 零依賴套件與 `scripts/build_msix.ps1`。

    - 舊 Win32 Dashboard/Progress 於 3.x 週期內作為 NativeAOT 零依賴軌道維持運作；在 4.0 跨平台 GUI 統一前持續維護。

    - 當時的詳細雙軌設計紀錄見 `docs/development/archive/dual_track_guide.md`；目前 release pipeline 另以實際 workflow/scripts 為準。

    - **4.0 架構收斂演進**：2026/11 核准之 [4.0 跨平台統一規格 (v4_cross_platform_unification.md)](specs/v4_cross_platform_unification.md) 將雙軌制定調為 3.x 歷史過渡期方案。在 4.0 階段三統一跨平台 GUI 通過 NativeAOT 零依賴驗收後，將正式除役 Win32 與 WinUI 3 雙軌介面。

- [x] **[F1-14] Shell Context Menu Icons**：右鍵選單圖示（v3.7.0）。

    - 為所有右鍵轉檔命令新增專屬圖示（PDF、Word、Excel、PPT、圖片操作），並提供 PowerShell 產生腳本。

- [ ] **[F1-15] v3.19.0 Core Decoupling & Module Standardization**：核心跨平台解耦與模組標準化。

    - [x] 實作用例自宣告協議（消除畫面端 10+ 處寫死的指令 ID 分支，根治 C4 債務；Phase 1 完成）。

    - [x] 統一單一執行管線 ConversionExecutionService（消除 CLI 與視窗平行排程，根治 D1 債務；Phase 2 完成）。

    - [x] 建立模組黃金標準目錄（Application/、Processing/、Domain/、Presentation/、Infrastructure/；全數消除歷史 Execution/；Phase 3 完成）。

    - [x] 導入模組目錄白名單、Options 歸位與分層防穿透自動化架構守衛測試（Guard 1~3；Phase 3 完成）。
    - [x] 導入畫面端硬編碼指令禁絕 Roslyn AST 守衛（Guard 4；Phase 4 完成）。
    - [x] 兩層領域分類重構與對稱子模組標準化（Doc, File, Img, Pdf, Sys 二級領域與 Shared 封裝；Phase 5 完成）。
    - [x] 儲存層單向解耦與資料契約純化（抽取 TaskRecords，消除 E7 循環相依債務；Phase 6 完成）。
    - [x] L0 入口單一啟動路由器（ClickraLauncher 統一派送與環境標記，消除 B2 啟動重複判斷債務；Phase 7 完成）。
    - [x] PDF 縮圖與預覽契約純化（抽象 PdfPageThumbnailQuery 與 PdfPrintPreviewQuery，結清 E3、C2、E9 債務；Phase 8 完成）。
    - [x] 跨平台字型與 Office 適配器抽象（導入 PlatformFontResolver 與跨平台 LibreOffice 探測，結清硬編碼路徑依賴；v3.19.8.0 完成）。
    - [x] Office 轉檔策略解耦（抽取 IOfficeConversionStrategy、OfficeConversionStrategyResolver 與平滑回退，結清 COM 綁定債務；v3.19.9.0 完成）。
    - 解耦 Windows 專屬依賴（GDI+、Imazen.WebP、Windows.Data.Pdf 轉跨平台 SkiaSharp / PDFium 方案）。

    - 規範詳見：[module_architecture_unification_manifesto.md](architecture/spec/module_architecture_unification_manifesto.md)、[architecture_backlog.md](architecture/spec/architecture_backlog.md) 與 [v4_cross_platform_unification.md](specs/v4_cross_platform_unification.md)。

- [x] **[F1-16] v3.20.0 Universal Headless CLI (NativeAOT Cross-Platform)**：跨平台無頭終端工具。

    - [x] CLI 終端 ANSI 進度引擎與無頭調度支援（解耦 Win32 進度視窗、支援 `--headless`、`--info`、`--diagnostics` 與 ANSI 即時進度；v3.19.10.0 完成）。

    - [x] 跨平台多目標架構與 WinRT 前置編譯器隔離（`Clickra.Core` 支援多目標；`Clickra.CLI` 與 `Clickra.Desktop` 於 Windows 目標下使用 `net8.0-windows10.0.19041.0` 恢復原生 PDF 引擎與 WIC；v3.20.2.0 完成）。

    - [x] GitHub Actions 跨平台 NativeAOT 矩陣建置（Linux x64、macOS ARM64、Windows x64）與 Release Assets 自動歸檔發布（v3.20.0.0 完成）。

    - [x] .NET Global Tool 通用套件封裝與 GitHub Packages (NuGet) 自動發布（`dotnet tool install -g Clickra`；v3.20.0.0 完成）。

    - [x] 通用套件與多平台契約架構守衛（守衛增至 97 項，保證全平台契約不退化；v3.20.0.0 完成）。

- [ ] **[F1-17] v4.0.0 Unified Cross-Platform Modern GUI**：統一跨平台現代 XAML 介面。

    - [x] **階段：發布文字把關與 macOS／Linux 剩餘架構／格式（`feat/unix-arch-coverage`，PR #281，4.2.1.0 於 2026-12-29 發布）**：補齊 4.2.0.0 發布時尚未完成的 `osx-x64`、`linux-arm64`（CI 已通過）、GIF 輸出（`ManagedGifEncoder` 精確＋Median-Cut 調色盤與單元測試完成）及 macOS `ImageIO` P/Invoke 封裝（CI 已通過）；Linux HEIC 與 macOS 簽章不做，詳見 [unix_arch_coverage_plan.md](specs/unix_arch_coverage_plan.md)。另併入結果用詞統一與輸出檔名自動改名（[result_wording_plan.md](specs/result_wording_plan.md)）及精簡視窗多檔密碼一次取消／關閉確認（[compact_password_bulk_plan.md](specs/compact_password_bulk_plan.md)）。

    - 規範詳見：[4.0 跨平台總計畫 (v4_cross_platform_master_plan.md)](specs/v4_cross_platform_master_plan.md)、[macOS 與 Linux 功能補齊與右鍵計畫 (unix_feature_parity_plan.md)](specs/unix_feature_parity_plan.md)、[macOS 與 Linux 桌面版計畫 (unix_desktop_plan.md)](specs/unix_desktop_plan.md)、[4.0 上線計畫 (v4_release_plan.md)](specs/archive/v4_release_plan.md)、[主視窗排隊計畫 (main_window_queue_plan.md)](specs/main_window_queue_plan.md)、[錯誤日誌計畫 (error_log_plan.md)](specs/error_log_plan.md)、[桌面端右鍵執行計畫 (context_menu_desktop_plan.md)](specs/context_menu_desktop_plan.md)、[4.0 桌面端版面規格 (v4_desktop_ui_layout.md)](specs/v4_desktop_ui_layout.md)、[4.0 桌面多語系計畫 (v4_localization_plan.md)](specs/v4_localization_plan.md)、[文案指南 (ui_writing_guide.md)](specs/ui_writing_guide.md)、[PDF 當場解鎖計畫 (pdf_password_unlock_plan.md)](specs/pdf_password_unlock_plan.md)、[功能圖示識別度計畫 (feature_icon_recognition_plan.md)](specs/feature_icon_recognition_plan.md)、[Office COM 直調計畫 (office_com_direct_plan.md)](specs/office_com_direct_plan.md)、[PowerPoint 使用者實例計畫 (powerpoint_user_instance_plan.md)](specs/powerpoint_user_instance_plan.md) 與 [補齊測試覆蓋計畫 (test_coverage_plan.md)](specs/test_coverage_plan.md)、[刪除舊介面原始碼計畫 (remove_legacy_ui_plan.md)](specs/remove_legacy_ui_plan.md)。

    - 版本節奏（2026-11-19）：`feat/avalonia-views` 以 v3.21.0.0 合併，新介面維持預覽（不進正式套件）；新介面成為預設介面時才是 v4.0.0.0，前置工作見總計畫〈4.0 上線前清單〉（多語系、實機驗收、密碼當場解鎖、右鍵精簡視窗、設定沿用、發佈流程、體積、舊介面退場、測試、商店素材、文件）。（2026-11-21 進度：v3.22.1.0 完成 Core 處理器進度與錯誤訊息五語系本地化，規範見 v4_localization_plan.md 與 ui_writing_guide.md。）（2026-11-25 進度：v3.22.3.0 完成桌面端視窗最小化圖示置中、UIPI 拖放穿透、拖放安全邊界與歷史清單發起時間降冪排序，規範見 v4_desktop_ui_layout.md。）（2026-11-25 進度：v3.22.4.0 完成轉檔畫面檔案窄列返回起始按鈕與動作頁面淡出語意對齊，規範見 v4_desktop_ui_layout.md。）（2026-11-25 進度：v3.22.5.0 完成 Core 列印排版引擎 PrintLayoutPlanner、批次規劃 PrintBatchPlanner、印表機快取探索與 PrintPreviewQuery 預覽契約，規範見 v4_desktop_ui_layout.md。）（2026-11-25 進度：桌面端完成列印預覽工作區 PrintPreviewViewModel、PrintSheetControl 向量/縮圖繪製、多檔案切換分頁、全螢幕放大預覽與印表機預設值設定，規範見 print_preview_plan.md 與 v4_desktop_ui_layout.md。）（2026-11-26 進度：v3.22.8.0 移除暫停轉換工作的保留天數上限與過期判定，暫停工作永久保留直至使用者手動停止，規範見 v4_desktop_ui_layout.md 第 10 節與 v4_cross_platform_master_plan.md。）（2026-11-26 進度：v3.22.9.0 完成 PDF 密碼當場解鎖、略過生命週期、無介面右鍵執行略過與解密略過無密碼檔案，規範見 pdf_password_unlock_plan.md 與 v4_desktop_ui_layout.md。）（2026-11-28 進度：v3.22.10.0 修正桌面端「檢視記錄」改為選取 `history.log`、結果頁整合單一「再轉一次」按鈕，並補齊壓縮／翻譯／列印三批解鎖單元測試，同時確立 `v4_release_plan.md`、`error_log_plan.md` 與 `context_menu_desktop_plan.md` 規格。）（2026-11-28 進度：v3.23.0.0 完成集中錯誤日誌 `ClickraLog`，寫入每日 `logs/clickra-yyyy-MM-dd.log`、支援跨行程具名互斥鎖、路徑與密碼／金鑰遮罩、5 MB 輪替與 14 天清理，並串接桌面端「查看日誌」與問題回報，規範見 error_log_plan.md。）（2026-11-29 進度：v3.23.1.0 完成 PowerPoint 使用者實例保護，共用使用者 PowerPoint 時不改 `DisplayAlerts`、不 `Quit()` 且固定複製暫存複本匯出，逾時僅結束 Clickra 自啟之 Office PID，Excel 改以唯讀開啟，規範見 powerpoint_user_instance_plan.md。）（2026-11-29 進度：v3.24.0.0 完成 `Clickra.Desktop` 右鍵執行精簡視窗與安靜模式，並修正損毀 Office 檔案誤報為未安裝 Office 之問題，規範見 context_menu_desktop_plan.md；正式套件尚未納入 `Clickra.Desktop.exe`，既有右鍵執行行為維持不變。）（2026-12-02 進度：v4.0.0.0 新介面成為預設、安裝檔不再含舊介面，並於右鍵執行一律使用精簡視窗，涵蓋分割、列印、批次改名與 Markdown 的選項畫面，規範見 v4_release_plan.md 與 context_menu_desktop_plan.md；4.0.0.0 已於 2026-12-02 送 Microsoft Store 審核，v4.0.1.0 主視窗排隊已實作於 `feat/main-window-queue`，含首頁「進行中／剛做完的工作」區、細節頁「‹ 處理別的檔案」、同時 2 件與各轉檔工具名額、「先做這個／移除」、已暫停列「停止」、關閉視窗寫出未完成件數與成功列 10 秒自動收起，並一併將 4.0.0.0 細節頁「取消」按鈕改回「停止」，規範見 main_window_queue_plan.md 與 v4_desktop_ui_layout.md。）（2026-12-05 進度：測試補齊第 0 批於 PR #266 合併後，接續優化 CI 覆蓋率單次蒐集與 `-SkipHtml` 報告產出；第 1 批於 PR #267 補齊 `ConvertViewModel`、`ConversionExecutionSession` 與 `ConversionJobItemViewModel` 流程測試，規範見 test_coverage_plan.md；並於 `refactor/remove-legacy-ui` 刪除 `Clickra.Fluent`、CLI 舊視窗與 `--deploy`，`Clickra.Desktop` 改為 `net8.0`／`net8.0-windows10.0.19041.0` 多目標，同時補入完成列計時器與執行後端兩個測試接縫，規範見 remove_legacy_ui_plan.md。後續於 `test/desktop-windows-target` 驗證 Windows SDK 目標解析、補齊 `SplitWorkspaceViewModel`、`pdf2img`、`PrintPreviewViewModel`、WIC 圖片轉檔與兩處接縫整合測試，並更新 `test_coverage_plan.md` 覆蓋率快照（Core 77.43%、Desktop 23.10%）；第 2 批於 `test/compact-and-options` 補齊 `CompactProgressViewModel`、`ActionOptionsViewModel`、`RenameWorkspaceViewModel`、`SplitWorkspaceViewModel`、`TemplateCardViewModel` 與 `ZoomPreviewViewModel` 測試（Core 77.46%、Desktop 27.20%）；第 3 批於 `test/history-settings-shell` 補齊 `HistoryViewModel`、`SettingsViewModel`、`MainWindowViewModel`、`OrderWorkspaceViewModel` 與 `PrintPreviewViewModel` 測試（Core 77.62%、Desktop 32.39%）；第 4 批於 `test/core-coverage-gaps` 完成 Core 0% 檔案盤點與核心／外部工具純邏輯補測（Core 78.45%）；第 5 批於 `chore/coverage-gate` 在 CI 啟用行／分支覆蓋率門檻（`Core >= 76.72% / 56.44%`、`Desktop >= 30.93% / 32.15%`）並整理本機 `scripts/ui_smoke.ps1` 截圖檢查（64 張深淺色畫面）。）

    - [x] Windows 新介面成為預設（4.0.0.0）

    - [x] 右鍵改用精簡視窗，含四種選項畫面（4.0.0.0，[context_menu_desktop_plan.md](specs/context_menu_desktop_plan.md)）

    - [x] 刪除舊介面原始碼（4.0.2.0，[remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）

    - [x] macOS 桌面版與安裝包（預覽：`clickra-desktop-osx-arm64.dmg`、`clickra-desktop-osx-x64.dmg`，ad-hoc 簽章；4.2.3.0 以前是 zip）

    - [x] Linux 桌面版與安裝包（預覽：`clickra-desktop-linux-x64.AppImage`、`clickra-desktop-linux-arm64.AppImage`，GNOME；4.2.3.0 以前是 tar.gz）

    - [x] **階段：改用一般的安裝檔（`feat/unix-installers`，2026-12-29）**：macOS 改為 dmg、Linux 改為 AppImage；修正 Linux x64 桌面版在 Ubuntu 24.04 打不開（編譯環境固定在 Ubuntu 24.04 並檢查 glibc）；補上 Windows 命令列版缺少的 WebP 檔案。詳見 [unix_desktop_plan.md](specs/unix_desktop_plan.md) 第 8 節

    - [x] **階段：縮小安裝檔與右鍵小視窗的記憶體（`perf/smaller-package`，2027-01-02，版本 4.8.1.0）**：規範與量測見 [package_size_plan.md](specs/package_size_plan.md)。
    - [x] 命令列沒有轉成檔案時回報失敗（`fix/cli-error-reporting`，2027-01-02，版本 4.8.2.0）：打錯指令、少了檔案或指令，以及翻譯不存在的 PDF，結束碼都改為 1；失敗時畫面只留一行說明，堆疊只寫進記錄檔。
    - [x] macOS 桌面版打開時不再偶爾當掉（`fix/macos-startup-crash`，2027-01-02，版本 4.8.3.0）：Avalonia 12.1 啟動時由兩個執行緒共用同一個原生物件，計數不安全（[AvaloniaUI/Avalonia#22825](https://github.com/AvaloniaUI/Avalonia/issues/22825)），升級到 12.2.2。macOS 檢查失敗時，CI 紀錄會直接顯示程式最後的訊息與系統的當機報告。

    - [x] **階段：密碼與金鑰欄位（`fix/password-box`，2026-12-30）**：游標在欄位裡時不使用輸入法、可以顯示輸入的內容、按 Enter 直接解鎖；規範見 [v4_desktop_ui_layout.md](specs/v4_desktop_ui_layout.md) 第 7 節

    - [x] macOS／Linux 的右鍵整合（預覽：macOS `NSServices`＋`ServicesMenu.strings`；Linux Nautilus／Nemo／KDE／Thunar 設定檔與設定頁開關）

    - [x] macOS／Linux 的 PDF 轉圖、分割縮圖與列印（4.2.0.0，[unix_pdf_render_plan.md](specs/unix_pdf_render_plan.md)）

    - 現況：`Clickra.Desktop`（Avalonia NativeAOT）已於 Windows 10/11 成為預設介面並搭配 `ClickraShell` Windows COM 右鍵整合，遵循 100% 來源檔案驅動調色盤；macOS 與 Linux 桌面版預覽已新增 `SkiaSharp` 點陣圖後端與 `PDFium` 轉繪引擎（開放 `compress-pdf`、`md2word`、`pdf2img`、`split-pdf` 縮圖、`print-pdf` CUPS 列印、PNG/JPG/WebP 圖片動作）與兩平台右鍵整合預覽。（2026-12-12 進度：於 `feat/unix-pdf-render` 完成 `IPdfPageRenderer` 抽象、PDFium Linux/macOS 打包與授權聲明、隨附 Noto Sans TC 備用字型與缺字偵測提示、macOS Retina 放大預覽、CUPS 探索／向量 PDF 列印，以及修正 Windows `pdf2img` 輸出尺寸與三平台內嵌 DPI 元資料。）

- [x] **[F1-18] Main Window Concurrent Queue & Prioritization**：主視窗同時處理多件工作與排隊（4.0.1.0，已完成；規範見 [main_window_queue_plan.md](specs/main_window_queue_plan.md)，底層佇列基礎架構見 `[R1-7]`）。

    - 支援首頁「進行中／剛做完的工作」區、細節頁「‹ 處理別的檔案」、最多同時 2 件並行與各轉檔工具名額、「先做這個／移除」、已暫停列「停止」與成功列 10 秒自動收起。

- [x] **[F1-19] New Feature Marks & Update Hint**：讓人發現新功能與新版本（`feat/whats-new-hints`，2027-01-01，版本 4.7.1.0；規範見 [whats_new_hints_plan.md](specs/whats_new_hints_plan.md)）。

    - 更新後新增的動作，主視窗的卡片右上角有小小的「新」，用過一次或兩週後消失；不跳視窗，右鍵選單不放。設定的「關於」有完整更新內容的連結。

    - macOS 與 Linux 打開主視窗時向 GitHub 查一次版本號碼，有新版時在右上角提示，可以關掉；Windows 由商店自動更新，不查。

- [x] **[F1-13] Store-Resilient Optional Fluent Delivery**：AOT 主套件＋Fluent Optional Package（政策凍結，並已於 4.0.2.0 隨 Fluent 退場而終止，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **v3.7.0 進度**：Clickra 與 Clickra.Fluent 兩份 AppxManifest.xml 版本已同步至 3.7.0.0；Fluent conversion window v2 已合併（PR #54）；Store submission build script 就緒（PR #55）。

    - **2026/08/29 決策狀態**：MSIX 平台已確認支援 executable optional package、related set、activatable optional app 與 Store 按需安裝 API；但公開範例未直接涵蓋 Clickra 的 NativeAOT main + .NET 8 WinUI 3 full-trust optional EXE 組合，且 Store 帳號必須先取得 Microsoft 的 optional package / related set 權限。因此本項目前是有硬性退出條件的 feasibility gate，不是已採用的正式發行架構。

    - **產品目標**：Store 先安裝小於 50 MB、零 Windows App Runtime dependency 的 NativeAOT main（launcher、CLI/legacy UI、Shell）；使用者再按需安裝承擔 Windows App Runtime dependency 的 Fluent optional package。Fluent 安裝、framework 解析或啟動失敗時，AOT 必須持續可用。

    - **Phase 0 硬閘門**：取得 Windows Developer Support 對 Clickra 帳號使用 optional packages、related sets、executable optional package 的書面核准，並確認 Partner Center 能建立 associated DLC/optional product。權限遭拒即停止，不以兩個 Store listing 繞過。

    - **Phase 1–3 技術閘門**：完成最小 related-set PoC、AUMID packaged activation、Unicode/空格參數轉交、AOT fallback、共享 settings/history/tasks、隱藏第二個 Start entry，以及 main-only / main+optional 的安裝、移除、損壞與跨版本更新矩陣。

    - **2026/10/10 政策狀態**：Microsoft support 對 Optional Packages / Related Sets 的 Store submission eligibility 提供互相衝突的答覆；在 authoritative policy / escalation 結論到位前停止新增 Optional/Related-Set 專屬實作。當前 Store production path 維持 NativeAOT Main `Clickra.msix`，standalone Fluent direct package 僅為 fallback design candidate。

    - **Phase 4 發行閘門**：若政策重新確認可行，Store private flight 必須通過 ingestion、full-trust WinUI optional certification、乾淨 VM main-first 安裝及 optional 安全失敗測試。全部通過後才可考慮取代目前 NativeAOT-only Store path；未通過前既有 NativeAOT Store 產線維持有效。

    - **已排除方案**：不採用大於 50 MB 的 self-contained Fluent 主套件；不採用兩個可能同時安裝並衝突 Shell CLSID 的 Store listing；不從 Store app 私自下載外部可執行檔繞過 Store servicing。

    - 完整技術決策、風險、驗收矩陣與原子化提交規劃見 `docs/development/archive/store_optional_fluent_plan.md`。

- [x] **[F1-12] Fluent Release Stabilization (Dual-Track)**：Fluent 發布穩定化（已於 4.0.2.0 隨 Fluent 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **v3.7.0 進度**：Fluent conversion window v2（PR #54）已完成統一轉檔視窗架構、系統匣通知圖標與每任務進度佇列；Uninstall safety（PR #51）已加入 COM 代理程序模組路徑驗證。

    - **2026/08/12 進度**：共用渲染器改走 Windows.Data.Pdf（真實文字/圖片/向量圖，`42221ca`）；NativeAOT 包已本機打包、安裝、執行驗證成功（含 CsWinRT marshalling）。剩 packaged shell activation 端到端、Native ↔ Fluent 同版本切換與乾淨機器安裝的實機驗證。

    - 在 Windows App SDK 2.3.1 下完成 Windows 10/11 的 dashboard 與右鍵實機測試，涵蓋執行中、成功、失敗、取消、PDF 密碼與 Office 雙引擎。

    - 補上 packaged-app 啟動與 shell activation smoke test，避免只有編譯／打包成功但啟動前崩潰。

    - 實機驗證 Native ↔ Fluent 同版本切換（`-ForceUpdateFromAnyVersion`）與乾淨機器（無 .NET / 無 WinAppRuntime）上的 NativeAOT 軌道安裝。



## 2. 核心功能擴張 (Advanced Features)

- [x] **[F2-1] Word to PDF**：Word 轉 PDF（v3.0.6）。

- [x] **[F2-2] Remove PDF Password**：PDF 去除密碼（v3.3.0）。

    - 支援右鍵選單一鍵去除 PDF 密碼保護。

- [x] **[F2-3] Excel to PDF**：Excel 轉 PDF（v3.4.0）。整合微軟 Excel COM 與 LibreOffice 雙引擎轉檔支援。

- [x] **[F2-4] PPT to PDF**：PPT 轉 PDF（v3.0.0）。

- [x] **[F2-5] LibreOffice Offline Office Engine**：LibreOffice 離線 Office 轉檔引擎（v3.5.0；規範見 [libreoffice_engine_plan.md](specs/libreoffice_engine_plan.md)）。

    - 支援 Auto / Microsoft Office / LibreOffice 三種 Office 轉檔引擎模式，讓未安裝 Microsoft Office 的使用者可透過本機 LibreOffice 進行 Word、Excel 與 PowerPoint 轉 PDF。

    - 內建 LibreOffice 下載 manifest、官方 MSI 下載、SHA256 驗證、背景安裝/移除、版本比對與重啟需求狀態處理。

    - 轉檔頁改為依 Office、PDF、圖片三組呈現九個主要功能，降低使用者尋找功能時的掃描成本。

- [x] **[F2-6] PDF Shrinking & Compression**：PDF 壓縮與最佳化（v3.6.0）。

    - 實作以內建 PDFsharp 與 GDI+ 為基礎的優化引擎，支援多級壓縮設定（極小、小檔、標準、高品質），自動精簡文字流、字型去重、大字型剝離與圖片高品質雙立方降解析，並在設定頁面實作 4 停靠點的橫向拉條 UI 與 Toggles。

- [x] **[F2-7] PDF Split**：PDF 分割（v3.6.5）。

    - 支援依頁碼範圍（如 `1-5`, `8`）或全頁 (`all` / `each`) 將 PDF 拆分為獨立檔案，整合右鍵選單、原生 GDI+ 頁碼輸入框與 CLI 指令。

- [x] **[F2-8] PDF Merge**：PDF 合併（v3.0.0）。

- [ ] **[F2-9] Advanced PDF Deep Compression**：PDF 進階極限壓縮。

    - 規範詳見：[PDF 壓縮未來演進路線圖 (pdf_compression_future_roadmap.md)](specs/pdf_compression_future_roadmap.md) 與 [PDF 壓縮：讓更多檔案真的變小 (pdf_compression_image_plan.md)](specs/pdf_compression_image_plan.md)。

    - **影像重壓與串流無損精簡階段（已完成，待合併 `feat/pdf-image-recompress`）**：已建立 7 份生成＋6 份公開真實樣本集與量測／多頁圖片區域對照工具，並完成：`.NET ZLibStream` 無損 Flate／`/SMask`／`/DecodeParms` 重壓（修正 `v3.10.0.0` 起 `/SMask` 截斷損毀問題）、重複圖片／`/SMask` 合併、CTM 實際繪製 DPI 判定（`1.25×` 緩衝、單邊 `4×` 上限與 `128 px` 下限）、圖形／反鋸齒截圖（top-16 `>= 70%`）與照片分流、JPEG 重存評估（`10%` 門檻＋`SSIM >= 0.985`／`PSNR >= 30 dB` 畫質下限）、`/SMask` 跟隨縮放、PDF 資料流直接解碼（含 1 通道灰階 JPEG）、輸出不膨脹原樣保留與壓不動原因提示。

    - **階段一：結構可達性垃圾回收 (DFS GC)**：實作 Catalog 物件樹遍歷，徹底清理編輯殘留的孤立無用物件（Orphan Objects）；（2026-11-20 決定：不再剝離字型，壓縮一律保留內嵌字型，見 v3.22.0.0。）

    - **階段二：二進位物件壓縮流 (Object Streams) [PDF 1.5+]**：引入物件壓縮流 (`ObjStm`) 與交叉引用流 (Cross-Reference Streams)，將大量散落的明文 Dictionary 與 Array 物件打包進行整體 `/FlateDecode` 壓縮。

    - **階段三：影像進階編碼與 Zopfli 無損重壓縮**：針對 1-bit 黑白掃描文件引入 `/JBIG2Decode` 壓縮（可縮減至 1/10 體積且無 JPEG 雜訊）；針對無損 `/FlateDecode` 圖片使用 Zopfli 或 7-Zip Deflate 進行背景極限二次無損精簡。

    - **階段四：字型子集跨頁面合併 (Font Subset Merging)**：解析 OpenType/TrueType 子集二進位，合併同名但字元不全的字型子集，徹底解決多個 PDF 合併後字型資源重複累積、檔案體積異常膨脹的痛點。

- [ ] **[F2-10] PDF to Image**：PDF 轉圖片（頁面導出與長圖拼接）。一鍵將 PDF 頁面匯出為高品質 PNG/JPG/WEBP。（階段一於 v3.17.0 完成實作）

    - [x] **階段一：多格式頁面批次匯出 (Per-page Export)**：已於 v3.17.0 實作完成。支援將 PDF 逐頁輸出為指定格式（PNG / JPG / WEBP），可自訂 DPI 渲染率（72–300）、色彩空間與透明背景處理，並支援頁碼範圍語法（如 `1-5`, `8` 或 `all`），採 Windows Direct2D / Windows.Data.Pdf 原生渲染與三重架構防線。

    - [ ] **階段二：智慧直式長圖拼接 (Stitch Mode)**：將多頁 PDF 依序垂直拼合成單張高解析度長圖，適用於手機閱讀、長條圖文與社群分享，具備單圖最大高度限制與安全分卷切分。

    - **架構原則**：採用 Windows 原生 DirectWrite/Direct2D 原生渲染與 WIC 編碼，兼顧渲染速度與 NativeAOT 無外部相依原則。

- [ ] **[F2-11] PDF to PPTX**：PDF 轉 PPTX。並存/整合三種不同定位之模式，供使用者自選或依 PDF 類型自動推薦：

    - **模式一：原樣保真 (Mode 1: Layout Preservation)**：將每頁 PDF 渲染為圖片並嵌入 PPTX。成功率高、相容性最高，且通常可避免版面跑位，但文字不可編輯；仍可能因 PDF 加密、檔案損毀、不支援字型或渲染失敗等情況而無法完成轉換（參考 `pdf2pptx`）。

    - **模式二：可編輯優先 (Mode 2: Text Reconstruction)**：解析 PDF 文字框、圖片與版面結構重建為 PPTX 各元素，支援 OCR 與字型自訂（參考 `pdf2slides`）。在此模式下，引入 `opendataloader` 的空間網格定位，精確記錄文字大小、色彩與位置以還原排版。

        - 進度（2026-12-30，`feat/pdf-to-pptx`）：已實作，在 v4.3.0.0 發布。文字、圖形、線條與圖片都還原成 PowerPoint 物件，掃描頁先辨識文字。沒有採用 `opendataloader`，也還不能指定字型。做法與限制見 [pdf_to_pptx_plan.md](specs/pdf_to_pptx_plan.md)。模式一、模式三未做。

    - **模式三：AI 簡報修復 (Mode 3: AI Slide Repair)**：利用 Gemini AI 抹除頁面中的文字並修補背景，再藉由原始文字座標疊加可編輯文字層，使背景與文字完全分離（參考 `NBLM2PPTX`，即 *NotebookLM to PPTX* 的內部原型／概念驗證工具）。

- [ ] **[F2-12] Document De-identification & Redaction**：文件去識別化與隱私防護。

    - 借鑑 `jt-doc-tools` 的隱私防護與實體擦除設計。支援在本地透過正則表達式配合校驗碼算法（中華民國身分證、統一編號、居留證、信用卡 Luhn 碼等）與 PDF 坐標定位，自動搜尋 PDF 內的敏感資料。

    - 提供「遮蔽（Redact，以黑條塗黑並物理擦除底層字元串流）」與「遮罩（Mask，以同大小/字型大小/色彩的 * 號覆蓋重建）」雙重模式，確保敏感資料無法透過選取或複製還原。

    - 提供選用的本地/雲端 AI（Gemini / Ollama）語意檢核，補強 Regex 無法辨識的人名、職稱與特定合約代號。

    - **隱私安全設計**：敏感資料處理與主流程完全解耦，並在記憶體層級實作 Zeroing memory（安全清零），確保身分證字號等高度敏感資料在轉換完成後不留存於記憶體。

- [ ] **[F2-13] Intelligent Scanner Stitching**：智能多圖與掃描件拼合。

    - 借鑑 `jt-doc-tools` 的證件/掃描拼合算法，支援拉入多個掃描影像，自動偵測有內容的區塊（連通域 BFS 與 Y/X 軸對齊合併），進行自適應裁剪。

    - 實作「背景淨白」功能（僅針對亮度高且飽和度低之中性灰底色進行提亮與漂白，過濾折痕與掃描陰影；完整保留彩色印章、彩色照片及印刷色），並將裁剪出的正反面證件（身分證、健保卡）或數張單據發票一鍵拼合成單張 A4 頁面。

- [x] **[F2-14] PDF Math Translate**：PDF 學術論文翻譯（v3.2.0）。純 C# 原生實現（相容 Native AOT）。自動識別與保護 LaTeX 公式，目前已實作翻譯引擎（設定頁支援免費方案與 OpenAI 相容介面），具備併發控制與速率限制。規範見 [translation_rules.md](specs/translation_rules.md) 與 [pdf_translation_architecture_review.md](architecture/spec/pdf_translation_architecture_review.md)。

- [x] **[F2-15] PDF Layout Fixes & High-concurrency Translation Optimization**：PDF 佈局修復與高併發翻譯優化（v3.2.1）。解決中文字型與數學字型 TTC 閃退，實作 table 頁面動態橫向合併門檻維持表格列對齊，並重構為 Google Mobile 批次翻譯。

- [ ] **[F2-16] Bilingual/Dual-language Translation**：PDF 雙語對照翻譯模式。

    - 參考 `PDFMathTranslate` 的雙語對照實現，支援在輸出文件保留原文與譯文對照，提供更靈活的閱讀體驗；並擴充公式保護層（利用特殊字型如 Symbol / Cambria Math 自動辨識）。

- [ ] **[F2-17] PDF to Markdown/JSON with Hybrid Parser**：PDF 結構化數據與混合解析。

    - **雙欄/多欄排版與 XY-Cut++ 閱讀順序**：借鑑 `OpenDataLoader` 的雙欄與多欄解析算法，在本地 C# 解析中實現 XY-Cut 投影分割，確保學術論文與複雜文件在提取為 Markdown 時具備正確的閱讀順序。

    - **混合解析模式 (Hybrid Local+AI Mode)**：簡單或純文字頁面直接透過本地快速解析器（如 PDFium / PdfPig）處理，複雜表格、公式與圖表則路由至 Gemini API 等 Vision 端，實現 borderless 表格 HTML 重建與 AI 圖片描述。

    - **解耦設計**：於核心（`src/Clickra.Core`）設計 `IDocParserStrategy` 等解析策略介面（Strategy Pattern），使不同解析引擎（PDFium、AI Vision、PdfPig）能夠靈活切換與擴充。

    - 進度（2027-01-02，`feat/pdf-to-markdown`）：PDF → Markdown 已於 4.8.0.0 發布。以學術論文為主：兩欄的閱讀順序、標題、清單、註腳、參考文獻、LaTeX 公式、表格、演算法與圖片，全部在本機完成。看懂版面的程式和翻譯共用。做法與限制見 [pdf_to_markdown_plan.md](specs/pdf_to_markdown_plan.md)。JSON、雲端 AI 的混合模式與掃描頁的文字辨識未做。

- [ ] **[F2-27] Secure Translation API Migration**：安全翻譯 API 遷移。

    - **背景**：OWASP ZAP 掃描發現目前使用的翻譯 API（Google Free、MyMemory）缺乏安全 headers（HSTS、X-Content-Type-Options、CSP 等），存在安全風險。

    - **目標**：將翻譯 API 遷移至更安全的替代方案，同時保留現有 API 作為 fallback。

    - **Phase 1**：實作 DeepL API Free 翻譯引擎（每月 50 萬字免費、有完整安全 headers）。

    - **Phase 2**：保留 Google Free 和 MyMemory 作為 fallback 引擎。

    - **Phase 3**：在設定中讓使用者選擇翻譯引擎（DeepL / Google Free / MyMemory）。

    - **Phase 4**：未來版本預設使用 DeepL，其他作為備選。

    - **安全改善**：DeepL、Microsoft Translator、Google Cloud Translation 都有設定 HSTS、X-Content-Type-Options 等安全 headers。

    - **隱私改善**：官方 API 有明確的隱私政策，使用者自己的 API key 不會共用。

    - 詳見 `.github/zap/zap-false-positives.md` 的「Current API Security Limitations」章節。

- [x] **[F2-18] Image to PDF & Merge**：圖片轉 PDF 與合併（v3.0.0）。

- [x] **[F2-19] HEIC Input & HEIC Output**：HEIC 輸入與 HEIC 輸出支援（v3.8.0）。

    - 支援將 HEIC 檔案作為現有圖片轉換命令的輸入來源（PNG/JPG/WEBP/GIF/HEIC）。

    - 新增 `img-to-heic` 命令，將 PNG/JPG/WEBP/GIF/HEIC 轉出為 HEIC；輸出端依賴系統提供的 HEIF/HEIC 編碼器，轉檔前先預檢，缺少免費編碼器時以本地化訊息提供 Microsoft Store 一鍵安裝，不產生不相容檔案。

    - 更新影片/圖片副檔名清單、儀表板過濾、Fluent 按鈕、Shell 選單與本地化字串，並補充對應測試。

- [x] **[F2-20] PNG/JPG Batch Conversion**：PNG/JPG/WEBP/GIF/HEIC 批量互轉（v3.8.0 已完整實作）。

    - 支援常用圖片格式間的批次快速互轉，已完整整合至 CLI、Explorer 右鍵選單與 Fluent UI。

- [x] **[F2-28] Image Compression & Resize**：圖片壓縮與改尺寸（v3.8.0）。

    - 新增獨立 `img-compress` 命令：0–3 品質等級（比照 PDF 壓縮滑桿，對應 JPEG/WebP/HEIC 編碼品質）與最大長邊尺寸（原始／4K／FHD／HD，Bicubic 高品質縮放）。

    - 輸出 `<名稱>_compressed.<原副檔名>`；JPG/WebP/HEIC 依品質等級重新編碼，PNG 不超過 256 色時以無損索引式調色盤重新編碼（純 managed，無原生依賴），PNG/GIF 其餘情況僅在調整尺寸時重新編碼；壓縮後反而變大時自動略過，不覆蓋來源。

    - 同格式轉換排除：`img-to-*` 命令在選取的檔案已是目標格式時自動停用（jpg/jpeg 視為同格式），避免無意義的轉檔。

- [ ] **[F2-29] Conversion-time Options & Target Selection**：把一次性轉換參數移到「執行前選擇」，而不是要求使用者先到設定頁修改全域值。

    - 圖片格式轉換先選目標格式，再開始轉換；壓縮先選壓縮模式、品質／目標大小與尺寸；PDF 等具操作參數的功能亦採相同 preflight UX。

    - 設定頁只保存「預設值」與長期偏好，當次操作可覆寫且不污染後續任務；Explorer 右鍵、`Clickra.Desktop` 與 CLI 必須維持同一套 option contract。

    - 對需要互動的命令建立共用 conversion-options model／prompt contract，避免每個 UI 各自複製一套參數與驗證邏輯。

- [ ] **[F2-30] Advanced Image Compression Modes**：擴充圖片壓縮方式，不只依固定 quality 重新編碼。

    - 支援「品質優先」、「目標檔案大小」、「最大尺寸／解析度」、「移除非必要 metadata」等可組合模式，並評估 JPEG progressive encoding、chroma subsampling 與格式專屬最佳化能力。

    - 對 JPEG/WebP/HEIC 等有損格式，明確選定壓縮等級後應忠實輸出該次重新編碼結果；若輸出未變小則回報結果與原因，不應靜默改回原始 bytes，讓「選了某個程度」卻實際沒套用。

    - 對 PNG/GIF/TIFF 等格式分開定義無損／有損策略與多影格安全規則，避免以單一「壓縮」語意涵蓋彼此不同的編碼能力。

- [x] **[F2-31] Markdown to PDF (2026/10/08 完成)**：將 `.md` / `.markdown` 文件轉為 PDF，保留標題、段落、清單、引用、程式碼區塊、表格、連結與圖片等常用 Markdown 結構，並整合 CLI、`Clickra.Desktop` 與 Explorer 右鍵選單（範本規格見 [markdown_document_templates.md](specs/markdown_document_templates.md)）。

    - 同步提供 Markdown → Word（DOCX），PDF / DOCX 共用文件樣式模型與 DOCX 範本匯入，避免兩種輸出各自維護排版規格。

    - 反方向 Word → Markdown（`feat/word-to-markdown`，2026-12-30，在 v4.6.0.0 發布）：`.docx` 與 `.doc` 轉成 `.md`，三個系統都能用。Clickra 做出的 Word 檔可以轉回原本的 Markdown，論文範例在四種範本都一字不差；一起修正 Markdown 轉 PDF 與 Word 時會不見的文字、連結與註腳。做法與限制見 [word_to_markdown_plan.md](specs/word_to_markdown_plan.md)。

    - 學術範本改成 IEEE 雙欄論文版面（`feat/academic-columns`，2026-12-30）：PDF 與 Word 都是雙欄、標題與寬的圖表跨欄、表格為三線表、頁尾有頁碼，尺寸依使用者自己的 `md-to-ieee-docx` 工具；同時修正 Word 輸出的圖片被切掉、第二個編號清單接續前一個的號碼、「1. A. 作者」的「A.」不見，以及標楷體的名稱與粗體。

    - 紙張、文字縮放、程式碼主題與範本採單次轉換 preflight；NativeAOT Dashboard 的主要轉換動作固定於 viewport 底部，新增功能只擴充可捲動卡片區，不增加視窗高度或要求使用者捲到底才能執行。

- [x] **[F2-21] Folder & File Batch Renaming**：資料夾與檔案批次命名（v3.18.0）。支援自訂流水號與位數補零、前後綴、字串與正則表達式尋找替換、大小寫轉換、副檔名修改、建立/修改時間戳插入、衝突檢測與兩階段循環安全交換更名（`A ⇄ B`）。支援 CLI 命令 `Clickra batch-rename`。2026-12-30（`feat/folder-right-click`）：修正選取資料夾時清單是空的，現在改的是資料夾本身；修正只改大小寫時沒有作用，以及中途失敗時留下暫時的名稱。

- [ ] **[F2-22] Batch File Categorization**：批次檔案分類。支援依副檔名、日期區間或檔名關鍵字，將檔案自動分類並移入對應的資料夾。

- [ ] **[F2-23] Batch Create Empty Folders**：批量建立空資料夾。支援依指定命名規則與結構要求，一次建立多個指定結構的空資料夾。

- [x] **[F2-24] Text Encoding & Traditional/Simplified Conversion**：文字編碼與簡繁轉換（`feat/chinese-conversion`，2026-12-30，在 v4.5.0.0 發布）。Word 檔、純文字、Markdown 與字幕可以轉成繁體或簡體，依整個詞判斷用字，也可以一併換成當地的用詞。

    - 有裝 Word 時用 Word 內建的簡繁轉換，其他時候（包含 macOS 與 Linux）用以 OpenCC 為底的詞庫直接改檔案；沒有採用原本寫的 `LCMapStringEx`，因為它逐字替換，「头发」會變成「頭發」。

    - 讀得懂 Big5、GBK（GB18030）、UTF-16 與 UTF-8，結果一律存成 UTF-8；沒有提供另存成 Big5 或 GBK。

    - PDF 翻譯的簡轉繁改用同一份詞庫。做法與限制見 [chinese_conversion_plan.md](specs/chinese_conversion_plan.md)。

- [x] **[F2-25] Folder Right-click Direct Conversion**：資料夾右鍵直接轉換（`feat/folder-right-click`，2026-12-30）。在一個或多個資料夾按右鍵，選單列出適合裡面檔案的動作，直接轉換這一層的檔案（如 Word 批次轉 PDF、圖片轉 PDF 等），不必進入資料夾手動選取；不含子資料夾。規則見 [v4_desktop_ui_layout.md](specs/v4_desktop_ui_layout.md) 第 4.1 節。

- [ ] **[F2-26] Offline Mode / Network Control**：離線模式與網路控制。

    - **需求背景**：部分使用者出於隱私或資安考量，希望在完全離線環境下使用 Clickra，不希望應用程式有任何聯網行為。

    - **功能設計**：於設定頁面新增「網路模式」選項，提供兩種模式：

        - **完全本地模式 (Local Only)**：關閉所有聯網功能，翻譯相關選項灰化並顯示提示，避免任何 HTTP 請求。

        - **允許翻譯聯網 (Online)**：維持現有行為，可使用 Google Free / MyMemory 等翻譯 API。

    - **實作範圍**：

        - `ClickraStorage` 新增 `NetworkMode` 設定（`local` / `online`）。

        - 翻譯管線（`BaseTranslator` / `TranslationEngineFactory`）檢查設定，本地模式時跳過網路請求。

        - UI 層級：本地模式時灰掉翻譯相關選項，顯示離線提示訊息。

        - CLI 支援 `--offline` 旗標強制本地模式。

    - **關聯**：此功能與 F2-27（Secure Translation API Migration）互補，提供使用者更完整的網路控制權。

- [ ] **[F2-32] Structured Data Converters (JSON / JSONL / YAML / TOML / XML / CSV)**：純 NativeAOT 結構化資料互轉引擎。

    - **核心價值**：無需肥大第三方函式庫，純 C# 實作通用記憶體資料樹模型，達到微秒級極速互轉與零依賴 NativeAOT 發行。

    - **互轉支援矩陣**：

        - **設定檔互轉**：JSON ↔ YAML ↔ TOML ↔ XML 任意格式雙向轉換。

        - **資料表格互轉**：CSV / TSV ↔ JSON / JSONL ↔ XML。

        - **格式化與壓縮**：JSON / XML Beautify（縮排美化）與 Minify（極限壓縮），YAML 結構語法檢查。

    - **架構降維**：於 `Clickra.Core` 抽象出中立的資料節點模型（基於 `JsonNode` 或輕量標記樹），將 $O(N^2)$ 的轉換器複雜度降為 $O(N)$（每種格式只需實作 Parse 與 Format）。

- [ ] **[F2-33] Graph-based Conversion Pipeline & Multi-hop Route Planner**：圖搜尋多跳轉換管線（RoutePlanner）。

    - **核心價值**：將 Clickra 現行的「單步直連命令（1:1）」進化為「轉檔能力圖（Conversion Graph）」。藉由圖拓撲與 Dijkstra 最短路徑搜尋，自動衍生跨領域的多跳合成轉檔能力（如藉由 `Word -> PDF` 與 `PDF -> PNG` 自動合成 `Word -> PNG`；藉由 `JSON -> CSV` 與 `CSV -> Excel` 自動合成 `JSON -> Excel`）。

    - **排程與生命週期**：

        - **最短路徑與成本導向**：優先直連轉換（Cost = 1）；無直連時搜尋最少中繼跳數（最多 2~3 跳），並防止死循環路徑（Loop Detection）。

        - **原子化中繼生命週期**：所有轉換中繼檔（Intermediate Artifacts）在記憶體串流或專屬暫存區中流轉，任務成功或中斷時保證 100% 清理，零磁碟殘留。

        - **架構解耦**：單步 Command 與多步 Route 採用相同 `IConvertCommand` 邊界合約，CLI 與 UI 無感無縫調度。

- [ ] **[F2-34] Modern Image Formats & Codecs Expansion (AVIF / TIFF / BMP / ICO / SVG)**：現代與專業影像格式擴充。

    - **向量轉點陣 (SVG Rasterization)**：支援 SVG / SVGZ 轉出為高品質點陣圖（PNG / JPG / WEBP / ICO），支援自訂縮放比率與向量平滑邊緣。

    - **次世代與專業格式支援**：

        - **AVIF 編解碼**：結合 Windows 系統 WIC 或輕量原生解碼器，支援超高壓縮率 AVIF 輸入與輸出。

        - **多頁與無損 TIFF**：支援多頁 TIFF 解構為獨立圖片，或多圖合成為單一 TIFF；支援醫療與印刷級無損壓縮。

        - **BMP & 應用程式圖標 (ICO)**：一鍵生成包含多種標準尺寸（16x16, 32x32, 48x48, 64x64, 128x128, 256x256）的 Windows `.ico` 圖標包。

- [ ] **[F2-35] Archive Packaging & Extraction (ZIP / 7Z / TAR / GZ)**：輕量壓縮封裝與快速解壓模組。

    - **核心價值**：在 Windows 右鍵選單與 CLI 提供最直覺的一鍵打包與解壓，無需啟動龐大的第三方壓縮軟體。

    - **一鍵打包 (Packaging)**：右鍵選取多個檔案或資料夾，一鍵封裝為 `.zip` 或 `.7z`，支援壓縮等級配置（Store / Fast / Normal / Maximum）。

    - **一鍵解壓 (Extraction)**：支援解壓縮主流格式（`.zip`, `.7z`, `.tar`, `.gz`, `.tgz`, `.bz2`），提供「解壓至此」與「解壓至獨立資料夾（自動以檔名命名）」，並內建路徑穿越（Path Traversal / Zip Slip）安全防護。

    - **引擎選型**：ZIP/TAR/GZ 100% 採用 .NET 內建 `System.IO.Compression`（零外部依賴）；7Z 透過純 C# 輕量串流或本機工具調度。

- [ ] **[F2-36] Media Audio Extraction & Animated GIF (Lightweight Media Utilities)**：輕量多媒體工具（音訊抽取與動態圖）。

    - **核心價值**：針對非專業剪輯用戶最常遭遇的「影片抽音訊」與「影片做動態圖」場景，提供免開啟大型剪輯軟體的右鍵極速方案。

    - **影片音訊分離 (Audio Extraction)**：右鍵一鍵自常見影片（MP4, MKV, MOV, AVI, WEBM）抽取音訊軌，輸出為 MP3, WAV, M4A 或 FLAC。

    - **動態圖壓製 (Video to GIF/APNG)**：支援將短影片片段或連續圖檔轉換為動態 GIF 或 APNG，內建調色盤最佳化（PaletteGen）防止色階斷裂與雜點，支援幀率（FPS）與尺寸調節。

    - **NativeAOT 合規**：優先整合 Windows Media Foundation (MF) COM 原生 API，維持二進位體積精簡；重度轉換可選取本機 FFmpeg / 備援引擎調度。

- [ ] **[F2-38] Image & PDF Page Collage onto a Sized Canvas**：拼貼。把圖片與 PDF 頁面（可混合）排到同一張可調大小的畫布上：紙張（A4、A3、Letter，直／橫）或自訂尺寸（px、mm），格狀或自動排法（自由排之後再議），預設完整放入、可改填滿裁切，間距、邊界、背景可調，預設輸出多頁 PDF（PDF 頁面保留向量），可改成圖片；只在動作頁使用，不提供右鍵直接執行。排在 4.0 之後。

    - 規範詳見：[collage_layout_plan.md](specs/collage_layout_plan.md)。與 F2-13 掃描件拼合共用排版邏輯；頁面縮圖與放大預覽沿用 4.0 共用預覽元件。

- [x] **[F2-39] Rotate, Flip & Crop (PDF and Images)**：旋轉、翻轉與裁切（`feat/rotate-flip-crop`，2027-01-01）。PDF 與圖片可以向右、向左或 180 度旋轉，也能一起選；圖片另可左右、上下翻轉與裁切。右鍵按了就做，裁切先在畫面上框出要留下的部分。

    - 圖片存回原本的格式，JPG 與 PNG 留下拍攝時間、地點與色彩；PDF 只改頁面的方向，文字與書籤不變。

    - 和「整理頁面」（排序、刪頁、只轉其中幾頁；見 [v4_desktop_ui_layout.md](specs/v4_desktop_ui_layout.md) 第 4.6 節）的關係：這裡一次轉整份 PDF，整理頁面還沒開始，到時沿用這裡轉頁面的做法。PDF 裁切也還沒做，因為 PDF 的裁切框只是把內容藏起來。

    - 規範詳見：[rotate_and_crop_plan.md](specs/rotate_and_crop_plan.md)。

- [ ] **[F2-37] E-book & Universal Document Formats (EPUB / TXT / DOCX / RTF)**：電子書與通用文件擴充。

    - **EPUB 雙向互轉**：解析 EPUB 結構（ZIP + OPF + XHTML），支援將電子書轉為純文字 (TXT)、PDF 或 Word (DOCX)；支援由 Markdown / TXT 打包輸出符合標準的 EPUB 電子書。

    - **RTF 與純文字編碼**：整合 Windows RichEdit 核心，實現 RTF ↔ TXT ↔ DOCX 高速無損互轉。



## 3. 專案架構與規範 (Refactoring)



> [!IMPORTANT] 品質問題追蹤流程

> 當品質/效能問題在 PR 中被發現（靜態分析、圈複雜度過高等）但本次**不重構**時，必須立即將問題記錄到本節技術債清單並隨 PR 提交，提醒下次開分支時優先修正；修正完成後在項目旁標記日期。



- [x] **[R1-1] Modularization**：模組化拆分（v3.0.6；五專案現況架構見 [clickra_architecture.md](architecture/spec/clickra_architecture.md)）。

    - 已完成 `src/Clickra.UI` 與 `src/Clickra.Core` 的解耦與 AOT 轉型。

- [x] **[R1-2] File Naming Cleanup**：檔案命名整理（已於 2026/10 倉庫治理與 2026/11 文檔整頓完成）。

    - 統一整理專案內的檔案命名規範，消除歷史遺留的不一致命名（包括腳本標準化分類至 `scripts/diagnostics/`、測試檔案命名標準化、以及文檔檔名統一採用 lowercase snake_case）。

- [x] **[R1-3] Complexity Reduction**：圈複雜度重構（技術債；舊 Dashboard／ProgressWindow 項目已於 4.0.2.0 移除）。

    - [x] **視窗訊息路由器 (WndProc Router)**：重構 `DashboardWindow.Events.cs` 的 `WndProc`（相關舊介面檔案已於 4.0.2.0 移除，見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - [x] **命令模式拆分 (Command Pattern) (2026/08/11 完成)**：重構 `DashboardWindow.Events.Click.cs` 的 `HandleLButtonDown` (原複雜度 130)，將點擊區域偵測與具體功能執行解耦，使每個轉檔功能封裝為獨立的 Command 物件（`ConvertCommandDef` 登錄 + `ConvertCommand`），`HandleLButtonDown` 現為薄路由器（委派給各 tab 的 handler）。

    - [x] **CLI 入口點精簡**：`ClickraCli.cs` 已改用 `ConversionUseCases` 調度（舊視窗路徑已於 4.0.2.0 移除）。

    - [x] **進度視窗複雜度 (2026/08/08 記錄)**：`ProgressWindow` 系列檔案已於 4.0.2.0 隨舊介面移除（見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - [x] **SonarCloud 認知複雜度 (2026/08/09 記錄，同日完成重構)**：SonarCloud 標記 8 個超過認知複雜度門檻 15 的方法已全部重構——`PaintVisualSplitter` (60) 拆成 8 個職責單一的方法（mode bar / n-selector / body / cards / preview panel / preview page / buttons / zoom overlay）、`ProcessSingleFile` (28) 抽 `SplitEachPage`/`ExtractSegments`/`ExtractSingleRange`、`DrawPageImages` (17) 抽 `TryDecodeEmbeddedImage`、`DrawPageWords` (16) 抽 `ResolveWordColor`/`TryDrawWord`、`ApplyVisualSplitMode` (16) 每模式抽方法、`HandleVersionOrDeploy` (17) 抽 `TryHandleVisualSplitterArgs`、`DispatchPdfCommand` (19) 抽 `DispatchPdfCase`/`HandleSplitPdfQuiet`、`ShowInstance` (16) 抽 `RunMessageLoop`。全量重建 0 警告 0 錯誤，分割測試全 PASS。

    - [x] **已移除 (2026/08/09)**：`RenderSyntheticPageThumbnail`（無呼叫端的 dead code，複雜度 17、未用參數、非 static）已直接刪除，消除 SonarCloud S1172/S2325/S3776 三項。

    - [x] **DashboardHistoryTab 複雜度 (2026/08/28 記錄)**：`DashboardWindow.Paint.History.cs` 已於 4.0.2.0 隨舊介面移除（見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

- [ ] **[R1-4] Test Suite Architecture Standardization**：測試套件架構標準化（技術債）。

    - [x] **命名空間整合 (2026/08/08 完成)**：10 個 `TestSuite` partial 檔已移入 `Clickra.Core.Tests` 命名空間並移除 S3903 pragma，解決全域命名空間污染（CS-W1061）。

    - [x] **架構守衛與測試套件分層 (2026/10 完成)**：C# 架構守衛與 UI 資源測試獨立模組化，測試架構全面與系統分層對齊。

    - [x] **Python 腳本測試統一納管 (2026/10 完成)**：建立 `scripts/tests/` 統一測試目錄與共用測試基礎架構，涵蓋 `pr_tool`、`bump_version`、`pdf_rules` 等工具。

    - **升級測試框架**：後續規劃將自建的 `TestRunner` 升級為業界標準的單元測試框架（如 xUnit 或 NUnit），以利於在 CI 流程中整合覆蓋率分析。

- [ ] **[R1-5] Quality Gate Observations**：品質閘門觀察。

    - [x] **v3.12.0 設定平台現代化 (2026/10/03 完成)**：完成 centralized settings descriptors、Native / Fluent descriptor-driven controls、跨執行中程序的 SettingsReloaded 即時同步與共用 numeric bounds；PR 收斂後 Sonar New Code issues 與 duplication 均為 0，DeepSource C# / Python / Secrets 全數通過。

    - [x] **v3.11.1 介面一致性與靜態分析收斂 (2026/10/02 完成)**：完成 Progress Window / Visual Splitter 在地化與 task-progress parity、系統匣還原/取消、向量圖示與 icon-only accessibility names；Dashboard parked retention alert rendering 亦通過 narrow-row、Sonar cognitive complexity 與 duplication gate 收斂。

    - **NativeAOT build warnings (2026/09/01 記錄)**：`src/ClickraLauncher/Program.cs:53` 產生 CS0652（將 `int` 與超出其範圍的整數常數比較，條件無意義）；`src/ClickraShell/obj/.../ClickraShell.def` 的 `DllGetClassObject`、`DllCanUnloadNow` export 產生 LNK4104（建議標為 `PRIVATE`）。兩者在右鍵命令圖示資源修復的完整 MSIX 建置中發現，與本次缺少 `menu-*.ico` 的根因無關，為維持原子化範圍延後至 Launcher／Shell build-warning 專項處理。

    - [x] **PDF 來源技術識別字斷字重建 (2026/09/01 完成)**：以技術識別字形狀、同欄左邊界與緊鄰行距，安全合併 `Cop-`＋`peliaSim`，同時保留 `long-term` 等真正複合詞。`2502.03297v3.pdf` 第 18 頁診斷不再產生獨立 `peliaSim` 段落，並新增正反向回歸案例。

    - [x] **PDF 續行字級二次放大 (2026/09/01 完成)**：續行繼承前段字級時同步正規化來源字級，避免版面平衡再次乘上放大倍率。`2502.03297v3.pdf` 的 28 頁 synthetic-CJK 版面回歸將 `MaximumBodyFontRatio` 從 `1.423` 降至 `1.15`，`LayoutFailureReason` 清空，且 `GuardClipEntries=0`、`OverflowEntries=0`；核心測試 121/121 通過。

    - **SonarCloud 參數過多 (2026/08/23 記錄)**：`WriteTaskFileInternal` 12 參數、`CompleteTask` 9 參數，均超過 SonarCloud 門檻 7。需引入 `TaskFileData` record 類型封裝參數，或將可選參數改為 options object。此為架構級重構，留待下一個 PR 處理。

    - [x] **ConvertCommandRunner 參數過多 (2026/08/28 記錄，同日完成重構)**：引入 `ConversionOptions` record 封裝 `PromptPassword`、`PromptSplitPages`、`StartIndex`、`ExistingTaskId`，`RunTrackedAsync` 9→6 參數、`Run` 8→6 參數，均低於門檻 7。

    - **Localization "Excel" 結構性重複 (2026/08/23 記錄)**：`Localization.cs` 的 5 種語言字典中 "Excel" 出現5次，SonarCloud 警告 Define a constant。此為 i18n 字典結構性重複（同 R1-5 Localization 字典重複），不單獨處理。

    - [x] **CS-R1137 readonly 誤報 ×3**：`_isPromptingVisualSplitter` 與 `_visualSplitZoomDragLastX/Y` 所屬之 `VisualSplitter.cs` 已於 4.0.2.0 隨舊介面移除（見 [remove_legacy_ui_plan.md](specs/remove_legacy_ui_plan.md)）。

    - **SonarCloud S8970 null-forgiving ×10 已全數修正 (2026/08/09)**：`VisualSplitter.cs` 的 `_tipFont!`/`_msgFont ?? _tipFont!` 並非無法處理——它們是缺 null guard 的症狀。正確修法：n-selector 用 `Font? uiFont = _msgFont ?? _tipFont; if (uiFont == null) return;`、zoom overlay 用 `tipFont`/`uiFont` 兩個非 null local + 前置 guard。全量重建 0 警告 0 錯誤，`!` 在該檔歸零。教訓：遇到「直接刪除會報編譯警告」的 analyzer finding，正確做法是重構出可證明的非 null 路徑，而非保留運算子並標記誤判。

    - **Documentation Coverage 基線移動觀察**：DeepSource 的覆蓋率參考值會隨變更集同步移動（三次 run：0.4→9.7、3.1→12.4、10.7→20，差值恆為 9.3），單靠補文件追不上；新程式碼仍應持續補 XML 文件，閘門門檻需在儀表板設定合理值。

    - **Localization 字典結構性重複 (2026/08/09 記錄)**：SonarCloud 的 Duplications measures 將 `Localization.cs` 的 5 種語言字典鍵結構（鍵相同、值不同）判為重複（New Code 12 行、54.5%）。這是 i18n 字典資料結構的必然模式，且 repo 既有 4 個 143 行字典本就互相重複；消除需將 Localization 重構成「基底字典 + 語言覆寫」的架構級改動，留待 Localization 專項重構，不影響品質閘門（New Code 重複率 0.6% < 3%）。

- [x] **[R1-7] Per-Task Queue & Concurrent Conversion Infrastructure**：per-task 任務佇列與並行轉換基礎架構（主視窗排隊 UI 見 `[F1-18]`）。

    - 以 `tasks/task-{id}.tmp` 取代單一 `active.tmp` IPC，解決多個並行轉換互相覆蓋進度的問題。

    - 新增 `Task` API（StartTask / CompleteTask / ParkTask / DeleteTask / GetActiveTasks 等），支援 `Parked` 狀態與可配置保留天數。

    - 新增 `CLICKRA_DATA_DIR` 環境變數覆寫，支援可攜式執行與測試隔離。

    - 新增 `FileTypes` UI 檔案類型註冊表（pdf / word / excel / ppt / image），為 Fluent 儀表板重設計提供基礎。

    - Legacy `active.tmp` API 暫時保留，待 Clickra.CLI 遷移後移除（已於 2026-12-29 `refactor/tech-debt` 移除）。

- [x] **[R1-6] Dev Scaffolding Cleanup**：開發期清理與工具目錄收斂（v3.12.0 / 2026/10 完成）。

    - [x] **移除視覺分割測試後門**：移除 `ClickraCli.cs` 中硬編碼的測試 PDF 路徑與依執行檔名稱（`TestVisualSplitter` / `ClickraVisualSplitter`）自動進入視覺分割模式的開發測試邏輯，正式版本應僅由 CLI 旗標與參數驅動。

    - [x] **本機工具狀態隔離 (2026/08/11 完成)**：已將 `.freebuff/`（本機工具 SQLite 狀態）與 `Clickra.rar`（本機備份檔）加入 `.gitignore`，避免污染 git status 與誤提交。

    - [x] **廢棄目錄與零散檔案消除 (2026/10 完成)**：徹底移除歷史遺留的 `tools/` 與 `archive/` 目錄，將 24 個診斷腳本重構遷入 `scripts/diagnostics/`，清除 60+ 項靜態分析 anti-patterns 並抽換共用函式庫。

- [x] **[R1-8] Repository Hygiene & Tooling Governance**：倉儲治理與工具鏈規範化（2026/10 完成）。

    - **治理專案落實**：完成五階段重構（架構文件標準化、根目錄純淨化、腳本測試收斂、工具目錄廢止與診斷收納、文件體系化；原評估報告已封存至 [evaluation_report_20261012.md](development/archive/evaluation_report_20261012.md)）。

    - **自動化防護守衛**：引入 `scripts/tests/test_repo_hygiene.py`，以自動化測試守衛根目錄白名單、`docs/` 結構規範、嚴禁未經核准的散落檔案與工具目錄重現。

    - **PR 工具品質閘門強化**：升級 `scripts/pr_tool.py` 與 `scripts/sonar_audit.py`，完整可視化 SonarCloud 品質閘門（Quality Gate）、重複率（Duplication Density）、評級與安全性熱點狀態。

- [x] **[R1-9] Desktop Test Suite & CI Coverage Gate**：桌面端測試與覆蓋率門檻（已完成；規範見 [test_coverage_plan.md](specs/test_coverage_plan.md)，未達的目標與待接縫連到 [testing_status.md](development/testing_status.md)）。

    - 建立 `tests/Clickra.Desktop.Tests`，完成第 0～5 批補測，於 CI 啟用行／分支覆蓋率門檻（`scripts/measure_coverage.ps1 -CheckThresholds`）並整理本機 `scripts/ui_smoke.ps1` 截圖檢查。

    - 商店截圖由同一套畫面測試產生（`fix/store-search`，2026-12-30）：`scripts/store_shots.ps1` 用範例檔畫出五種語言的主視窗，CI 每次把圖片存成 `store-screenshots`（做法見 [local_build_notes.md](development/local_build_notes.md)）。



### 架構技術債（自 architecture_backlog.md 併入）

| # | 優先 | 問題 | 位置 | 建議 |
|---|---|---|---|---|
| D4 | ✅ | `LegacyActiveRecordStore` / `ConversionTaskProgressController` 仍保留舊相容紀錄寫入 | `Core/Storage/LegacyActiveRecordStore.cs`、`Core/Application/ConversionTaskProgressController.cs` | 與 `TaskProgressController.cs` 一併於下次會升版的 `refactor/` 移除或評估保留邊界；2026-12-29 已結案（`refactor/tech-debt`）：移除 `LegacyActiveRecordStore`、`ConversionTaskProgressController` 與 `TaskProgressController`；`src/` 已沒有任何地方讀寫 `active.tmp`，完成的工作一直都另外寫進 `history.log`，升級後不會少資料。舊版留下的 `active.tmp` 不讀也不刪（保留測試） |
| D5 | ✅ | 多個模組的用例直接呼叫靜態 `SettingsController` 讀全域設定，而非由呼叫端傳入 | `OfficeToPdfUseCaseBase.cs`、`ImageFormatConvertUseCase.cs`、`ImgCompressUseCase.cs`、`TranslatePdfUseCase.cs`、`MarkdownConversionUseCaseBase.cs`、`CompressPdfUseCase.cs`、`DecryptPdfUseCase.cs` | 若重構請求選項傳遞時可順便改由呼叫端注入；2026-12-29 已結案（`refactor/tech-debt`）：新增 `IConversionSettings`，由 `ConversionUseCases` 統一傳給九個用例（表列七個，加上 `PrintPdfUseCase`、`PdfToImageUseCase`），並加守衛測試防止再直接讀 `SettingsController` |
| D6 | ✅ | `LinuxContextMenuService.cs:99`（`csharpsquid:S3267` MINOR）：`foreach` 迴圈可簡化為 LINQ `Where` | `src/Clickra.Core/Modules/Sys/Settings/Application/LinuxContextMenuService.cs` | 2026-12-11 已處理：將篩選條件併入 `.Where(...)` |
| D7 | ✅ | `MacOsServicesProvider.cs:109`（`csharpsquid:S1192` MINOR）：`'MacOsServices'` 字串重複 4 次 | `src/Clickra.Desktop/Platform/MacOsServicesProvider.cs` | 2026-12-11 已處理：抽出 `LogCategory` 常數 |
| D8 | ✅ | `PdfCompressionEngine.cs:137,147`（`csharpsquid:S1192` MINOR ×2）：`'after'`（5 次）與 `'before'`（4 次）參數鍵字面量重複 | `src/Clickra.Core/Modules/Pdf/Compression/Processing/PdfCompressionEngine.cs` | 2026-12-11 已處理：抽出 `beforeParam`／`afterParam` 區域常數 |
| D9 | ✅ | `TestSuite.PdfCompression.cs:85`（`csharpsquid:S1192` MINOR）：`'zh-TW'` 字串重複 4 次 | `tests/Clickra.Core.Tests/TestSuite.PdfCompression.cs` | 2026-12-11 已處理：抽出 `zhTwLocale` 區域常數 |
| D10 | ✅ | `ActionOptionsViewModel.cs:358`（`csharpsquid:S2325` MINOR）：`PlatformDisabledImageFormatsText` 可改為 `static` | `src/Clickra.Desktop/ViewModels/ActionOptionsViewModel.cs` | 2026-12-11 已處理：補上 `SuppressMessage("SonarQube", "S2325", ...)`（Avalonia XAML 編譯繫結需使用執行個體屬性） |
| D11 | ✅ | `verify_cli_parity.py:20,193,225`（`python:S3776` 複雜度 16/15、`python:S1192` `"small.jpg"`×3 與 `"<HHII"`×9，CRITICAL ×3） | `scripts/verify_cli_parity.py` | 2026-12-11 已處理：抽出 `_build_png_row`、常數與 `tiff_entries` 迴圈 |
| D12 | ✅ | `PdfImageStreamCodec.IsSupportedJpegStream` 圈複雜度 35、`ProcessSingleImage` 圈複雜度 26（DeepSource C#） | `src/Clickra.Core/Modules/Pdf/Compression/Processing/PdfImageStreamCodec.cs` | 2026-12-11 暫不硬拆：PR #279 優先確保三平台壓縮行為一致與畫質下限正確，待後續壓縮改進 PR 一併拆分 JPEG marker 解析與決策子流程；2026-12-29 已結案（`refactor/tech-debt`）：JPEG 標頭解析拆成逐段讀取，單張圖片的流程拆成讀取、分類、編碼、選擇四步 |
| D13 | ✅ | `PdfCompressionBenchmark.InspectPdf` 圈複雜度 28 與複雜三元運算（DeepSource C# / SonarQube `S3776`） | `tests/Clickra.Core.Tests/PdfCompressionBenchmark.cs` | 2026-12-11 暫不硬拆：屬測試基準與報告輸出工具，待測試架構整併時拆分；2026-12-29 已結案（`refactor/tech-debt`）：`InspectPdf` 改為依串流種類分組統計，複雜三元運算移入具名函式；報告與比對圖片前後完全相同 |
| D14 | ✅ | `PdfCompressionSampleCorpus` 重複建立 `StringBuilder` 與 `S3776` 複雜度 21（DeepSource C# / SonarQube） | `tests/Clickra.Core.Tests/PdfCompressionSampleCorpus.cs` | 2026-12-11 暫不硬拆：屬七類測試樣本產生器，待測試架構整併時重構；另含 `S3267`（L32）與 `S1192`（L75 `'/DeviceRGB'`×8、L84 `'/XObject'`×8）；2026-12-29 已結案（`refactor/tech-debt`）：頁面與圖片物件改由共用函式建立，PDF 名稱集中到 `PdfKey`；七份樣本前後位元組完全相同 |
| D15 | ✅ | `PdfCompressionEngine.Optimize` `csharpsquid:S3776`（複雜度 20/15，CRITICAL） | `src/Clickra.Core/Modules/Pdf/Compression/Processing/PdfCompressionEngine.cs:34` | 2026-12-12 補錄（PR #279）：待後續壓縮重構拆出檔案掃描／報表收斂子步驟；2026-12-29 已結案（`refactor/tech-debt`）：`Compress` 拆成寫出壓縮檔與選擇要發布的檔案兩步，進度文字集中到一個類別 |
| D16 | ✅ | `PdfDrawnImageAnalyzer` `S3776`×3（L49 16/15、L76 28/15、L149 29/15）、`S107`（L149 8 參數）、`S8969`（L58 `!`） | `src/Clickra.Core/Modules/Pdf/Compression/Processing/PdfDrawnImageAnalyzer.cs` | 2026-12-12 補錄（PR #279）：CTM 矩陣分析流程待後續獨立拆函式與封裝選項物件；2026-12-29 已結案（`refactor/tech-debt`）：改為每個 PDF 繪圖指令一個函式，掃描結果集中在一個物件；圖片繪製尺寸前後相同 |
| D17 | ✅ | `PdfImageStreamCodec` 其餘 SonarQube 項目：`S3776`×5（L61/368/766/846/915）、`S107`×5（8–10 參數）、`S1854`×2（L353/823）、`S1172`（L846 `document`）、`S8969`×5、`S1192`（L87 `'/Image'`×5） | `src/Clickra.Core/Modules/Pdf/Compression/Processing/PdfImageStreamCodec.cs` | 2026-12-12 補錄（PR #279）：與 D12 合併於後續壓縮重構時引入工作項目 context record 並清理冗餘賦值；2026-12-29 已結案（`refactor/tech-debt`）：引入 `ImageOptimizationRun` 等工作物件取代長參數；順帶修正部分點陣圖被釋放兩次；輸出位元組、決策與進度前後相同 |
| D18 | ✅ | `PdfLosslessStreamOptimizer` `S3776`×2（L47 36/15、L554 18/15）、`S107`（L437 8 參數）、`S1854`（L168 `decoded`）、`S1172`（L474 `document`）、`S8969`×3、`S1192`（L153）、`S3267`（L559） | `src/Clickra.Core/Modules/Pdf/Compression/Processing/PdfLosslessStreamOptimizer.cs` | 2026-12-12 補錄（PR #279）：待無損串流最佳化模組重構時一併拆分；2026-12-29 已結案（`refactor/tech-debt`）：拆成挑選串流、準備批次、找最小編碼三步，共用列濾波與色彩通道判斷；輸出前後相同 |
| D19 | ✅ | `ManagedPixelResizer` `S107`×3（L106 13 參數、L149 9 參數、L205 10 參數） | `src/Clickra.Core/Rendering/ManagedPixelResizer.cs` | 2026-12-12 補錄（PR #279）：可於後續重構為 `ResampleSpanPlan` readonly struct 封裝軸向權重參數；2026-12-29 已結案（`refactor/tech-debt`）：以 `AxisPlan`／`ResamplePlan`／`RowBlend` 封裝軸向權重；縮放像素前後相同 |
| D20 | ✅ | `fetch_pdf_public_samples.py` `python:S1192`×2（L20 `"CC BY-SA 4.0"`×3、L28 `"CC BY 4.0"`×3，CRITICAL） | `scripts/fetch_pdf_public_samples.py` | 2026-12-12 補錄（PR #279）：抽出授權字串常數即可；2026-12-29 已結案（`refactor/tech-debt`）：抽出 `CC_BY_4`、`CC_BY_SA_4` 常數 |
| D21 | ✅ | 測試專案 SonarQube 項目：`PdfCompressionBenchmark`（`S3776`×4、`S107`×2、`S3267`×2）、`Program.cs`（`S3776` 20/15）、`TestSuite.BitmapService.cs`（L25 `S3776` 24/15）、`TestSuite.PdfCompression.cs`（L34 `S3776` 45/15、`S1192`×12） | `tests/Clickra.Core.Tests/` | 2026-12-12 補錄（PR #279）：與 D13／D14 併入後續測試架構整併處理；2026-12-29 已結案（`refactor/tech-debt`）：四個測試檔依情境拆開，重複字串改用 `PdfKey`；原本一個長測試拆成六個，斷言與門檻不變 |
| D22 | ✅ | 已於 PR #280 解決：拆出 `RegisterPrintLayoutTests`、`RegisterCupsAndRotationTests`、`RenderSampleAndRecord`、`ExtractCellInkMask` 與 `TestSuite.PdfToImage` 輔助函式 | `tests/Clickra.Core.Tests/`、`scripts/tools/PdfiumProbe/` | 2026-12-15 已結案（PR #280） |
| D23 | ✅ | 已於 PR #280 解決：拆出 `TryMatchCmapSubtable`、`CheckFormat4Segment` 降低 `PdfiumFallbackFontProvider` 複雜度 | `src/Clickra.Core/Rendering/PdfiumFallbackFontProvider.cs` | 2026-12-15 已結案（PR #280） |
| D24 | ✅ | 已於 PR #280 解決：拆出 `CupsPrintParser`、`CupsVectorPdfBuilder`、`PdfPrintProcessor` 輔助函式並引入 `PrintSheetRenderRequest` | `src/Clickra.Core/Modules/Pdf/Print/` | 2026-12-15 已結案（PR #280） |
| D25 | ✅ | 已於 PR #280 解決：拆出 `LoadDocumentLocked`、`TryDetectMissingChar`、`ClassifyCjkUnifiedByCharset`、`TryMapDefaultSysFont` 並集中標註 `PdfiumNative` | `src/Clickra.Core/Rendering/PdfiumPdfPageRenderer.cs` | 2026-12-15 已結案（PR #280） |
| D26 | ✅ | 已於 PR #280 解決：拆出 `ImageDpiMetadataHelper` 與 `PdfToImageProcessor` 輔助函式 | `src/Clickra.Core/Rendering/`、`src/Clickra.Core/Modules/Pdf/ToImage/` | 2026-12-15 已結案（PR #280） |
| D27 | ✅ | 已於 PR #280 解決：拆出 `App.axaml.cs`、`PrintPreviewViewModel.cs`、`SplitWorkspaceViewModel.cs`、`ZoomPreviewViewModel.cs` 輔助函式並修正靜態/LINQ 問題 | `src/Clickra.Desktop/` | 2026-12-15 已結案（PR #280） |
| D28 | ✅ | CI 工作流與樣本生成腳本代碼氣味：`.github/workflows/ci.yml`（L323, L337 `S7677` stderr 重定向）、`scripts/gen_missing_glyph_probe_pdfs.py`（L42, L45 `S1192` 字典字面量重複） | `.github/workflows/`、`scripts/` | 2026-12-12 已處理（PR #280）：重定向 stderr 並抽出模組常數 |
| D29 | ✅ | SonarCloud 主線累積的 302 個舊問題（安全性 71、可靠性 2、可維護性 229，共 31 種規則） | `src/`、`tests/`、`scripts/`、`docs/architecture/diagrams/viewer.css` | 2026-12-29 已結案（`refactor/tech-debt`）：全部改寫，前後輸出比對相同；只有 `src/ClickraShell/ComVTables.cs` 保留兩處標註（COM 回呼函式的位址只能在 unsafe 程式碼取得，`DllCanUnloadNow` 必須維持匯出方法）。SonarCloud 掃描 PR #282 後確認 302 個都會在合併後關閉，沒有新問題 |
| D30 | ✅ | DeepSource 主線 42 個舊問題（17 種，多為寫法） | `src/ClickraShell/`、`src/Clickra.CLI/Cli/`、`src/Clickra.Core/`、`tests/PdfRegression/` | 2026-12-29 已結案（`refactor/tech-debt`）：全部修正，PR #282 掃描新列出的 30 個也一併處理；CLI 收到錯誤輸入時改為正常結束，結束碼仍為 1 |
| D31 | ✅ | 4.0 移除舊介面後沒人呼叫的程式，以及被吞掉的錯誤 | `ConversionTaskCleanup`、`DashboardPresentationController`、`PdfPrintPreviewQuery`、`PrintTextKeys`、`PrintBatchPlanner`、`ClickraShellProcess` | 2026-12-29 已結案（`refactor/tech-debt`）：前四個移除；列印預覽改用 `PrintBatchPlanner`，不再自己算一次；桌面版結束時重新呼叫 `ClickraShellProcess`，補回 4.0 漏接的步驟（清掉右鍵選單殘留程序，避免解除安裝時顯示仍在執行）；PDF 翻譯略過的步驟寫入記錄檔 |
| D32 | ⚪ | 架構圖仍畫 3.x 的 Fluent 與原生視窗，沒有桌面版 | `scripts/architecture/generate_layers.py`、`docs/architecture/diagrams/` | 2026-12-29 盤點時發現：卡片清單要依 4.x 重寫，且產生器需要在 Windows 以 MSBuild 建置整個方案才能讀出引用關係，因此未併入 `refactor/tech-debt` |
| D33 | ✅ | Windows 安裝套件沒有附 Visual C++ 執行檔（`vcruntime140.dll`） | `scripts/build_common.ps1`、`packaging/msix/` | 2026-12-29 檢查命令列版時發現（`feat/unix-installers`）：`libwebp.dll` 需要它，但 Windows 沒有內建；沒裝過 Visual C++ 可轉散發套件的電腦可能無法讀寫 WebP。命令列版的 zip 已補上。同日於 `refactor/test-seams` 結案：4.2.4.0 的打包紀錄確認 Store 套件沒有這個檔案，而四個 `libwebp*`／`libsharpyuv` 執行檔的匯入表都需要它；選擇隨附檔案，因為命令列版已用同一種做法，也不必讓 Store 另外下載相依套件。缺檔就不能打包；CI 用 `scripts/add_vc_runtime.ps1` 檢查 `libwebp.dll` 沒有它就載入失敗、有它就能載入，並用 `scripts/check_windows_imports.py` 檢查其他執行檔 |
| D34 | ✅ | 只裝一部分 Microsoft Office 的電腦，右鍵精簡視窗會說「找不到 Office 轉檔工具」 | `src/Clickra.Desktop/ViewModels/CompactProgressViewModel.cs`（`PrepareRunAsync`） | 2026-12-29 補測試時發現（`refactor/test-seams`）：轉檔前檢查的是 Word、Excel、PowerPoint 三個都有，所以只有 Word、又沒有 LibreOffice 時，Word 檔也不會開始轉；主視窗與安靜模式只檢查需要的那一個，不受影響。同一分支結案（依使用者指示一併修正）：改用 `LibreOfficeSettingsController.HasEngineFor`，只看該檔案需要的程式或 LibreOffice；先補了修正前會失敗的測試 |
| D35 | ⚪ | macOS／Linux 打不開路徑含有 `"` 的資料夾 | `src/Clickra.Desktop/ViewModels/ExternalOpener.cs` | 2026-12-29 補測試時發現（`refactor/test-seams`）：參數是一整串加引號的文字，路徑本身有引號就會斷開；改用 `ArgumentList`。Windows 檔名不能有引號，不受影響 |
| D36 | ⚪ | 沒有 Windows 中文字型的電腦，Markdown 轉 PDF 的中文變成方框 | `src/Clickra.Core/Fonts/ClickraFontResolver.cs`、`PlatformFontResolver` | 2026-12-30 改學術範本時發現（`feat/academic-columns`）：字型只依 Windows 檔名尋找（`kaiu.ttf`、`msjh.ttc`），找不到就退回沒有中文字的字型；在 Linux 上改動前的版本也一樣，預設與學術範本都會。macOS 用同一段程式，沒有實際試過。需要改找各系統自帶的中文字型（如 macOS 的「標楷體-繁」、Linux 的 Noto CJK）。Word 輸出只寫字型名稱，不受影響 |

## 4. 維護、診斷與離線轉檔插件 (Diagnostics & Offline Fallback)

- [x] **[F3-1] One-click Diagnostic Feedback**：一鍵診斷回報與郵件反饋（v3.0.9）。

    - 提供本地 Native AOT 診斷日誌記錄。於 Dashboard 實作一鍵郵件回報功能，自動打包診斷日誌與系統資訊，透過 Gmail 網頁開啟預設撰寫畫面（並支援標準 mailto: 協議連結作為系統預設郵件用戶端之備用方案）。

- [x] **[F3-2] Multi-language Diagnostic Feedback Mail**：多語系一鍵診斷回報信件草稿（已完整實作）。

    - 依據使用者目前的介面語言，自動撰寫對應語言的 Gmail/mailto 郵件草稿內容與主旨（支援繁中、簡中、英文、日文、韓文 5 國語言）。

- [x] **[F3-3] Local LibreOffice Fallback Engine**：本地免 Office 離線轉檔引擎（v3.5.0）。

    - 已改採 LibreOffice 官方 MSI 作為免費備援引擎來源，並由 Clickra 以內建 manifest 管理下載 URL、版本與 SHA256，避免使用者自行尋找安裝檔或手動指定 `soffice.exe`。

    - 已加入 Auto / Microsoft Office / LibreOffice 引擎選擇、安裝狀態提示、版本相同時避免重複重裝、以及解除安裝後的 pending restart 狀態顯示。

- [ ] **[F3-4] Remote Manifest & Website Integration**：LibreOffice 遠端 manifest 與宣傳頁整合。

    - 在 Clickra 宣傳頁與 GitHub Pages 架構完成後，將 LibreOffice manifest 從純內建資料擴充為可更新的遠端 manifest，讓新版本 LibreOffice 發佈時可不必等待 Clickra 主程式更新。

    - 增加 manifest 簽章或 checksum metadata 防護，確保遠端資料來源可驗證且可回退到內建 manifest。

- [ ] **[F3-5] LibreOffice Setup Maintenance UX**：LibreOffice 安裝維護體驗強化。

    - **v3.11.0 進度**：新增既有系統 LibreOffice 納管、唯一 MSI ProductCode 與 soffice.exe 路徑綁定，以及解除安裝前的 fail-closed 身分重新驗證；32/64 位元雙安裝、路徑不符或 MSI 身分不明時維持未納管。下載續傳、代理/企業網路提示與安裝取消復原仍待後續完成。

    - 補強下載中斷續傳、代理/企業網路提示、安裝取消復原、以及 Windows Installer pending restart 場景的更細緻狀態說明。

- [ ] **[F3-6] Office Engine Abstraction & Integration Tests**：Office 轉檔引擎抽象化與整合測試。

    - [x] 將 `PowerShellHelper.ExportOfficeToPdf` 目前直接讀取設定、呼叫 Microsoft Office COM 與 LibreOffice process 的流程抽出可測試的 engine resolver/strategy（`IOfficeConversionStrategy`，`v3.19.9.0` 完成）。

    - [ ] **Office 改走 COM（免 PowerShell）**：Word／Excel／PowerPoint 轉 PDF 改以 NativeAOT 相容 COM 直調，取代背景 PowerShell 呼叫；右鍵安靜模式的完成通知同樣改為直接呼叫 Windows（規範見 [office_com_direct_plan.md](specs/office_com_direct_plan.md)）。程式與自動測試已完成（2026-12-29，`refactor/office-com-direct`），使用者已確認真正的 Office 轉檔正常，通知待實機驗收。

    - [x] 補上 Auto / Microsoft Office / LibreOffice 模式、Microsoft Office 失敗後 LibreOffice fallback、無可用引擎、pending restart 與使用者指定引擎等整合測試，避免只能靠實機手測驗證（2026-12-29，`TestSuite.OfficeExport`，以假的 Office 執行真正的轉檔流程）。



## 5. PDF 無障礙化與自動標籤 (PDF Accessibility & Auto-Tagging)

- [ ] **[F4-1] PDF Accessibility Audit & WTPDF Rebuild**：PDF 無障礙稽核與 WTPDF 重建。

    - 借鑑 `OpenDataLoader` 與 PDF Association 倡導之規範，對輸入 PDF 進行無障礙 Tag 稽核，判定是否已標記結構樹以供讀屏軟體正常閱讀。

    - 對無標籤的 PDF，實現 100% 本地或 AI 輔助的自動標籤化 (Auto-Tagging)，重建 Headings、List、Table 結構樹，並輸出符合 WTPDF 標準的無障礙 Tagged PDF，協助解決全球無障礙法規合規需求（如 EAA、ADA 508）。

    - **WTPDF 合規與驗證**：遵循 PDF Association 的 WTPDF 規範，並於核心增加結構驗證模組，提供初步結構合規性稽核報告。



## 6. 功能演進期程與能力覆蓋矩陣 (Roadmap Phases & Capability Coverage)



為追趕並超越同類全功能本地轉檔工具（如 Filee），Clickra 依據「**維持 NativeAOT 零依賴優勢、核心功能先行、UI 隨後承接**」的方針，分三階段系統性補齊轉檔生態：



### 實施階段規劃 (Implementation Phases)



```mermaid

flowchart TD

    subgraph Phase1["Phase 1: 高頻轉檔缺口補齊 (近期重點)"]

        F2_10["[F2-10] PDF to Image (長圖拼接)"]

        F2_32["[F2-32] 結構化資料互轉 (JSON/YAML/TOML/XML/CSV)"]

        F2_34["[F2-34] 現代影像與圖標 (SVG/AVIF/TIFF/ICO)"]

    end



    subgraph Phase2["Phase 2: 架構升級與複合管線 (中期目標)"]

        F2_33["[F2-33] Graph-based RoutePlanner (多跳圖路由)"]

        F2_35["[F2-35] 壓縮封裝與解壓 (ZIP/7Z/TAR/GZ)"]

        F2_11["[F2-11] PDF to PPTX (排版保真/文字重構)"]

    end



    subgraph Phase3["Phase 3: 多媒體與通用文件擴展 (中長期拓展)"]

        F2_36["[F2-36] 輕量影音抽取與 GIF (Media Utilities)"]

        F2_37["[F2-37] 電子書與富文字 (EPUB/RTF/TXT)"]

        F2_9["[F2-9] PDF 進階極限壓縮 (DFS GC/JBIG2)"]

    end



    Phase1 --> Phase2

    Phase2 --> Phase3

```



### 領域能力對照矩陣 (Clickra vs. 全能轉檔工具)



| 領域分類 | 格式與能力範圍 | Clickra 現況 (v4.0.2.0) | 目標里程碑 | 預期技術策略 |

| :--- | :--- | :--- | :--- | :--- |

| **PDF 核心操作** | 合併、分割、密碼移除、PDF 壓縮、列印預覽 | ✅ 完整支援 (v4.0.2.0，含處理中現場解鎖) | `[F2-9]` 極限壓縮 | 內建 DFS GC、Object Streams、JBIG2 |

| **Office 轉 PDF** | Word / Excel / PPT → PDF | ✅ Office + LibreOffice 雙引擎 | `[F3-6]`、`office_com_direct` | NativeAOT COM 直調 + LibreOffice 備援 |

| **PDF 導出轉檔** | PDF → Image (PNG/JPG/WEBP/長圖) | 🟡 階段一頁面匯出已支援 | `[F2-10]` | 原生 Direct2D/WIC，免重型依賴 (v3.17.0 頁面批次匯出) |

| **PDF 簡報還原** | PDF → PPTX | 🟡 可編輯模式已支援 (v4.3.0.0) | `[F2-11]` | 原樣保真圖片嵌入 + 結構重構模式 |

| **PDF 轉 Markdown** | PDF（學術論文）→ Markdown | ✅ 已發布（4.8.0.0） | `[F2-17]` | 純 C# 本機解析；公式轉 LaTeX，圖與複雜表格存成圖片 |

| **簡繁轉換** | Word、TXT、Markdown、字幕 | ✅ 已支援（v4.5.0.0） | `[F2-24]` | Word 內建轉換，或以 OpenCC 為底的詞庫；讀得懂 Big5 與 GBK |

| **學術論文翻譯** | PDF Math Translate (公式保護) | ✅ 獨家純 C# AOT 引擎 | `[F2-16]` 雙語對照 | MyMemory / OpenAI 相容介面 / DeepL API 安全遷移 |

| **影像格式互轉與處理** | PNG, JPG, WEBP, GIF, HEIC 互轉、壓縮、拼接長圖、旋轉、翻轉、裁切、轉/合併 PDF | ✅ 完整支援 (v4.0.2.0；旋轉與裁切 v4.7.0.0) | `[F2-34]` 現代影像 | 補齊 SVG, AVIF, TIFF, BMP, ICO 圖標包 |

| **資料夾與檔案批次命名** | 規則引擎、流水號、正則替換、安全交換更名 | ✅ 完整支援 (v3.18.0) | `[F2-21]` 批次命名 | 兩階段交換暫存目錄、即時差異高亮 |

| **結構化資料** | JSON, YAML, TOML, XML, CSV | ❌ 尚未具備 | `[F2-32]` | 純 C# 記憶體資料樹，零外部依賴 NativeAOT |

| **多跳路由管線** | 自動圖路由 (例如 Word → PDF → PNG) | ❌ 僅 1:1 直連 | `[F2-33]` RoutePlanner | Dijkstra 最短路徑搜尋，原子化中繼生命週期 |

| **壓縮檔管理** | ZIP, 7Z, TAR, GZ 打包與解壓 | ❌ 尚未具備 | `[F2-35]` | 內建 System.IO.Compression，Zip Slip 防護 |

| **輕量多媒體** | 影片抽音訊 (MP3/WAV)、影片轉動態 GIF | ❌ 尚未具備 | `[F2-36]` | Windows Media Foundation COM 或本機調度 |

| **電子書與排版** | Markdown 轉 PDF/DOCX，DOCX 轉 Markdown，EPUB 互轉 | ⚠️ Markdown 轉 PDF/DOCX、DOCX 轉 Markdown 已支援 | `[F2-37]` EPUB | 純 C# 解析 XHTML/CSS，產出標準 EPUB/PDF |



