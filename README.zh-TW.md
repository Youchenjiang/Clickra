<div align="center">
<img src="assets/primary/clickra-icon-primary-256.png" alt="Clickra Logo" width="80" height="80" />
<h1>Clickra</h1>
<p>高效能的 Windows 10 / 11 文件轉換與 PDF 工具套件</p>
<p>
<a href="https://apps.microsoft.com/detail/9NGLBF6P1KLD"><img src="https://img.shields.io/badge/Microsoft%20Store-Clickra-blue?style=flat-square&logo=microsoft-store" alt="Microsoft Store" /></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/License-Apache%202.0-blue?style=flat-square" alt="License: Apache 2.0" /></a>
</p>
<p>
<a href="README.md">English</a> | <b>繁體中文</b>
</p>
</div>

**Clickra**（中文介面叫「搞定啦」）是一款以本機優先（Local-First）為核心的 Windows 10 / 11 文件轉換與 PDF 工具套件，將 19 項檔案處理工具直接整合至檔案總管右鍵選單與桌面應用程式，不依賴 Python 執行環境，無冷啟動延遲。

## 主要功能

### 檔案總管右鍵選單與精簡視窗
- **右鍵整合**：所有已啟用的動作集中在「搞定啦」右鍵子選單，具備多語系選單標題與對應動作圖示。
- **整個資料夾**：在一個或多個資料夾上按右鍵，直接轉換裡面這一層的檔案；選單只列出適合這些檔案的動作。
- **精簡進度視窗**：從右鍵發起動作會開啟輕量精簡視窗，支援多批並行處理、Office 引擎排隊等待提示，以及逐檔輸入密碼解鎖、略過與停止。
- **專屬選項與安靜模式**：列印、批次改名、Markdown 與分割會在開始前顯示專屬選項畫面；亦可在設定啟用安靜模式，於背景處理完成後顯示通知。

### 主視窗（轉檔、歷史、設定）
- **轉檔**：拖放或選擇檔案後可同時處理最多 2 件工作，其餘依序排隊；可隨時點「先做這個」插隊優先處理、移除或停止，切回「轉檔」分頁時會自動重新整理最近處理紀錄。
- **歷史**：依日期分組與篩選（全部／完成／沒有完成）、展開檢視錯誤明細、「再處理一次」、繼續已暫停的工作（永久保留直至手動停止），或開啟集中日誌。
- **設定**：設定預設儲存資料夾、介面語言（依系統設定或繁中、英文、簡中、日文、韓文五種語言）、外觀主題（淺色／深色／依系統設定）、右鍵行為與顯示項目、各功能預設值（PDF 壓縮、PDF 轉圖片、PDF 翻譯、列印、Office 引擎、Markdown、圖片壓縮），以及關於／查看日誌／問題回報。

### Office 轉 PDF
透過已安裝的 **Microsoft Office**，或本機 **LibreOffice**，在背景將 Word、Excel 與 PowerPoint 文件轉為 PDF。支援自動、Microsoft Office 與 LibreOffice 模式；未安裝 Office 時，可直接在設定頁下載並管理 LibreOffice。

### Markdown 文件
- **Markdown 轉 PDF / Word**：將 `.md` 與 `.markdown` 轉成 PDF 或 DOCX，保留標題、段落、清單、引用、程式碼區塊、表格、連結與本機相對圖片。
- **Word 轉 Markdown**：將 Word 文件（`.docx`、`.doc`）轉成 Markdown，保留標題、清單、表格、註腳、公式與圖片。由 Clickra 從 Markdown 做出的 Word 檔，可以轉回原本的 Markdown。
- **文件範本與選項**：可選內建 Default、Minimal、Academic 樣式或匯入 Word `.docx` 範本，並於單次處理前調整紙張大小、文字縮放與程式碼主題。

### 簡繁轉換
- **轉成繁體或簡體中文**：轉換 Word 文件（`.docx`、`.doc`）、純文字、Markdown 與字幕（SRT、VTT、ASS），依整個詞判斷用字，也可以一併換成當地的用詞（「软件」變成「軟體」）。
- **排版不變**：有安裝 Microsoft Word 時使用 Word 內建的轉換，沒有時以內建詞庫直接轉換文件。讀得懂 Big5 與 GBK 的舊文字檔，結果存成 UTF-8。

### PDF 工具
- **壓縮**：提供 4 段式品質滑桿縮小 PDF 檔案大小。
- **合併**：依自訂順序將多份 PDF 合併為單一檔案。
- **分割**：具頁面縮圖預覽的視覺化分割工具，支援自訂分段、每頁拆成一份與固定頁數模式。
- **PDF 轉圖片**：匯出為 PNG、JPG 或 WebP，支援自訂 DPI（72–300）與頁碼範圍。
- **旋轉**：把每一頁向左、向右或 180 度旋轉，也能和圖片一起選；文字與書籤不變。
- **PDF 轉 PPTX**：把每一頁還原成可編輯的投影片，文字、圖形、線條與圖片各自分開；掃描的頁面會先辨識文字（請校對辨識結果）。
- **PDF 轉 Markdown**：把論文和其他 PDF 照閱讀順序轉成 Markdown，保留標題、清單、表格、註腳、LaTeX 公式，演算法放進程式碼區塊；圖和太複雜的表格存成旁邊的圖片。掃描的頁面保留成圖片。
- **PDF 翻譯**：保留版面配置、CJK 字型縮放與技術術語，可於設定選擇 **Google 翻譯**（免費）或**自訂 AI 服務**（OpenAI 相容 API 網址、模型與金鑰）。
- **解密**：移除受保護 PDF 的密碼或使用限制；各項 PDF 工具亦支援處理中當場解鎖與逐檔略過。
- **列印**：即時列印預覽工作區，支援每張多頁排版（1/2/4/6/9/16 頁）、紙張／色彩／份數／縮放設定與放大預覽。

### 圖片工具
- **圖片轉 PDF**：將每張圖片（JPG、PNG、WebP）各自轉成 PDF。
- **合併圖片為 PDF**：將多張圖片合併為單一多頁 PDF。
- **垂直拼接長圖**：將多張圖片由上而下接成一張長圖。
- **旋轉與翻轉圖片**：向左、向右或 180 度旋轉，也可以左右或上下翻轉；照片的拍攝日期、地點與色彩都會留著。
- **裁切圖片**：在畫面上框出要留下的部分，可以自由拉或固定比例，一次處理一張或多張。
- **壓縮圖片**：縮小圖片檔案容量並維持畫質。
- **圖片格式轉換**：在 PNG、JPG、WebP、GIF、HEIC 之間轉換格式。

### 批次重新命名
- 支援檔案與資料夾的流水號編排、前後綴、尋找與取代（文字／正規表示式）、時間戳、大小寫轉換、副檔名調整與循環互換安全更名（`A ⇄ B`）。

### 本機優先與隱私保護
- **核心處理 100% 在本機裝置執行**：PDF 合併、分割、壓縮、解密、轉 PPTX（含文字辨識）、轉 Markdown、Office 轉 PDF、簡繁轉換、圖片轉檔、壓縮、旋轉、裁切與拼接皆 100% 在您的裝置本機完成，不需網際網路連線。
- **不收集、不傳送個人資料與遙測**：Clickra 不收集也不向外部傳送任何個人資訊、遙測、分析資料或使用紀錄；轉換歷史（`history.log`）與診斷日誌（`logs/`）僅儲存在您的本機裝置上。
- **明確的網路連線**：僅在您主動使用選用的 **PDF 翻譯**（`translate-pdf`），在設定頁手動選擇下載 **LibreOffice 安裝檔**，或第一次把掃描的 PDF 轉成 PPTX、需要下載**文字辨識模型**（約 27 MB，文件不會上傳）時，才會連線至外部服務。macOS 與 Linux 打開主視窗時，另外會向 GitHub 查詢最新的版本號碼，可以在設定關掉。詳情請參閱 [PRIVACY.md](PRIVACY.md)。

## 安裝說明

> **平台支援說明**：**Windows** 提供完整簽章正式版（桌面介面與檔案總管右鍵選單）；**macOS（Apple Silicon 與 Intel）** 與 **Linux（x64 與 ARM64，GNOME）** 提供未簽章桌面端預覽與命令列工具（`Clickra.CLI`），已支援 PDF 壓縮、合併、分割縮圖、轉圖片、CUPS 列印、解密、翻譯、Markdown 轉檔、PNG/JPG/WebP/GIF 圖片處理與批次改名；macOS 另可讀取 TIFF 與 HEIC/HEIF，並在系統支援時輸出 HEIC（Linux 沒有 HEIC 輸出與 TIFF/HEIC/HEIF 輸入）。

### 推薦：Microsoft Store（自動更新）
[![Microsoft Store Badge](https://developer.microsoft.com/en-us/store/badges/images/English_get-it-from-MS.png)](https://apps.microsoft.com/detail/9NGLBF6P1KLD)

### 跨平台 .NET Global Tool（Windows、macOS、Linux）
在 Windows（x64）、macOS（Apple Silicon）或 Linux（x64）上，有 .NET 8 以上就能從 [nuget.org](https://www.nuget.org/packages/Clickra) 安裝命令列工具：
```bash
dotnet tool install -g Clickra
```
執行 `clickra --help` 或 `clickra --info` 即可開始使用。

### 桌面版預覽（macOS 與 Linux，未簽章）
從 [GitHub Releases](https://github.com/Youchenjiang/Clickra/releases) 下載適合您電腦的檔案：

- **macOS 12 以上**：Apple Silicon 用 `clickra-desktop-osx-arm64.dmg`，Intel 用 `clickra-desktop-osx-x64.dmg`
  1. 開啟 `.dmg` 檔，把 **Clickra** 拖到 **Applications**（應用程式）。
  2. 這個預覽版沒有經過 Apple 公證，第一次開啟會被 macOS 擋下：
     - 先從「應用程式」開啟 Clickra，出現無法驗證開發者的提示時關掉它。
     - 開啟 **系統設定** → **隱私權與安全性** → 捲到 **安全性** → 按 **強制打開**（嘗試開啟後約一小時內會出現），再輸入 Mac 的密碼。
- **Linux（GNOME；Ubuntu 24.04、Debian 13、Fedora 40 或更新的版本）**：一般電腦用 `clickra-desktop-linux-x64.AppImage`，ARM64 用 `clickra-desktop-linux-arm64.AppImage`
  1. 把檔案放到固定的資料夾，例如 `~/Applications`。Clickra 直接從這個檔案執行，不必解壓縮或安裝。
  2. 在檔案上按右鍵，開啟 **屬性**，打開 **可作為程式執行**（或執行 `chmod +x clickra-desktop-linux-x64.AppImage`），再按兩下開啟。
  3. 如果沒有反應，請安裝 FUSE（Ubuntu 與 Debian 用 `sudo apt install fuse3`），Linux 需要它才能開啟 AppImage。
  4. 移動檔案後先開啟一次 Clickra，右鍵選單才找得到新位置。要移除時，先在 **設定** 關掉右鍵選單，再刪除檔案。

### 獨立 CLI 原生執行檔（NativeAOT）
不想安裝 .NET 時，也可以從 [GitHub Releases](https://github.com/Youchenjiang/Clickra/releases) 下載命令列版：

- **Windows**：`clickra-cli-win-x64.zip`
- **macOS**：`clickra-cli-osx-arm64.tar.gz`（Apple Silicon）或 `clickra-cli-osx-x64.tar.gz`（Intel）
- **Linux**：`clickra-cli-linux-x64.tar.gz` 或 `clickra-cli-linux-arm64.tar.gz`

解壓縮後請把檔案留在同一個資料夾：程式需要旁邊的函式庫檔案，例如讀寫 WebP 圖片時。

### Release MSIX 封存套件（GitHub Releases）
每個標記版本於 [GitHub Releases](https://github.com/Youchenjiang/Clickra/releases) 會附帶 `Clickra-store.msix`（與 Microsoft Store 上架版本相同的套件，供查核與封存使用）及版本日誌。一般使用者請從上方的 Microsoft Store 安裝，勿從 GitHub Releases 下載側載。

正式簽章規範與維護者控管請參閱 [Code signing policy](docs/development/release/code_signing_policy.md)。

### 解除安裝
開啟 **設定 > 應用程式 > 安裝的應用程式**，找到「**搞定啦**」並選擇 **解除安裝**，右鍵選單整合會隨套件一併移除。選用的外部軟體（Microsoft Office 或 LibreOffice）維持由系統獨立管理。

## 本機開發

### 專案結構
Clickra 由五個專案組成：`Clickra.Core`（領域與處理核心）、`Clickra.Desktop`（NativeAOT Avalonia 介面）、`Clickra.CLI`（跨平台無頭 CLI）、`ClickraLauncher`（NativeAOT 啟動路由器）與 `ClickraShell`（NativeAOT 檔案總管右鍵 COM 擴充）。架構細節見 [docs/architecture/](docs/architecture/README.md)。

### 環境需求
- Windows 10 或 11
- .NET SDK 10
- Visual Studio（含 C++ 工作負載，供 NativeAOT 連結使用）

### 建置
```bash
git clone https://github.com/Youchenjiang/Clickra.git
cd Clickra
powershell -File scripts/build_msix.ps1
```
> **說明**：直接執行 `dotnet run` 未帶 `-r` 時預設使用通用 `net8.0` 目標；若需啟用 Windows 內建 PDF 引擎與 WIC 解碼器，請加上 `-r win-x64`（例如 `dotnet run --project src/Clickra.Desktop/Clickra.Desktop.csproj -r win-x64`）。

### 測試
```bash
dotnet run --project tests/Clickra.Core.Tests/Clickra.Core.Tests.csproj -c Release
dotnet run --project tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj -c Release
```

完整環境設定、覆蓋率量測、UI smoke 檢查與 Git 流程請參閱 [local_build_notes.md](docs/development/local_build_notes.md)。

## 貢獻
發起 Pull Request 前，請先閱讀：
- [local_build_notes.md](docs/development/local_build_notes.md) — 建置、測試、打包與 Git 流程
- [docs/development/release/release_guideline.md](docs/development/release/release_guideline.md) — 版本管理與發布檢查清單
- [docs/development/shell/shell_extension_best_practices.md](docs/development/shell/shell_extension_best_practices.md) — COM 與 NativeAOT 殼層不變量
- [docs/development/shell/shell_diagnostic_guide.md](docs/development/shell/shell_diagnostic_guide.md) — Shell 擴充日誌與診斷
- [docs/architecture/](docs/architecture/README.md) — 系統架構與分層圖
