# macOS 與 Linux 的桌面版

> 狀態：實作中（2026-12-08 定案）。使用者 2026-12-07 決定：這是下一個 PR。
> 里程碑：[F1-17] v4.0.0 Unified Cross-Platform Modern GUI
> 上層計畫：[v4_cross_platform_master_plan.md](v4_cross_platform_master_plan.md) 階段三尚未完成的部分（排程表第 13 步）。
> 寫本計畫前已對照 `AGENTS.md`、`.agent/guidelines.md`、`release_guideline.md`。

## 1. 現況（2026-12-06 查證）

| | Windows | macOS | Linux |
| :--- | :--- | :--- | :--- |
| 命令列 | 有 | 有 | 有 |
| 桌面介面 | 有，已上架 | 沒有 | 沒有 |
| 右鍵整合 | 有 | 沒有 | 沒有 |
| CI 編譯桌面介面 | 有 | **沒有** | **沒有** |
| 有人實際開過視窗 | 有 | 沒有 | 沒有 |

桌面介面用 Avalonia 寫，專案同時有 `net8.0` 與 Windows 兩種目標，所以理論上能在另外兩個平台編譯，但從來沒有驗證過。

桌面介面裡直接用到 Windows 專屬功能的地方不多（約 6 個檔案：`Controls/Motion.cs`、`Views/Dialogs.cs`、`Views/CompactProgressWindow.axaml.cs`、`PrintPreviewViewModel.cs`、`SplitWorkspaceViewModel.cs` 等，涉及 P/Invoke、登錄檔、`System.Drawing`、`explorer.exe`）。

真正的限制在 Core：**PDF 頁面影像靠 Windows 內建的 PDF 引擎**（`Windows.Data.Pdf`），圖片編解碼與列印靠 `System.Drawing`／WIC／`Imazen.WebP.win-x64`。2026-12-07 盤點 18 個動作在 macOS／Linux 的狀態：
- **5 個完全可用**：`merge-pdf`、`decrypt-pdf`、`translate-pdf`、`md2pdf`、`batch-rename`。
- **3 個需要本機安裝 LibreOffice**：`word2pdf`、`excel2pdf`、`ppt2pdf`（兩平台無 Microsoft Office COM，且設定頁自動下載 MSI 為 Windows 專屬）。
- **1 個半可用（無縮圖）**：`split-pdf`（核心分割可用，但 `SplitWorkspaceViewModel`／`PdfPageThumbnailQuery` 依賴 `Windows.Data.Pdf` 與 `System.Drawing.Bitmap`）。
- **2 個待實測**：`compress-pdf`（`PdfStructuralCompressionOptimizer` 影像重取樣引用 `System.Drawing`）、`md2word`（`MarkdownToWordProcessor` 內嵌圖片尺寸量測引用 `System.Drawing`）。
- **7 個目前做不到**：`pdf2img`（`Windows.Data.Pdf`＋`System.Drawing`＋`Imazen.WebP.win-x64`）、`print-pdf`（`System.Drawing.Printing`／`System.Drawing`），以及圖片類全部 5 個動作（`img2pdf`、`img-merge`、`img-stitch`、`img-compress`、`img-to-*`，皆卡在 `System.Drawing`＋`WicImageHelper`）。

## 2. 這個 PR 的目標

macOS 與 Linux 的使用者可以下載、開啟桌面介面，並完成在該平台上做得到的動作；做不到的動作明確標示，不會點了才失敗。macOS／Linux 的右鍵整合延後至後續 PR 實作（第一版預覽先於介面說明「右鍵選單將在之後的版本提供」）。

一個分支、多個原子提交（同一個目標，不拆成多個 PR）。唯一會另案處理的是「把 PDF 引擎換成跨平台的」，因為那會改變 Windows 版的行為與安裝檔大小，是不同的事，見第 6 節。

## 3. 步驟

**第 1 步：盤點（只讀，回報後才動手）**

- 在 CI 的 `ubuntu-latest` 與 `macos-latest` 試編 `Clickra.Desktop`（`net8.0`），列出所有編譯錯誤與警告。
- 逐一列出 18 個動作在三個平台的狀態：能用／要 LibreOffice／目前做不到（原因）。
- 列出桌面介面裡每一處 Windows 專屬呼叫，以及在另外兩個平台應該怎麼做（換成跨平台寫法、用平台判斷包起來、或該功能不提供）。
- 設定頁、歷史頁、系統匣圖示、通知、開啟所在資料夾、檔案挑選、字型、深色淺色跟隨系統：各自在兩個平台的狀態。
- 文字裡寫死 Windows 概念的地方（「檔案總管」「右鍵選單」「工作列」）。

**第 2 步：能編譯、能跑測試**

- CI 在兩個平台編譯 `Clickra.Desktop`，並執行 `Clickra.Desktop.Tests` 裡不依賴 Windows 引擎的測試（測試要能標示自己需要哪個平台）。
- Windows 專屬的呼叫改成平台判斷或抽象；**Windows 上的行為不得改變**（現有測試與 `ui_smoke.ps1` 全過）。

**第 3 步：做不到的動作要說清楚**

- 該平台做不到的動作在動作清單裡停用，並寫明原因（例如「這個功能目前只支援 Windows」）；不可以讓使用者選了、放了檔案才失敗。
- 需要 LibreOffice 的動作，沿用現有「還沒有能轉 Office 文件的工具」的引導。
- 平台用語：「檔案總管」在 macOS 是 Finder、Linux 是檔案管理員；其餘照 `ui_writing_guide.md`，五個語言檔。

**第 4 步：打包與發佈（本次 PR 範圍）**

- 共用腳本：`scripts/package_unix_desktop.sh`（CI 與 `release.yml` 共用）。
- macOS：`Clickra.app/Contents/{MacOS,Resources,Info.plist}`（Apple Silicon `osx-arm64`，內建 ad-hoc `codesign -s -` 暫不簽章、支援高解析度，版本取自 `src/Directory.Build.props`、圖示 `.icns` 由現有產品圖示產生），以 `ditto` 壓成 `clickra-desktop-osx-arm64.zip`。**2026-12-29 起改為 dmg，見第 8 節。**
- Linux：x64 tarball（`clickra-desktop-linux-x64.tar.gz`，含執行檔、必要原生函式庫、`.desktop`、圖示、簡短 README；保留執行權限）。**2026-12-29 起改為 AppImage，見第 8 節。**
- 僅 GitHub Release：`.github/workflows/release.yml` 建置並上傳上述兩個壓縮檔，Release 說明標註「macOS／Linux 桌面版為預覽，未簽章」；Store 與 MSIX 流程不受影響。
- README 的安裝段落同步更新（含 macOS 首次開啟未簽章 App 的系統設定放行步驟與可用／不可用動作列表）。

**第 5 步：右鍵整合（後續 PR）**

- macOS：Finder 的快速動作（Quick Actions／Services）。
- Linux：至少支援 GNOME 的檔案管理員（Nautilus）；KDE（Dolphin）視工作量。
- 都是呼叫桌面介面的右鍵執行模式（精簡視窗），和 Windows 同一套；安裝與移除方式要寫明。

**第 6 步：實機驗收**

- 兩個平台各做一次：開啟、放檔案、每個可用的動作跑一次、設定與歷史、深色淺色、右鍵執行。
- 誰來驗、用什麼機器，見第 5 節。

## 4. 測試

- 新增或改動的平台判斷都要有測試；平台能力表（哪個動作在哪個平台可用）是一張可測的資料表，不是散在各處的 `if`。
- CI 在三個平台都跑桌面介面的測試。
- 合併時更新 [testing_status.md](../development/testing_status.md)：新增「macOS／Linux 只能實機驗的項目」。

## 5. 已定案決定（2026-12-08）

1. **第一版的功能範圍。** 可啟動、可用不依賴 Windows 的功能（`merge-pdf`、`decrypt-pdf`、`translate-pdf`、`md2pdf`、`batch-rename`、`split-pdf` 無縮圖、以及本機已安裝 LibreOffice 時的 Office 轉 PDF）；其餘動作在清單中停用並顯示原因，發佈時標示為預覽版。圖片功能與 PDF 轉圖的跨平台化不在本 PR，之後另立項目。
2. **macOS 的簽章與公證。** 暫不簽章，於使用說明寫明首次開啟的系統放行步驟。
3. **實機驗收方式。** 驗證以 CI 自動檢查與截圖（`unix-desktop-probe`）為準，非 Windows 桌面端標示為預覽版。
4. **Linux 支援範圍與封裝格式。** 只保證 GNOME 桌面環境，以 tarball 發佈（2026-12-29 使用者要求改成一般的安裝檔，見第 8 節）。

## 6. 不在這個 PR 內

- 把 PDF 頁面影像與圖片編解碼換成跨平台引擎（例如 PDFium、Skia），回到單一 `net8.0` 目標。這會改變 Windows 版的行為與大小，另案評估。
- macOS／Linux 的自動更新、套件管理器（Homebrew、Flathub、AUR）。有新版時的提示已另外加上（2027-01-01，見 [whats_new_hints_plan.md](whats_new_hints_plan.md)），仍不會自動更新。
- ARM64 Linux、Intel Mac（視盤點結果決定是否順手加）。

## 7. 提交

分支：`feat/unix-desktop-support`（3 個單詞、20 個字元），從最新 `main` 開。

1. `docs(docs)`：本計畫、ROADMAP。
2. `chore(ci)`：兩個平台編譯與測試桌面介面。
3. `refactor(shell)`：Windows 專屬呼叫改成平台判斷或抽象（Windows 行為不變）。
4. `feat(shell)`：平台能力表、做不到的動作停用與說明、平台用語。
5. `feat(msix)` 或 `chore(ci)`：macOS 與 Linux 的打包與 `release.yml`。
6. `feat(shell)`：macOS 與 Linux 的右鍵整合。
7. `test(shell)`：平台判斷與能力表的測試；`testing_status.md`。
8. `docs(docs)`：README、安裝說明、跨平台計畫的狀態。
9. `chore(msix)`：升版號與 manifests；`docs(docs)`：CHANGELOG 與 Store 說明（分開提交）。

版本號：開 PR 前依 release_guideline 第 2 節決定，須經使用者同意。（Clickra 多了兩個可以使用桌面介面的平台，屬於「多會做一件事」；合併後 Windows 版也會跟著上架一版。）

第 1 步盤點回報後、第 3 個提交後、第 5 個提交後，各停一次。

## 8. 改用一般的安裝檔（2026-12-29）

使用者 2026-12-29 要求：桌面版不要再用壓縮檔，「改成一般的安裝檔」。分支：`feat/unix-installers`。

| 平台 | 以前 | 現在 | 使用者怎麼裝 |
| :--- | :--- | :--- | :--- |
| macOS（arm64、x64） | `Clickra.app` 壓成 zip | `clickra-desktop-osx-*.dmg` | 開啟後把 Clickra 拖到「應用程式」 |
| Linux（x64、arm64） | tar.gz | `clickra-desktop-linux-*.AppImage` | 設為可執行後直接開啟 |

- **dmg**：用 macOS 內建的 `hdiutil`，內容是 `Clickra.app` 和指向 `/Applications` 的連結。打包後會重新掛載，檢查簽章與檔案。dmg 不會改變第一次開啟的警告，macOS 仍是未公證的預覽版（使用者 2026-12-17 決定，見 [unix_arch_coverage_plan.md](unix_arch_coverage_plan.md) 第 7 節）。
- **AppImage**：由 AppImage 專案的 `type2-runtime`（固定版本 `20251108` 並核對 SHA-256）加上 squashfs 映像組成，只需要 `squashfs-tools`。`AppRun` 是指向執行檔的連結，中間沒有額外的腳本。使用者的系統需要 FUSE（`fusermount3`），Ubuntu 桌面版已內建。
- **路徑**：AppImage 執行時掛載在暫存資料夾，關閉後就消失。右鍵選單與變更語言後的重新開啟改用 `AppExecutable.RelaunchPath`，寫入的是 AppImage 檔案本身的位置。
- **系統版本**：執行檔需要編譯機器的 glibc。`ubuntu-latest` 換到較新的系統後，4.2.0.0 到 4.2.3.0 的 Linux x64 桌面版需要 glibc 2.43，在 Ubuntu 24.04 打不開。Linux 下載檔固定在 `ubuntu-24.04` 編譯，打包時由 `scripts/check_glibc_floor.sh` 檢查，需要超過 glibc 2.39 就停止。
- **命令列版**：維持壓縮檔，因為執行檔旁邊必須有函式庫檔案。Windows 的 zip 以前只有 `Clickra.exe`，少了 WebP 需要的檔案；現在補上，並改為從解壓縮後的檔案跑 CI 檢查。

只能實機確認的項目：從瀏覽器下載後第一次開啟 dmg 與 App 的提示、各 Linux 桌面環境按兩下 AppImage 的反應。
