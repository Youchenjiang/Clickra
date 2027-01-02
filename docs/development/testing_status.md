# 測試現況與缺口

> 這是一份**持續更新**的文件：記錄目前測試蓋到哪裡、還缺什麼、為什麼缺。
> 建立：2026-12-06（[test_coverage_plan.md](../specs/test_coverage_plan.md) 六批做完後的盤點；使用者決定測試先到這裡，以現況為基準，之後只能往上）。
> 補測的過程與每批數字見該計畫書；本文件只記「現在」與「還缺」。

## 何時要更新這份文件

1. **新功能或新畫面**：規格的「測試」一節寫明要測什麼；合併時把「還沒測到的部分」加進第 3 節。不可以只寫「已實機驗收」。
2. **發現產品 bug**：修正時補一個會重現它的測試；補不了的，在第 3 節記下原因。
3. **覆蓋率門檻調整**：CI 門檻每次提高，同步更新第 1 節的數字與日期。
4. **缺口補上了**：從第 3 節移除該項，不留「已完成」的紀錄（紀錄看 git）。

重跑數字：`scripts/measure_coverage.ps1`（本機含 HTML 報告，放 `tmp\coverage\`）。

## 1. 現在的數字（2026-12-30，PR #286 的 CI，4.2.5.0）

| 範圍 | 行 | 分支 | 當初目標（行／分支） |
| :--- | ---: | ---: | ---: |
| `Clickra.Core` | 83.6% | 64.7% | 82%／65%（行已達，分支差 0.3%） |
| `Clickra.Desktop` 邏輯層（`ViewModels/`） | 78.7% | 56.5% | 70%／50%（已達） |
| `Clickra.Desktop` 畫面（`Views/`、`Controls/`、AXAML） | 57.2% | 24.4% | 不設目標 |
| `Clickra.Desktop` 整體 | 67.6% | 48.0% | — |

CI 門檻（低於就擋）：Core 76.72%／56.44%，Desktop 30.93%／32.15%。CI 不帶大型範例檔，所以數字比本機略低。

沒有量測的專案：`Clickra.CLI`（命令列進入點）、`ClickraLauncher`、`ClickraShell`。見第 3.5 節。

測試在哪裡：
- `tests/Clickra.Core.Tests`：Core 的功能測試與掃原始碼的守衛。
- `tests/Clickra.Desktop.Tests`：新介面邏輯層，直接引用 `Clickra.Desktop`（Windows 目標，與上架版同一種編法），用 Avalonia headless。
- `scripts/ui_smoke.ps1`：深色、淺色各 32 張畫面檢查，**只在本機跑**。
- `scripts/store_shots.ps1`：畫出五種語言的商店截圖，CI 也會跑並保留圖片；只確認畫得出來，內容要靠人看。
- `tests/PdfRegression`：PDF 翻譯的回歸比對。

## 2. 蓋得夠的部分

- 排隊的排程（`ConversionJobQueue` 88%／80%）：名額、排隊、先做這個、讓出與接回、移除。
- 每件工作的執行（`ConversionExecutionSession` 81%／66%）：開始、停止、暫停讓出、接回。
- 畫面上按「先做這個」的讓出與接回、完成列 10 秒自動收起（用可注入的執行後端與計時）。
- 選項對應到執行參數：壓縮、圖片壓縮、PDF 轉圖片、翻譯、解密、圖片轉格式、Markdown、分割、批次改名。
- 分割、批次改名、合併排序、列印預覽的工作區（74%～89%）。
- 跨平台動作能力表（`PlatformCapabilityCatalog`）：19 個動作在 Windows／macOS／Linux 的可用性與停用原因鍵（以參數注入平台測試，不依賴執行環境）。
- PR #281 審查修復：新增 macOS HEIC／HEIF／TIFF 與 Linux 拒絕路徑的能力表回歸斷言（Windows 本機通過）；ImageIO 解碼緩衝區使用固定的 GCHandle 直到 CGContext 釋放，並加入 macOS CLI HEIC 讀寫、TIFF 讀取及 `MacImageIoProbe` 並行壓縮 GC 下的像素一致性測試。Linux ARM64 封裝桌面啟動與截圖步驟改由 RID 選取。macOS 原生測試與 Linux ARM64 實際執行結果仍須由相應平台 CI 驗證。
- Core 測試隔離修正：測試資料根目錄改採系統暫存目錄 `Path.GetTempPath()/Clickra/TestRuns`，避免封裝執行環境將 `LocalApplicationData` 重定向後拒絕 `File.Move`。PdfPig inline Encrypt 測試樣本先初始化字型解析器，避免依賴其他測試的執行順序。PDF 壓縮 A/B/I 品質回歸及有／無書籤的 PdfPig fallback 測試均已分別通過；完整 Core 測試 598 通過（104 guards、494 functional），0 失敗、0 跳過。正式版資料路徑及 PDF 輸出驗證不變。
- PDF 轉圖片（`pdf2img`）跨平台像素尺寸與 DPI 詮釋資料一致性（2026-12-12 PR #280）：已全面修正 Windows 路徑之 1/96 英吋與螢幕縮放倍率偏差，達成跨平台統一公式 `round(pt * dpi / 72)`。於 Windows 實機（螢幕縮放 150%、144 DPI 環境）實測 27 種組合（A4／Letter／100×100 pt 於 72／150／300 DPI 下輸出 PNG、JPEG、WebP）與 150 DPI 雙頁長圖拼接（208×416），NativeAOT CLI 與 Desktop 主介面／安靜模式輸出共 37/37 項 100% 符合理論尺寸與內嵌解析度（PNG `pHYs`、JPEG `JFIF`、WebP `EXIF`）。
- PDF 壓縮品質與回歸（`TestSuite.PdfCompression`、`PdfCompressionBenchmark`）：涵蓋 7 份合成樣本＋6 份公開真實樣本，驗證輸出不膨脹、PdfPig 逐頁解析、`ZLibStream` 全串流完整解碼（含 `/SMask`、內容串流、字型串流與 `/DecodeParms` `/Predictor` 原樣保留；已全面移除 PDFsharp `FlateDecode.Encode` `BestCompression`——該編碼自 `v3.6.0.0` 起於內容串流產生缺少結尾檢查碼的不完整 zlib，雖多數閱讀器仍能容錯顯示但嚴格 `zlib` 解壓會失敗，自 `v3.10.0.0` 起於 `/SMask` 則會導致 `Windows.Data.Pdf` 與 `PyMuPDF` 均繪出黑塊與雜訊）、CTM 繪製 DPI 計算與 `4×`/`128 px` 保護、反鋸齒截圖 top-16 `>= 70%` 無損分流、1 通道灰階 JPEG（含 `WicGrayscaleJpegEncoder` `1×1`/奇數寬/大圖與 NativeAOT CLI 實測）、`high` 相對 `save_only` 零像素差異、未加密/加密輸出解鎖與壓不動原因五語訊息。針對 4.1.3.0 既有之無損串流進度回呼並行競爭（`ReportLosslessProgress` 在多串流並行處理時缺少鎖保護，導致回報進度倒退或並行呼叫監聽器），已在 `NativePdfCompressionEngine` 加入 `progressLock` 序列化並強制單調遞增（commit `8f05b4fe`）。
- 右鍵精簡視窗的主要狀態切換與五種選項畫面（分割、列印、批次重新命名、Markdown、PDF 轉圖片 620×420）的「取消＝不執行、不寫歷史」；補齊右鍵 pdf2img 選項展開、五語系圖片清晰度選項與 DPI 數值對應、記憶預設值存回、JPG 與 WebP 輸出檔案格式與 magic bytes 內容驗證測試；列印選項 `NumericUpDown` 與 `ComboBox` 高度及垂直置中一致驗證；三入口（右鍵、主視窗、CLI）空路徑防護、五語系歷史頁缺少檔名替代顯示與停用按鈕驗證、真實資料目錄隔離防護；以及五語系（`zh-TW`、`zh-CN`、`en`、`ja`、`ko`）下主視窗與精簡視窗之分割／列印雙擊放大預覽工具列邊界、視窗暫時放大（880×640）與關閉還原尺寸驗證。
- 輸出檔名相同時自動編號（2026-12-29，PR #281）：Office 轉 PDF 的規劃（三個動作、既有 `(2)` 時接續編號）、PDF 分割（每頁一份、多段、頁碼範圍相同的兩段），以及 PDF 轉圖片（逐頁、單頁、拼接）都檢查既有檔案內容沒有被改動。`TestSuite.OutputNaming` 另外涵蓋：一個工作在另一個工作寫檔前規劃並完成、檔名被其他程序鎖住、取消後釋放檔名、三種改名原因的說明與歷史紀錄、分割檔的實際檔名，以及暫停後繼續時的檔名與說明；`TestSuite.PdfUnlockStep` 涵蓋有密碼的 PDF 分割與轉圖片的檔名；桌面測試涵蓋結果清單、歷史紀錄與安靜模式通知的內容。還沒測：真正的 Microsoft Office、網路磁碟機上由兩台電腦同時處理同一個資料夾、改名後超過路徑長度上限。
- 技術債清理（2026-12-29，`refactor/tech-debt`）：PDF 壓縮的長測試拆成六個獨立測試（樣本、壓縮幅度、解除擁有者限制、保留列濾波、極高解析度、螢幕截圖），斷言與門檻不變。`TestSuite.UseCaseSettingsInjection` 用只存在記憶體裡的設定檢查九個用例，並防止用例再直接讀全域設定。`TestSuite.Translation` 完整翻譯一份 PDF，確認使用的是當次選的服務而不是儲存的服務；`TestSuite.ClickraLog` 確認只給這一次用的金鑰不會寫進日誌。發布流程另有守衛：附件檢查讀取的資料夾必須是下載附件的資料夾，單獨補發 .NET 工具的流程不能更動 Release 或 Store。
- Office 改走 COM（2026-12-29，`refactor/office-com-direct`）：`TestSuite.AutomationObject` 以 C# 寫的假自動化物件，經由真正的 COM 指標檢查參數、參考計數、錯誤與忙碌重試，在 Windows 上另外控制系統內建的物件；`TestSuite.OfficeExport` 用假的 Office 檢查三個程式的呼叫順序、使用者開著的 PowerPoint、進度、失敗、取消、逾時、哪一個行程可以結束，以及引擎選擇與 LibreOffice 備援。另有守衛：`src/` 不得出現 PowerShell。桌面測試檢查通知的文字與啟動參數；真的送出通知與點選只能實機驗。
- 依電腦狀態而定的行為（2026-12-29，`refactor/test-seams`）：`DesktopServices` 把印表機、Office 引擎與外部開啟交給畫面邏輯，測試改給假的；`IOfficeEngineSource` 讓 Core 的用例也能換。
  - `TestSuite.OfficeEngineState`（Core）：沒有任何引擎、選了沒裝的引擎、設定頁的摘要、引擎忙碌時的等待與取消。
  - `TestSuite.OfficeWaiting`：精簡視窗沒有 Office 工具時不開始轉檔，只裝需要的那一個程式就能轉；PowerPoint 忙碌時的文字、輪到後繼續並自動關閉；等待中與檢查中按停止。
  - `TestSuite.PrinterStates`：沒有印表機、列印服務出錯、還在找印表機、儲存的印表機已移除、只能單面列印，以及設定頁的清單。
  - `TestSuite.OpeningOutside`：三個平台各自啟動的程式與失敗時的退路、記錄檔與問題回報；歷史列的開啟資料夾、再轉一次、繼續，在檔案、資料夾或磁碟機不見時的說明與按鈕（磁碟機只在 Windows 測）。
  - `TestSuite.ClosingWhileWorking`：關閉時的詢問、停止、在背景繼續、記住選擇、詢問時剛好做完、從系統匣叫回視窗。
- 學術範本的 IEEE 雙欄（2026-12-30，`feat/academic-columns`）：`TestSuite.MarkdownPaper` 檢查哪些內容跨欄、圖表說明的判斷、Word 的分節與三線表、PDF 的欄位置與兩欄等高，以及 JSON 範本的 `columns`；`TestSuite.MarkdownWordFormat` 用內建範本檢查 Word 圖片不被切掉、編號清單重新起算、字型名稱與屬性順序。真正的 Word 只能實機驗（第 3.4 節）。
- 密碼與金鑰欄位（2026-12-30，`fix/password-box`）：`TestSuite.SecretTextBox` 檢查輸入法只在游標停在欄位時關閉、眼睛用滑鼠與鍵盤都能切換、Enter 只送出一次，選字時的 Enter 不送出；`TestSuite.PasswordPrompts` 只用鍵盤，在精簡視窗、檔案列與「解密 PDF」卡片解開真的有密碼的 PDF。另有守衛：畫面上隱藏的欄位都要用 `SecretTextBox`。
- PDF → PPTX（2026-12-30，`feat/pdf-to-pptx`）：`TestSuite.PdfToPptx` 用程式寫出的 PDF 檢查文字、圖案、線條、圖片、裁切、旋轉頁、頁面範圍與檔案結構；`TestSuite.PdfToPptxScan` 用已知文字代替模型，檢查擦字、色塊、照片、看不見的文字與沒有辨識時的提醒，用極小的 ONNX 模型檢查辨識引擎真的能載入與執行，並檢查模型的下載與核對。
  - 沒有自動測試：真正的模型（太大，沒有放進版本庫）認字的正確率；2026-12-30 以自製樣本人工比對，包含歪斜、雜訊、傳真與照片背景。
  - 還沒有人試過：用真正的 PowerPoint 開啟結果，以及在 Windows 與 Mac 實機執行。
- 簡繁轉換（2026-12-30，`feat/chinese-conversion`）：`TestSuite.ChineseText` 以句子檢查兩個方向的用字與用詞、日文維持原樣、被切成幾段的詞，以及 PDF 翻譯的輸出；`TestSuite.ChineseDocuments` 檢查各種編碼、Markdown 與字幕不該動的部分、Word 檔的每個地方與格式、有密碼或壞掉的檔案，並用假的 Word 檢查呼叫的步驟、Word 沒轉到的地方與失敗後的備援。`verify_cli_parity.py` 在三個系統用打包好的命令列實際轉換 GBK、Big5 與 Word 檔。
  - 沒有自動測試：真正的 Word，以及用 LibreOffice 開啟舊的 `.doc`（開發時在 Linux 手動試過）。
- Word 轉 Markdown（2026-12-30，`feat/word-to-markdown`）：`TestSuite.WordToMarkdown` 把包含 Markdown 每一種內容的檔案以四種範本轉成 Word 再轉回來，逐行比對；另外檢查清單、編號、標題、表格、公式、程式碼、欄位、註腳、圖片與看起來像 Markdown 的文字，以及 `.doc`、有密碼與壞掉的檔案。`TestSuite.MarkdownInlineText` 檢查轉 PDF 與 Word 時不會少字。`verify_cli_parity.py` 在三個系統用打包好的命令列轉過去再轉回來。
  - 沒有自動測試：真正的 Word 存出的檔案，以及用 LibreOffice 開啟舊的 `.doc`（開發時在 Linux 手動試過）。
- 旋轉、翻轉與裁切（2027-01-01，`feat/rotate-flip-crop`）：`TestSuite.ImageEdits` 逐點比對轉過與裁過的圖片、手機直拍照片的方向、留下與拿掉的照片資料、各種格式與動畫，以及框的計算；`TestSuite.Rotate` 檢查 PDF 每一頁的方向、文字與書籤、有密碼的檔案，以及和圖片一起選；`TestSuite.RotateAndCrop`（桌面）用滑鼠與鍵盤拖曳框、一次多張、主視窗與精簡視窗都真的裁出檔案。`verify_cli_parity.py` 在三個系統用打包好的命令列實際轉換。
  - 沒有自動測試：真的相機與手機照片、HEIC 照片，以及在檔案總管按右鍵。
- 新功能標記與新版提示（2027-01-01，`feat/whats-new-hints`）：`TestSuite.Updates` 檢查全新安裝、跳過幾版、從舊版更新、兩週、錯誤的時鐘、在右鍵選單用過，以及 GitHub 的各種回覆與沒有網路；另有守衛：每張卡片都要列在 `NewFeatureCatalog`，或是標記出現前就有的。`TestSuite.NewFeaturesAndUpdates`（桌面）檢查標記在卡片右上角、開始處理後消失，以及四種平台的提示與設定開關。
  - 沒有自動測試：真的從商店更新後出現標記，以及 Mac 上點提示開啟瀏覽器。
- PDF 轉 Markdown（2027-01-02，`feat/pdf-to-markdown`）：`TestSuite.PdfToMarkdown` 用程式寫出的論文頁面檢查兩欄的順序、頁首與頁碼、內文旁的側欄、緊鄰長行的標題、被圖與頁首打斷的句子、圍著圖的文字、目錄、標題、清單、參考文獻、圖、表格、演算法、公式、看起來像 Markdown 的符號、掃描頁的提醒，以及失敗時不留檔案。`verify_cli_parity.py` 在三個系統用打包好的命令列轉一頁有圖的 PDF。
  - 沒有自動測試：真正的論文；開發時以 79 份 PDF 在 Linux 用程式比對每一句，另外人工看過其中幾篇，結果見 [pdf_to_markdown_plan.md](../specs/pdf_to_markdown_plan.md) 第 3 節。
- 縮小安裝檔（2027-01-02，`perf/smaller-package`）：`TestSuite.Projection` 拿自己的 `Select` 與 `Where` 和 LINQ 比對，並檢查每個專案都有用到；`TestSuite.UiResourceCoverage` 比對五種語言的選單文字。轉檔結果另外用改動前後的命令列版比對，見 [package_size_plan.md](../specs/package_size_plan.md) 第 3 節。
  - 沒有自動測試：真的檔案總管裡的選單文字，以及主視窗與右鍵小視窗在 Windows 的樣子。
- 命令列的錯誤回報（2027-01-02，`fix/cli-error-reporting`）：`verify_cli_parity.py` 在三個系統用打包好的命令列檢查打錯的指令、少了檔案或指令，以及不存在的檔案，結束碼都是 1；檔案不存在時只顯示一行說明，堆疊只寫進記錄檔。`TestSuite.PdfUnlockStep` 檢查移除密碼時會說檔案不存在。
- 資料夾（2026-12-30，`feat/folder-right-click`）：`TestSuite.FolderMenu` 檢查選單列出哪些動作、慢的與讀不到的資料夾，以及取用哪些檔案與順序；`TestSuite.BatchRename` 新增資料夾改名、只改大小寫、互換名稱中途失敗與取消後的還原；`TestSuite.FolderSelection` 在精簡視窗與主視窗轉換資料夾裡的檔案、說明沒有適合的檔案，並改資料夾的名稱。
- Windows 下載檔需要的執行檔：`scripts/check_windows_imports.py` 檢查每個執行檔需要的 DLL 都在資料夾裡或屬於 Windows，`scripts/add_vc_runtime.ps1` 實際載入 `libwebp.dll` 與 `onnxruntime.dll`；PR 檢查桌面版與命令列版，發布時檢查 Store 套件的內容。

## 3. 還缺的（依風險排序）

### 3.1 新介面邏輯層

| 檔案 | 行／分支 | 缺什麼 | 為什麼還沒做 |
| :--- | ---: | :--- | :--- |
| `ConvertViewModel.cs` | 64.1%／38.6% | 例外分支：檔案中途不見、輸出資料夾不能寫、動作清單在處理中更新、重跑與接回的邊界、拖放進行中的各種組合 | 一般流程已測；例外情境要逐一造，數量多 |
| `SettingsViewModel.cs` | 73.4%／49.3% | LibreOffice 下載與移除、翻譯金鑰驗證、各設定的錯誤回饋 | 牽涉網路與外部程式 |
| `HistoryViewModel.cs`、`HistoryRowViewModel.cs` | 75.7%／58.0%、86.3%／64.5% | 暫停工作的各種原因文字、失敗原因分類的顯示 | 尚未排 |
| `ConversionJobItemViewModel.cs` | 73.0%／37.8% | 每種狀態下文字與按鈕的全部組合 | 尚未排 |

### 3.2 待接縫（要改 `src/` 才測得到）

目前沒有。改 `src/` 的 PR 必須升版並上架，之後發現的先記在這裡，累積成一批再做。

已經做掉的接縫：

- 4.0.2.0：完成列的計時、執行後端。
- 2026-12-29（`refactor/test-seams`）：引擎狀態（`IOfficeEngineSource`）、印表機來源（`IPrinterDiscoveryService`）、外部開啟（`IExternalOpener`）、關閉視窗時的詢問（`RunningCloseFlow`，視窗只負責顯示對話框與系統匣）。

不做成接縫：選檔案與選資料夾的視窗只在畫面的程式碼裡（`ConvertPage`、`SettingsPage`、`MarkdownOptionsView`），選完後的處理已在邏輯層測試。歷史列不再提供「重新指定檔案」，只會說明缺了什麼並提供處理其他檔案。

### 3.3 Core

| 項目 | 行覆蓋 | 說明 |
| :--- | ---: | :--- |
| `PdfTranslatedPdfRebuilder`、`PdfTranslatedParagraphRenderer`、`PdfFontStripper`、`PdfVectorMarkerRenderer` | 0%～34% | 翻譯後重建 PDF。只有帶大型學術 PDF 範例時才會跑到，CI 不帶範例；本機用 `tests/PdfRegression` 驗 |
| `PdfPrintProcessor` | 6% | 真的送印的部分。只測了頁面尺寸與方向的讀取 |
| `LibreOfficeHelper`、`LibreOfficeEngineInstaller` | 30%～36% | 只測了組指令、解析輸出、錯誤分類、雜湊驗證；真的啟動 LibreOffice 的部分沒有 |
| `BatchRenameUseCase` | 40% | 規則組合還有缺 |
| `PdfPageThumbnailRenderer` | 24% | Windows 內建 PDF 引擎的各種失敗路徑 |
| `LegacyActiveRecordStore` | — | 2026-12-29 已移除（`refactor/tech-debt`）：沒有任何地方再讀寫 `active.tmp`；仍測試舊檔案不讀也不刪 |
| `compress-pdf`（非 Windows） | — | 已改由 `IBitmapService`（SkiaSharp）執行。同一份 2000×2000 擬真照片 PDF（10.79 MB）於 Windows（`11,316,414 → 198,225 bytes`，`98.25%`）、Ubuntu（`11,309,334 → 265,994 bytes`，`97.65%`）與 macOS（`11,314,934 → 271,564 bytes`，`97.60%`）皆通過 CI 實測，能力表開放為 `Available` |
| `md2word`（非 Windows） | — | 已改由 `IBitmapService`（SkiaSharp）量測圖片尺寸。含圖片 `.md` 於 Windows、Ubuntu、macOS CI 皆產出 `cx=1905000, cy=1143000, ratio=1.667` 之 `.docx`，能力表開放為 `Available` |
| 影像動作與格式（非 Windows） | — | `img2pdf`、`img-merge`、`img-stitch`、`img-compress` 與 `img-to-png`/`jpg`/`webp` 已由 SkiaSharp 實作並通過雙平台 CI 實測；輸入支援 JPEG/PNG/WebP/GIF/BMP，TIFF 與 HEIC/HEIF 解碼不支援（選檔階段攔截），輸出 `img-to-gif` 與 `img-to-heic` 維持停用（僅支援 Windows）。**Linux 限制**：目前 CLI 與 Desktop 採用不含 fontconfig 的 `SkiaSharp.NativeAssets.Linux.NoDependencies`，無法依字元查找系統字型，**不得用於繪製文字**（僅限影像解碼／縮放／編碼）。 |
| 分支覆蓋整體 64.7% | | 多數是錯誤處理分支 |

### 3.4 只能實機驗的（不打算自動化）

每次發行前照「4.0 驗收」表做，不計入覆蓋率：

- 真的用 Word、Excel、PowerPoint、LibreOffice 轉檔；使用者開著 PowerPoint 時轉檔（清單見 [office_com_direct_plan.md](../specs/office_com_direct_plan.md) 第 5 節）。
- 用真正的 Word 打開學術範本的輸出：分欄、分頁、圖說跟著圖，以及標楷體。開發時只用 LibreOffice 看過。
- **用真正的 Word 轉換簡繁**（[chinese_conversion_plan.md](../specs/chinese_conversion_plan.md) 第 3 節）：開發時只用假的 Word 檢查步驟。要在裝有 Word 的 Windows 試：
  - 一份有頁首、頁尾、文字方塊、註腳與表格的 `.docx`，兩個方向各轉一次，每個地方都轉到，版面不變。
  - 一份舊的 `.doc`，存成 `.docx` 後能正常開啟。
  - 開著修訂記錄的文件，轉換後沒有多出一堆修訂。
- **Word 與 Markdown 來回轉換**（[word_to_markdown_plan.md](../specs/word_to_markdown_plan.md)）：開發時只用 LibreOffice、pandoc 與 python-docx 做的檔案。要在裝有 Word 的 Windows 試：
  - Markdown 轉成的 Word 檔（含註腳、連結與核取方塊）用 Word 開啟時沒有要求修復。
  - 用 Word 改幾個字存檔，再轉回 Markdown，程式碼語言、圖片與分隔線還在。
  - 幾份自己平常寫的 `.docx` 與一份 `.doc`，轉出的標題、清單與表格合理。
- **旋轉與裁切**（[rotate_and_crop_plan.md](../specs/rotate_and_crop_plan.md)）：在 Windows 試：
  - 對一張手機直拍的照片與一份 PDF 一起按右鍵，只出現三項旋轉；只選照片時六項都在。
  - 轉過的照片在「相片」裡方向正確，內容裡的拍攝日期還在。
  - 在框選畫面用滑鼠拖曳四邊、四角與框內，裁出來的範圍和畫面一樣。
- **新功能標記與新版提示**（[whats_new_hints_plan.md](../specs/whats_new_hints_plan.md)）：
  - Windows：從商店更新後第一次打開主視窗，放入圖片，沒用過的新動作有「新」；用過以後消失。
  - Mac 或 Linux：裝舊一版，打開後右上角出現提示，點了開啟下載頁；在設定關掉後不再出現。
- **PDF 轉 Markdown**（[pdf_to_markdown_plan.md](../specs/pdf_to_markdown_plan.md)）：在 Windows 試：
  - 對幾份自己的論文按右鍵轉成 Markdown，用平常的編輯器打開，圖、表格與公式都顯示得出來。
  - 一份有密碼的 PDF，輸入密碼後能轉。
- 真的送印。
- 檔案總管右鍵選單出現與執行；安靜模式的通知。
- 從 Store 更新後第一次按右鍵（「存取被拒」的問題原因未明，見 [troubleshooting_guide.md §3](troubleshooting_guide.md#3-從-microsoft-store-更新後第一次按右鍵出現存取被拒原因未明)）。
- 畫面外觀、五種語言是否被截斷、深色與淺色、125% 與 150% 縮放。**多螢幕混合縮放情境**：本機若僅有單一主要顯示器或無法動態切換多螢幕 Per-Monitor DPI，跨螢幕拖曳視窗時的 Avalonia RenderScaling 動態重繪、以及實體雙螢幕右鍵首次出現是否閃爍屬於無法在 Headless 環境完整自動覆蓋的限制，需仰賴實機多螢幕驗證（定位純函式已於 `Clickra.Desktop.Tests` 驗證）。
- macOS／Linux 桌面端：目前透過 CI（`unix-desktop-probe`）驗證打包成品（從 dmg 取出的 `Clickra.app`、直接執行的 AppImage）的啟動與視窗截圖（`zh-TW`、`en`、PDF／圖片動作清單、`.tiff` 提示、分割縮圖與放大預覽、列印預覽／雙面選項／放大預覽、缺字警告列、macOS／Linux 設定頁與已開啟狀態），以及 macOS `pbs -dump_cache`＋`NSPerformService` 冷／熱啟動與 Linux 四種檔案管理員設定檔模擬呼叫，並確認啟動後右鍵設定檔指向 AppImage 檔案而不是暫存的掛載資料夾；**從瀏覽器下載後第一次開啟 dmg 與 App 的提示、各 Linux 桌面環境按兩下 AppImage 的反應**只能實機驗；**`ManagedGifEncoder`（macOS／Linux 共用 GIF 輸出）**：本機已通過 SkiaSharp GIF 解碼、少色無損（含透明與 ±1 相近色）、255/256/257 顏色邊界、LZW 邊界、漸層 PSNR 與 4000×3000 基準測試；**macOS `ImageIO`（HEIC 輸入輸出／TIFF 輸入）**：P/Invoke 封裝已建立，實機解編碼驗證標為「**待 CI 驗證**」；**Linux TIFF 輸入**：`BitMiracle.LibTiff.NET` 探測待 CI 驗證；**Intel Mac（`osx-x64`）CI runner `macos-15-intel` 預計於 2027-08-02 開始退場、2027-11-29 完全退役**（屆時須改由 Apple Silicon Rosetta 或實機驗證）；**實體印表機與各廠牌驅動／PPD 行為**（CI 僅以 CUPS 虛擬印表機 `cups-pdf`／`ClickraVirtualPDF` 驗證）、**Linux 各種系統字型環境**（如未安裝或僅安裝部分 `fonts-noto-cjk` 套件，或含韓文／簡體專用字之非內嵌字型文件）、**Finder 與各 Linux 檔案管理員實機右鍵選單的外觀與互動**，以及 **macOS 非英文系統下 `ServicesMenu.strings`（`zh_TW`/`zh_CN`/`ja`/`ko`）於 Finder 服務選單的實際顯示**（CI 英文環境變更 `AppleLanguages` 後 `pbs -dump_cache` 仍只列 `en`），皆屬只能實機驗的項目。macOS 檢查失敗時，CI 紀錄會顯示程式最後的訊息，並保留系統的當機報告；每次只打開十多次，偶爾才發生的當機不一定看得到（2027-01-02，`fix/macos-startup-crash`）。
- **密碼欄的輸入法**：測試環境沒有輸入法，只能檢查 Clickra 有要求關閉。要在 Windows 用中文輸入法試：右鍵精簡視窗與主視窗的密碼欄直接打出英文；離開欄位、換到別的程式再回來，輸入法和原來一樣。
- **在資料夾按右鍵**：測試涵蓋規則、數檔案的時限與兩種視窗，但沒有真的檔案總管。要在 Windows 試：
  - 一個與多個資料夾、檔案和資料夾一起選，選單列出的動作正確；新式與傳統選單都看。
  - 檔案很多的資料夾、網路資料夾與只在雲端的 OneDrive 資料夾，選單不會卡住。
  - 在資料夾空白處按右鍵（傳統選單）的內容正確。
  - 兩個以上資料夾批次重新命名；其中一個正被其他程式使用時，全部維持原名並說明原因。
- **關閉後清掉右鍵選單殘留程序**：守衛只檢查 `Program.cs` 有呼叫；要在 Windows 用右鍵選單開一次、關掉視窗後立刻從設定解除安裝，確認不會顯示仍在執行。

### 3.5 沒有量測，或數字不能代表的

- **畫面（AXAML 與其程式碼）**：有數字但不代表驗過；自動測試只把部分視窗開起來檢查位置與大小。`ui_smoke.ps1` 只確認 64 個畫面開得起來並截圖，不比對內容，也不在 CI 跑。按鈕接錯命令、綁定打錯字，目前要靠人看。
- **`Clickra.CLI`**：命令列進入點（參數解析、用法說明、結束碼）沒有量覆蓋率；`TestSuite.CliHeadless` 主要是檢查原始碼文字。
- **`ClickraLauncher`**：啟動新介面、更新後的重試、錯誤訊息，沒有自動測試。
- **`ClickraShell`**：右鍵選單擴充。哪些動作該出現的規則（`MenuSelection`）有測試；和檔案總管溝通的部分沒有。

### 3.6 該刪而不是該測的

- 目前沒有。原本列在這裡的 `TaskProgressController.cs` 與 `ConversionTaskProgressController.cs` 已於 2026-12-29 移除（`refactor/tech-debt`）。

## 4. 測試怎麼寫（沿用計畫書的規則）

- 測行為，不測實作；不為了數字寫沒有斷言的測試。
- 發現產品 bug 不順手修：先寫會失敗的測試、回報，另開 `fix/` 分支。
- 每個測試用自己的暫存 `CLICKRA_DATA_DIR`；不依賴執行順序、真實時間、這台機器的設定。
- 只加測試的 PR 不改 `src/`、不升版。
