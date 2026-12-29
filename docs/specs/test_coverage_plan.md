# 補齊測試覆蓋

> 狀態：六批已完成（Batch 0～5，2026-12-06），目標未達（Core 78.6%／58.8% vs 82%／65%、Desktop ViewModel 66.2%／45.2% vs 70%／50%），之後以 [testing_status.md](../development/testing_status.md) 為準。
> 里程碑：[R1-9] Desktop Test Suite & CI Coverage Gate
> 範圍：`tests/`、量測腳本與 CI；原則上不改 `src/`（見第 5 節）。
> 寫本計畫前已對照 `.agent/guidelines.md` 與 `release_guideline.md`。

## 1. 現況（2026-12-05 量測，`scripts/measure_coverage.ps1`）

| 專案 | 行覆蓋率 | 分支覆蓋率 | 未覆蓋行數 |
| :--- | ---: | ---: | ---: |
| `Clickra.Core` | 76.88% | 56.79% | 6,336 |
| `Clickra.Desktop` | 10.39% | 8.32% | 8,603 |

618 個測試中，118 個是掃原始碼的守衛，500 個實際執行程式碼。

新介面幾乎沒有測試。最嚴重的幾個：

| 檔案 | 行覆蓋率 | 說明 |
| :--- | ---: | :--- |
| `ConvertViewModel.cs` | 0%（883 行） | 整個轉檔流程的中樞；4.0.1.0 的排隊就是改這裡 |
| `ConversionExecutionSession.cs` | 3.9% | 每件工作的執行、停止、暫停讓出、接回 |
| `SettingsViewModel.cs` | 0% | |
| `HistoryViewModel.cs`、`HistoryRowHost.cs`、`HistoryRowViewModel.cs` | 0% | 再處理一次、繼續、待繼續 |
| `ConversionJobItemViewModel.cs` | 0% | 首頁「進行中」每一列的文字與按鈕 |
| `CompactProgressViewModel.cs` | 32%（分支 12%） | 右鍵精簡視窗的七個狀態與四種選項畫面 |
| `ActionOptionsViewModel.cs` | 32%（分支 16%） | 所有選項對應到實際轉檔參數 |
| `PrintPreviewViewModel.cs` | 20% | |

只有 `ConversionJobQueue.cs`（85%）是照「先寫測試」做的。

**為什麼會這麼低**：測試專案沒有引用 `Clickra.Desktop`，現有的少數 Desktop 測試是在執行期用反射載入 DLL，寫起來很費力，所以大家都繞過去，改用截圖驗收。這是結構問題，要先解決。

## 2. 目標

不追求 100%。目標是「邏輯層的主要流程與分支都有測試，之後只能往上」。

| | 現在 | 目標 |
| :--- | ---: | ---: |
| Desktop ViewModel 行覆蓋率 | 約 10% | 70% 以上 |
| Desktop ViewModel 分支覆蓋率 | 約 8% | 50% 以上 |
| `ConvertViewModel`、`ConversionExecutionSession`、`CompactProgressViewModel` | 0%～32% | 各 75% 以上 |
| Core 行覆蓋率 | 76.9% | 82% 以上 |
| Core 分支覆蓋率 | 56.8% | 65% 以上 |

目標數字在第 1 批做完後依實際難度檢討一次，調整須經使用者同意。

不在目標內（留實機驗收）：真的呼叫 Office、LibreOffice、印表機、Shell 的路徑；AXAML 畫面的外觀。

## 3. 分批（每批一個 PR，只加測試）

**第 0 批：基礎**（分支 `chore/measure-test-coverage`，已有量測腳本）
- 新增 `tests/Clickra.Desktop.Tests`，**直接引用** `Clickra.Desktop`，不再用反射。執行方式與現有測試一致（同一種執行器、同樣進 CI）。需要 UI 執行緒的用 Avalonia 的 headless 模式（`Avalonia.Headless` `12.1.6`）。
- 每個測試用自己的暫存 `CLICKRA_DATA_DIR`，不得碰使用者的資料夾。
- CI 加一步跑量測，把報告存成 artifact；先不設門檻。
- 既有用反射寫的 Desktop 測試搬到新專案。
- **第 0 批的 `net8.0` 編法限制與後續**：
  - 由於 `Clickra.Desktop.csproj` 目前僅在 `-r win-*` 下切換至 `net8.0-windows10.0.19041.0`，`ProjectReference` 不會傳遞 `RuntimeIdentifier`，因此目前 `Clickra.Desktop.Tests` 參考到的 `Clickra.Desktop` 與 `Clickra.Core` 皆為 `net8.0` 編法，**Windows 專屬路徑（`Windows.Data.Pdf`、WIC）走不到**。
  - 需要這些路徑的測試先不硬寫，集中列在下方「**待 Windows 目標**」清單。
  - `Clickra.Desktop.Tests` 本身已採用 `net10.0-windows10.0.19041.0`；`Clickra.Desktop.csproj` 改為 multi-targeting（`<TargetFrameworks>net8.0;net8.0-windows10.0.19041.0</TargetFrameworks>`）的改動併入 `refactor/remove-legacy-ui`；待該 PR 合併後，讓參考的 `Clickra.Desktop` 與 `Clickra.Core` 解析至 Windows 目標（`net8.0-windows10.0.19041.0`）、全部重跑，並補上清單裡的測試。

**第 1 批：轉檔流程與排隊**（最優先，剛大改、出錯會丟使用者的工作）
`ConvertViewModel`、`ConversionExecutionSession`、`ConversionJobItemViewModel`、`ConversionSession`。用小的真實 PDF 跑真的 Core 流程（不靠 Windows 引擎的動作：壓縮、合併、分割）。
- 放檔案 → 選動作 → 開始 → 完成；停止（完成幾個、剩幾個）；有檔案失敗。
- 只有 1 件時停在細節畫面；第 2 件開始後回首頁。
- 兩件同時；第三件排隊；先做這個（讓出、接回、檔案數齊全）；移除；已暫停的停止。
- 工作排隊後改設定，仍用排隊當下的選項。
- 需要密碼：最後才問、略過、全部停止。
- 每一列的文字與按鈕在各狀態下正確（包含這次修過的三處）。

**第 2 批：右鍵精簡視窗與選項**（已完成於 `test/compact-and-options`）
`CompactProgressViewModel`、`ActionOptionsViewModel`、`RenameWorkspaceViewModel`、`SplitWorkspaceViewModel`、`TemplateCardViewModel`、`ZoomPreviewViewModel`。
- [x] `CompactProgressViewModel` 狀態切換（`Options` / `Processing` / `NeedsPassword` / `Succeeded` / `HasSkipped` / `HasFailed`）、自動關閉事件與滑鼠懸停暫停提示；四種選項畫面（列印 `760x620`、批次改名 `720x520`、Markdown `720x500`、分割 `680x480`）的「取消＝不執行、不寫歷史」（`WaitingForEngine` / `MissingOfficeTool` 留待「待接縫」）。
- [x] 各命令選項值對應到實際執行參數（壓縮、圖片壓縮、PDF 轉圖片、翻譯、解密、圖片轉格式、Markdown、分割、批次改名；列印依本機探測到的印表機驗證選取保留與參數輸出，無實體印表機替身注入留待「待接縫」）。
- [x] `CompactProgressViewModel` 透過真實 Core 流程執行 `pdf2img` 與 `split-pdf`。

**第 2 批後覆蓋率快照（2026-12-05，`test/compact-and-options`）：**
- `Clickra.Core`：行覆蓋率 `77.46%`（21,232 / 27,409）、分支覆蓋率 `57.39%`（8,068 / 14,058）
- `Clickra.Desktop`：行覆蓋率 `27.20%`（2,616 / 9,619）、分支覆蓋率 `29.73%`（1,300 / 4,373）
- 關鍵檔案：`CompactProgressViewModel.cs` `63.62%`（分支 `44.09%`）、`ActionOptionsViewModel.cs` `67.81%`（分支 `50.00%`）、`SplitWorkspaceViewModel.cs` `77.70%`（分支 `61.69%`）、`RenameWorkspaceViewModel.cs` `74.07%`、`ZoomPreviewViewModel.cs` `65.48%`、`TemplateCardViewModel.cs` `79.01%`。

**第 3 批：歷史、設定、主視窗**（已完成於 `test/history-settings-shell`）
`HistoryViewModel`、`HistoryRowHost`、`HistoryRowViewModel`、`SettingsViewModel`、`MainWindowViewModel`、`OrderWorkspaceViewModel`、`ConvertActionCatalog`、`PrintPreviewViewModel`。
- [x] 歷史分頁：日期分組、篩選（全部／成功／失敗）、展開／收合、「再轉一次」、清除歷史確認（取消保留／確認清空）、暫停任務於處理中擋下「繼續」並顯示提示、停止暫停任務。
- [x] 設定與主視窗：設定變更存檔並於重開 `SettingsViewModel` 後讀回、處理中擋「立即重新開啟」（`CanRestartNow` / `RestartNow`）、主視窗分頁切換與 `OpenSettings` 導向。
- [x] 合併排序與列印預覽：`OrderWorkspaceViewModel` 上下移動／反轉／排序／輸出名稱選項；`PrintPreviewViewModel` 多檔切換、每張頁數與範圍重算、放大預覽開關（關閉主視窗詢問對話框位於 `MainWindow.axaml.cs`、`HistoryRowHost` 遺失檔案挑選與 `ExternalOpen` 留待「待接縫」／實機驗收）。

**第 3 批後覆蓋率快照（2026-12-06，`test/history-settings-shell`）：**
- `Clickra.Core`：行覆蓋率 `77.62%`（21,275 / 27,409）、分支覆蓋率 `57.46%`（8,078 / 14,058）
- `Clickra.Desktop`：行覆蓋率 `32.39%`（3,116 / 9,619）、分支覆蓋率 `34.46%`（1,507 / 4,373）
- 關鍵檔案：`MainWindowViewModel.cs` `80.95%`、`OrderWorkspaceViewModel.cs` `90.59%`、`PrintPreviewViewModel.cs` `78.07%`、`HistoryViewModel.cs` `60.77%`、`HistoryRowViewModel.cs` `56.58%`、`SettingsViewModel.cs` `56.42%`、`HistoryRowHost.cs` `11.54%`、`ConvertActionCatalog.cs` `100.00%`。

**第 4 批：Core 的缺口**（已完成於 `test/core-coverage-gaps`）
- [x] **0% 檔案呼叫盤點**：
  - **無人呼叫（已於 2026-12-29 `refactor/tech-debt` 移除）**：`TaskProgressController.cs`（77 行）、`ConversionTaskProgressController.cs`（16 行，舊視窗進度遺留）。
  - **有人呼叫**：`PdfAnnotationPatternBuilder`、`PdfAnnotationTextMatcher`、`PdfAnnotationSpatialMatcher`、`PdfFontStripper`、`PdfVectorMarkerRenderer`（由 `PdfTranslatedPdfRebuilder` / `PdfTranslatedParagraphRenderer` 呼叫，僅 `--no-fixtures` 未跑到學術 PDF 重建）；`LegacyActiveRecordStore`（由 `ClickraStorage.LegacyActiveRecord` 呼叫）。
- [x] **補測項目**：`PdfAnnotationPatternBuilder`（0%→65.34%）、`PdfAnnotationTextMatcher`、`BatchRenameUseCase`（10.74%→40.50%）、`SettingsPresentationController`（21.43%→55.19%）、`PdfPageThumbnailRenderer`（21.50%→24.30%）、`PdfPrintProcessor` 頁面尺寸／方向讀取、`PowerShellHelper` / `LibreOfficeHelper` / `LibreOfficeEngineInstaller` 無外部行程純邏輯與 SHA256 驗證（`ConversionExecutionController` 已於第 1～3 批達 86.25%）。

**第 4 批後覆蓋率快照（2026-12-06，`test/core-coverage-gaps`）：**
- `Clickra.Core`：行覆蓋率 `78.45%`（21,502 / 27,409）、分支覆蓋率 `58.28%`（8,193 / 14,058）
- `Clickra.Desktop`：行覆蓋率 `32.38%`（3,115 / 9,619）、分支覆蓋率 `34.44%`（1,506 / 4,373）

**第 5 批：門檻與畫面檢查**（已完成於 `chore/coverage-gate`）
- [x] CI 設門檻：`scripts/measure_coverage.ps1 -CheckThresholds` 與 `.github/workflows/ci.yml` 啟用門檻檢查（以 CI 無夾具實測 `Clickra.Core` `77.72%` / `57.44%`、`Clickra.Desktop` CI 實測 `31.93%` / `33.16%` 減 1 個百分點為下限：`Core >= 76.72% / 56.44%`、`Desktop >= 30.93% / 32.15%`）。
- [x] 整理本機 UI smoke 腳本 `scripts/ui_smoke.ps1`（搭配 `Clickra.Desktop.Tests --ui-smoke`）：開主視窗三個分頁、18 個動作頁、右鍵七種狀態與四種選項畫面，深色淺色各一輪共 64 張截圖放 `tmp\ui-smoke\run-<timestamp>\`，任一畫面開不起來或空白即失敗。只在本機跑，不進 CI。

### 待 Windows 目標（需 `net8.0-windows10.0.19041.0` 的測試項目）

以下項目依賴 `Windows.Data.Pdf` 或 WIC，於 `refactor/remove-legacy-ui`（multi-targeting）合併後在 `test/desktop-windows-target` 補測：
- [x] `SplitWorkspaceViewModel` / `PdfPageThumbnailRenderer`：PDF 頁面縮圖載入與尺寸。
- [x] `pdf2img` 透過 Desktop 流程執行（`ConvertViewModel` 輸出 PNG；`CompactProgressViewModel` 留待第 2 批）。
- [x] `PrintPreviewViewModel`：實際 PDF 頁面影像渲染與縮圖顯示。
- [x] `img-to-jpg` / `img-to-heic` WIC 圖片編解碼流程。
- [x] `ConvertViewModel` 兩處接縫測試：10 秒完成橫幅自動收起（`scheduleAutoDismiss`）、Gated Backend 驗證「先做這個」讓出與接回（`IConversionExecutionBackend`）。

**第 1 批 + Windows 目標後覆蓋率快照（2026-12-05，`test/desktop-windows-target`）：**
- `Clickra.Core`：行覆蓋率 `77.43%`（21,224 / 27,409）、分支覆蓋率 `57.36%`（8,063 / 14,058）
- `Clickra.Desktop`：行覆蓋率 `23.10%`（2,222 / 9,619）、分支覆蓋率 `23.83%`（1,042 / 4,373）
- 關鍵檔案：`ConvertViewModel.cs` `57.55%`（分支 `33.77%`）、`ConversionExecutionSession.cs` `75.19%`（分支 `64.53%`）、`ConversionJobItemViewModel.cs` `73.00%`、`ConversionJobQueue.cs` `88.20%`、`SplitWorkspaceViewModel.cs` `66.19%`、`PrintPreviewViewModel.cs` `56.34%`、`CompactProgressViewModel.cs` `36.07%`（待第 2 批）。

## 4. 測試怎麼寫

- 測行為，不測實作：用「使用者做了什麼、看到什麼」命名與斷言，不檢查私有欄位。
- 不為了數字寫沒有斷言的測試。
- 發現產品 bug：**不要順手修**。先寫一個會失敗的測試並標記為已知問題，回報後另開 `fix/` 分支處理。
- 測試不得依賴執行順序、真實時間（10 秒自動收起那類要能注入時間）或這台機器的設定。

## 5. 需要改 `src/` 才測得到時

照規則，改到 `src/` 的 PR 必須升版、合併就上架。所以：
- 測試 PR 一律不改 `src/`。
- 需要加接縫才測得到的地方（例如注入時間、把靜態呼叫換成介面），**先列出來，不要動**。累積到一批後開一個 `refactor/` PR 一次處理，升版類型屆時由使用者決定。
- 在那之前，該處先標記「待接縫」，不計入當批的目標。

## 6. 提交與回報

- 分支：第 0 批用現有的 `chore/measure-test-coverage`；之後 `test/desktop-convert-flow`、`test/compact-and-options`、`test/history-settings-shell`、`test/core-coverage-gaps`、`chore/coverage-gate`。
- 提交類型 `test(core)`（scope 清單沒有 desktop，新介面沿用 `shell`：`test(shell)`）。
- 這些 PR 不改 `src/`、`packaging/`，不升版、不觸發發行。
- 每批回報：前後覆蓋率（兩個專案＋該批涉及的每個檔案）、新增幾個測試、發現的產品 bug、列入「待接縫」的清單。
