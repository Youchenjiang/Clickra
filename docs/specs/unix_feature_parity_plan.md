# macOS 與 Linux：補齊停用的功能與右鍵整合

> 狀態：已實作（4.1.2.0，2026-12-10）；選單實際外觀待實機確認。2026-12-08 使用者決定兩項放在同一個 PR。
> 里程碑：[F1-17] v4.0.0 Unified Cross-Platform Modern GUI
> 上層計畫：[unix_desktop_plan.md](unix_desktop_plan.md) 第 5 步，以及該計畫第 6 節「不在這個 PR 內」的圖片部分。
> 寫本計畫前已對照 `AGENTS.md`、`.agent/guidelines.md`、`release_guideline.md`、`ROADMAP.md` 開頭。
> 使用者要求：4.2 之前必須把跨平台的問題都解決。本計畫處理其中兩項，剩餘項目見第 7 節。

## 1. 現況（4.1.1.0）

macOS／Linux 桌面版預覽可下載，18 個動作中 9 個停用，沒有右鍵整合。

| 停用的動作 | 實測原因 |
| :--- | :--- |
| `compress-pdf` | 影像重取樣（`PdfStructuralCompressionOptimizer.ApplyDownsample`）以 `System.Drawing` 解碼、縮放、存 JPEG；非 Windows 拋 `PlatformNotSupportedException`。同一份 10.79 MB 的 PDF：Windows 縮小 98.25%，Linux／macOS 0%。 |
| `md2word` | `MarkdownToWordProcessor.DocxWriter.GetImageExtent` 以 `System.Drawing.Image.FromFile` 量圖片尺寸；純文字文件在兩個平台可轉。 |
| `img2pdf`、`img-merge`、`img-stitch`、`img-compress`、`img-to-*` | `WicImageHelper`（WIC）、`System.Drawing`、`Imazen.WebP.NativeRuntime.win-x64`。 |
| `pdf2img`（以及 `split-pdf` 的縮圖） | `Windows.Data.Pdf`。**不在本計畫**。 |
| `print-pdf` | `System.Drawing.Printing`。**不在本計畫**。 |

微軟自 .NET 7 起不支援 `System.Drawing.Common` 在非 Windows 執行，所以前七個動作是同一個原因。

另一個在 Windows 也存在的問題：`TryDownsampleImage` 捕捉例外後只印 `[Warning]`，最後仍顯示「已經很難再壓縮」，exit code 為 0。使用者與 CI 都無法分辨「壓不動」與「沒壓成」。

## 2. 目標

1. macOS／Linux 上 `compress-pdf`、`md2word`、五個圖片動作可用，且結果經過有意義的驗證。
2. macOS（Finder）與 Linux（GNOME 檔案管理員）可以對檔案按右鍵執行 Clickra，開啟與 Windows 相同的精簡視窗。
3. **Windows 的輸出與行為不變**，套件體積不增加。唯一例外是第 4 節的錯誤訊息修正。

一個分支、多個原子提交。

## 3. 圖片處理：共用介面，兩種實作

- 在 Core 定義一個點陣圖介面，涵蓋目前七個動作實際用到的操作：讀取尺寸與解析度、解碼、縮放、分離透明通道、合成（拼接）、編碼（JPEG／PNG／WebP，含品質）。先盤點現有呼叫，介面只放用得到的操作。
- **Windows**：包住現有的 `System.Drawing`／WIC／Imazen 程式碼。現有測試與 fixture 的輸出不得改變。
- **macOS／Linux**：以 SkiaSharp 實作。版本必須與 `Clickra.Desktop`（Avalonia）已帶入的 SkiaSharp 一致，避免兩份原生函式庫。
- 執行期依作業系統選擇實作；處理器（Processor）只依賴介面，不再直接呼叫 `System.Drawing`。
- 平台差異要寫進能力表，而不是讓使用者試了才失敗：
  - HEIC／HEIF：Skia 不支援。非 Windows 上 `img-to-heic` 維持停用，HEIC 輸入檔在選檔時就說明不支援。
  - 其他格式（JPEG、PNG、WebP、GIF、BMP）預期可用，以實測為準。
- 體積：Windows 的 MSIX、CLI、Shell 不得因此多帶 Skia 原生函式庫；macOS／Linux 的 CLI 會增加，回報增加量。

## 4. 壓縮失敗要說實話（三個平台都改）

- 影像重取樣失敗時要計數並回報：部分失敗時告知「有 N 張圖片沒有壓縮」；全部失敗且檔案未變小時不可顯示「已經很難再壓縮」。
- 新增的介面文字照 `ui_writing_guide.md`，五個語言檔。
- 這是修正既有行為，Windows 也適用。

## 5. 右鍵整合

2026-12-09 對照同類開源工具 Filee（MIT，C#／Avalonia）後修訂，使用者已同意。只參考做法，不搬程式碼。

**入口設計**

- 兩個平台都只有**一個入口**「用 Clickra 處理」：把選取的檔案交給 Clickra，開啟主視窗並帶入檔案，由使用者選動作（等同把檔案拖進主視窗）。
- 不做「每個動作一個選單項目」。Finder 沒有子選單，逐項列出會讓選單很擠；日後若要加單一動作的捷徑，另行決定。

**macOS：由 App 自己提供服務**

- 在 `Clickra.app` 的 `Info.plist` 宣告 `NSServices`（選單文字、訊息名稱、`NSPortName`、`NSSendFileTypes`），App 啟動時註冊處理該訊息的物件；系統直接把選取的檔案交給 Clickra（未執行時會先啟動）。
- 不安裝 `.workflow`、不寫入 `~/Library/Services`，App 移動位置後不會失效。
- 選單文字的在地化放在各語言的 `.lproj/ServicesMenu.strings`，五個語言。
- 設定頁的開關對應系統的服務啟用狀態；無法由程式切換時，說明到「系統設定 → 鍵盤 → 鍵盤快速鍵 → 服務」開關。
- NativeAOT 下以 Objective-C runtime 的 P/Invoke 實作，不新增相依套件。

**Linux：各檔案管理員各寫一個小設定檔**

- GNOME 檔案（Nautilus）：`~/.local/share/nautilus/scripts/` 下的指令碼（出現在「指令碼」子選單；無法依檔案類型過濾）。
- Nemo：`~/.local/share/nemo/actions/*.nemo_action`。
- KDE（Dolphin）：`~/.local/share/kio/servicemenus/*.desktop`。
- Thunar：`~/.local/share/Thunar/sendto/*.desktop`。
- 由設定頁開啟與關閉；關閉時只移除 Clickra 自己寫入的檔案（先確認內容指向 Clickra 才刪）。App 位置改變後，下次啟動時修正路徑。
- 正式保證範圍仍只有 GNOME；其餘三種標示為「未經實機驗證」。

**共通**

- 帶入不支援的檔案類型時，主視窗照現有行為說明，不可無聲失敗。
- 首頁提示卡與設定頁文字改為實際狀態（已開啟／未開啟／如何使用），不再顯示「將在之後的版本提供」。
- 安裝、移除、路徑修正的邏輯放在可測試的類別，目錄以參數注入。

**實作前先在 CI 探測（回報後才動手）**

- macOS：未簽章（ad-hoc）的 `Clickra.app` 宣告的服務是否被系統登錄（`pbs -update` 後查詢登錄清單）；以指令方式觸發服務後 Clickra 是否收到檔案並開出視窗（截圖）。
- Linux：產生四種設定檔後，以各自的呼叫方式模擬執行，確認 Clickra 開啟並帶入檔案（截圖）。

**驗證的誠實邊界**

CI 無法操作 Finder 或檔案管理員的選單。CI 能驗的是：服務有被系統登錄、設定檔內容正確、模擬呼叫能開出視窗、關閉後無殘餘。**選單上實際長什麼樣子沒有人看過**，必須記入 `testing_status.md` 的「只能實機驗」項目，並在 README 標示為預覽。

## 6. 測試

「exit code 為 0 且輸出檔有效」不算通過（4.1.1.0 的教訓）。每個動作要驗結果：

- `compress-pdf`：同一份擬真照片 PDF 在三個平台的縮小比例相近（門檻由實測訂定並寫入 CI）。
- `md2word`：含圖片的文件產出的 `.docx` 內有圖片，且圖片尺寸與 Windows 相同。
- 圖片動作：輸出能被重新解碼，尺寸、格式、頁數符合預期；壓縮後檔案確實變小；透明通道保留。
- 介面的契約測試（Contract Test）對兩種實作跑同一組案例。
- CI 的 `unix-desktop-probe` 增加：帶入圖片後的動作清單截圖、右鍵執行的精簡視窗截圖。
- Windows：既有測試、`measure_coverage.ps1 -CheckThresholds`、`ui_smoke.ps1` 全過，門檻不下降。
- 同步更新 [testing_status.md](../development/testing_status.md)。

## 7. 不在本計畫內（4.2 之前仍須完成）

- `pdf2img` 與 `split-pdf` 縮圖：需要跨平台的 PDF 繪圖引擎，會引進新的原生相依並影響體積，另立計畫並先請使用者選定引擎。
- `print-pdf`：各系統列印機制不同，另立計畫。
- PDF 壓縮效果的改進（歸 [F2-9]，本計畫合併後另開 PR）：2026-12-09 對照 Filee 後確認 Clickra 目前只處理「超過 30 萬像素且資料超過 100 KB、解析度高於目標」的圖片，且靠寬高比對圖片。待改進：由頁面繪圖指令計算每張圖的實際繪製大小、取消固定門檻、解析度未超標的 JPEG 也評估以較低品質重存、顏色少的圖形改用無損、只在變小時替換、合併重複圖片、所有資料流以最高等級重新壓縮。這會改變 Windows 的輸出，所以不放進本計畫。
- macOS 簽章與公證、Intel Mac、ARM64 Linux；GNOME 以外桌面環境的實機驗證。

合併本計畫時，把上述項目寫進 `ROADMAP.md` 的「目前待辦順序」，註明「4.2 之前完成」。

## 8. 提交與停點

分支：`feat/unix-feature-parity`（3 個單詞、19 個字元），從最新 `main` 開。

1. `docs(docs)`：本計畫、specs README 索引、ROADMAP。
2. `refactor(core)`：點陣圖介面與 Windows 實作，處理器改依賴介面（Windows 輸出不變）。
3. `feat(core)`：Skia 實作；契約測試。
4. `test(ci)`：三個平台實跑七個動作並驗結果。
5. `feat(core)`：依實測更新能力表（含 HEIC 的處理）。
6. `fix(core)`：壓縮失敗的回報與文字。
7. `feat(shell)`：右鍵整合的安裝／移除與設定頁、首頁文字。
8. `chore(ci)`：probe 截圖與安裝驗證。
9. `docs(docs)`：README、testing_status、ROADMAP 階段狀態。
10. 版本號與 CHANGELOG／StoreListing（分開提交）。

停點：右鍵整合調查回報後；第 3 個提交後（回報 Windows 輸出是否不變與體積）；第 5 個提交後（回報三個平台實測數字）。

版本號：依 release_guideline 第 2 節於 PR 時決定，須經使用者同意。
