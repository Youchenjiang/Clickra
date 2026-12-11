# macOS 與 Linux：PDF 轉圖、分割縮圖、列印

> 狀態：計畫中（2026-12-12 使用者同意方向）。
> 里程碑：[F1-17] v4.0.0 Unified Cross-Platform Modern GUI（新增階段，不另立編號）
> 上層計畫：[unix_feature_parity_plan.md](unix_feature_parity_plan.md) 第 7 節「4.2 之前仍須完成」的項目。
> 寫本計畫前已對照 `AGENTS.md`、`.agent/guidelines.md`、`release_guideline.md`、`ROADMAP.md` 開頭。
> 使用者要求：4.2 之前必須把跨平台的問題都解決。本計畫完成後，macOS／Linux 只剩 HEIC、GIF 輸出與簽章等項目。

## 1. 現況（4.1.3.0）

macOS／Linux 上仍停用或缺功能的三項，原因相同：沒有把 PDF 頁面畫成圖的引擎。

| 功能 | 現況 | 卡在哪 |
| :--- | :--- | :--- |
| `pdf2img` | 停用 | `PdfToImageProcessor.RenderPageToBitmap` 用 `Windows.Data.Pdf`；輸出與拼接用 `System.Drawing`、`Imazen.WebP` |
| `split-pdf` 的縮圖與放大預覽 | 可分割但沒有縮圖 | `PdfPageThumbnailRenderer.RenderPageFromFile` 用 `Windows.Data.Pdf`，回傳 `System.Drawing.Bitmap` |
| `print-pdf` | 停用 | `PdfPrintProcessor` 用 `System.Drawing.Printing.PrintDocument`；印表機探索用 `PrinterSettings`；預覽共用上面的縮圖繪製 |

## 2. 已定方向（2026-12-12）

- **macOS／Linux 的 PDF 繪圖用 PDFium**，直接以 P/Invoke 呼叫原生函式庫。不使用 PDFtoImage：它 5.3 以上要求 SkiaSharp 4，與 Avalonia 12.1 的 3.119 衝突，且會帶入額外的 Skia 相依。
- **Windows 維持 `Windows.Data.Pdf`**，本計畫不更換。是否三個平台統一為 PDFium，等量出實際體積後另行決定。
- **列印走系統的列印服務**（macOS 與 Linux 都是 CUPS）。
- 做法參考開源工具 Filee（MIT），只取思路，不搬程式碼。Filee 沒有列印功能，列印部分為自行設計。

已知限制（來自 Filee 的經驗，須納入設計）：
- PDFium 不是執行緒安全的：所有呼叫經由單一鎖，同時只處理一份文件。
- PDFium 只輸出 RGB；CMYK 印刷檔的色彩不在本計畫處理。
- Linux 上「不含 fontconfig」的 Skia（目前 CLI 採用的 `NoDependencies` 變體）無法依字元找字型。本計畫只用 Skia 編碼與縮放影像，不用它畫文字，不受影響；PDF 內的文字由 PDFium 自己處理字型，須在第 0 步實測中日韓文字與未內嵌字型的文件。

## 3. 先量測與探測（第 0 步，回報後才動手）

1. **取得方式與授權**：預編譯 PDFium 的來源（候選：`bblanchon.PDFium.Linux`／`bblanchon.PDFium.macOS`）、版本、授權原文（PDFium 及其內含的第三方元件）、是否需要附上授權聲明檔。本專案目前有沒有第三方授權清單，沒有的話提出格式。
2. **體積**：`linux-x64` 與 `osx-arm64` 的函式庫大小；加入後桌面版壓縮檔、CLI 壓縮檔、.NET Global Tool 套件各增加多少。只帶入正式發佈的平台。
3. **NativeAOT 可行性**：在 CI 的 Linux 與 macOS 以 NativeAOT 發佈的最小程式呼叫 PDFium，畫出一頁並存檔；macOS 的 ad-hoc 簽章下能否載入。
4. **畫面品質**：同一組 PDF（沿用壓縮量測的樣本，加上含中日韓文字、未內嵌字型、表單與註解、有密碼的文件）在 PDFium 與 `Windows.Data.Pdf` 各畫一次，輸出並排對照與差異指標。
5. **效能與記憶體**：畫 50 頁 300 DPI 的耗時與峰值。
6. **CUPS 探測**：在 CI 的 Linux 與 macOS 安裝或設定虛擬印表機（例如輸出到檔案的 PDF 印表機），確認可由指令列出印表機、查詢紙張與雙面能力、送出 PDF 並取得工作狀態。

## 4. 設計

**A. 頁面繪製介面**
- 在 Core 定義 PDF 頁面繪製介面（開啟文件含密碼、頁數與頁面尺寸、以指定 DPI 或寬度畫成 `IBitmapImage`）。先盤點現有呼叫端實際用到的操作，不預先設計用不到的方法。
- Windows 實作包住現有的 `Windows.Data.Pdf` 與 PdfPig 退回路徑；PDFium 實作用於 macOS／Linux。
- 現有回傳 `System.Drawing.Bitmap` 的呼叫端（`pdf2img`、縮圖、列印預覽）改依賴介面。**Windows 的輸出不得改變**（同一組 fixture 前後比對）。

**B. `pdf2img`**
- macOS／Linux 支援逐頁輸出與長圖拼接；格式為 PNG、JPG、WebP（沿用 `IBitmapService`）。Windows 才有的輸出格式照能力表個別停用並說明。
- `PdfContrastEnhancer` 等以 `System.Drawing` 操作像素的部分改為共用的像素運算。

**C. 分割的縮圖與放大預覽**
- macOS／Linux 顯示頁面縮圖與放大預覽；採「要哪一頁才畫哪一頁」，不一次畫完整份文件。

**D. 列印**
- 印表機探索與能力（紙張、雙面、預設印表機）：由 CUPS 查詢，實作現有的 `IPrinterDiscoveryService`（介面中的 `System.Drawing.Printing` 型別改為平台無關的資料型別）。
- 版面：沿用 `PrintLayoutPlanner` 的結果。macOS／Linux 先依版面產生一份排好的 PDF（以向量方式置入頁面，不轉成點陣圖），再交給 CUPS；份數、雙面、紙張以列印選項傳遞。
- 預覽：共用 A 的頁面繪製。
- 錯誤要說得清楚：沒有印表機、印表機離線、工作被拒絕。文字照 `ui_writing_guide.md`，五個語言檔。
- Windows 的列印路徑除介面型別調整外不改行為。

**E. 能力表與介面**
- `pdf2img`、`print-pdf` 在 macOS／Linux 依實測結果開放；PDFium 載入失敗時顯示明確原因，不可當掉。
- README 功能表、首頁與設定頁相關文字同步。

**F. 打包**
- PDFium 函式庫納入兩個平台的桌面版與 CLI 壓縮檔、.NET Global Tool 套件；打包腳本檢查函式庫存在。
- 附上第三方授權聲明。

## 5. 不在本計畫內

- Windows 改用 PDFium（待體積數據後另行決定）。
- CMYK 文件的色彩正確性、以 Ghostscript 繪製。
- macOS／Linux 的 HEIC、GIF 輸出；macOS 簽章與公證；Intel Mac、ARM64 Linux。
- `[F2-10]` 階段二的新功能（長圖拼接以外的新模式）。

## 6. 驗證

「沒當掉、有輸出檔」不算通過。

- `pdf2img`：輸出可重新解碼，尺寸符合 DPI 與頁面大小，頁數正確；與 `Windows.Data.Pdf` 的結果相比，差異指標在第 0 步訂定的門檻內。
- 文字：含中日韓文字與未內嵌字型的頁面不得出現缺字方塊（以畫面比對或 OCR 以外的確定性方式驗證，方法於第 0 步提出）。
- 縮圖：CI 截圖顯示分割畫面有縮圖；放大預覽一張。
- 列印：CI 上以虛擬印表機端到端驗證（探索、送出、工作完成、輸出檔頁數與版面正確），涵蓋單面／雙面、多頁合一、頁碼範圍、份數。
- **不得對實體印表機列印**。Windows 列印路徑的回歸以既有測試與不出紙的方式驗證；需要實際出紙時先取得使用者同意。
- 三個平台 CI 並列結果；Windows 套件大小不得增加；既有七個動作的跨平台實測與壓縮量測仍須通過。
- **只能實機驗**的項目（真實印表機、各家驅動、選單外觀）記入 [testing_status.md](../development/testing_status.md)，README 標示為預覽。

## 7. 提交與停點

分支：`feat/unix-pdf-render`（3 個單詞、15 個字元），從最新 `main` 開。同一分支順帶處理：

- 把 PR #279 留下、尚未記錄的 SonarQube 項目補進 ROADMAP 技術債清單。
- 在 testing_status 記下「Linux 採用不含 fontconfig 的 Skia，不得用於繪製文字」這項限制。

提交順序：

1. `docs(docs)`：本計畫、specs README 索引、ROADMAP（階段與技術債補錄）。
2. `chore(ci)`：第 0 步的探測（PDFium 最小程式、CUPS 虛擬印表機）。**停點 1：回報第 3 節六項結果，並確認相依套件與授權。**
3. `refactor(core)`：頁面繪製介面與 Windows 實作，呼叫端改依賴介面。**停點 2：回報 Windows 輸出不變的證據。**
4. `feat(core)`：PDFium 實作；契約測試。
5. `feat(core)`／`feat(shell)`：`pdf2img`、分割縮圖與預覽。**停點 3：三平台結果與截圖。**
6. `refactor(core)`／`feat(core)`／`feat(shell)`：列印（探索、版面 PDF、送出、預覽、錯誤訊息）。**停點 4：虛擬印表機的端到端結果。**
7. `feat(core)`：能力表；`chore(ci)`：打包與授權聲明。
8. `docs(docs)`：README、testing_status、ROADMAP 階段狀態。
9. 版本號與 CHANGELOG／StoreListing（分開提交）。

版本號：依 release_guideline 第 2 節於 PR 時決定，須經使用者同意。
