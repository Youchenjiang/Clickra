# 刪除舊介面原始碼

> 狀態：已實作（4.0.2.0，2026-12-05）
> 里程碑：[F1-17] v4.0.0 Unified Cross-Platform Modern GUI
> 範圍：`src/Clickra.Fluent` 整個專案、`src/Clickra.CLI` 裡的視窗程式碼、相關的建置腳本、CI、測試與文件。
> 相關：[v4_release_plan.md](archive/v4_release_plan.md)（4.0 起安裝檔已不含 `Clickra.exe` 與 Fluent）、[context_menu_desktop_plan.md](context_menu_desktop_plan.md)。
> 寫本計畫前已對照 `.agent/guidelines.md` 與 `release_guideline.md`。

## 1. 現況

4.0.0.0 的安裝檔只有 `ClickraLauncher.exe`、`Clickra.Desktop.exe`、`ClickraShell`。舊介面已經不會到使用者手上，但原始碼還在：

| 位置 | 內容 | 大小 | 處理 |
| :--- | :--- | :--- | :--- |
| `src/Clickra.Fluent` | WinUI 3 舊介面 | 24 檔、約 4,850 行 | 整個刪除 |
| `packaging/msix/AppxManifest.Fluent.xml` | Fluent 獨立套件的設定 | 1 檔 | 刪除 |
| `src/Clickra.CLI/Dashboard` | 經典儀表板 | 19 檔、約 5,150 行 | 刪除 |
| `src/Clickra.CLI/Progress` | 進度視窗（含列印、分割、批次改名、Markdown 的小畫面） | 11 檔、約 6,580 行 | 刪除 |
| `src/Clickra.CLI/UI`、`Native` | 上面兩者用的繪圖、版面、Win32 | 16 檔、約 2,860 行 | 沒有其他地方用到的才刪 |
| `src/Clickra.CLI/Cli` | 命令列進入點 | 5 檔、約 1,660 行 | **保留**，拿掉開視窗的分支 |
| `src/ClickraLauncher` | 安裝檔的進入點 | — | **保留**（只更新過時的說明文字） |

合計約 2 萬行。

## 2. 不能刪的

- **`Clickra.CLI` 專案本身。** 它產出 `dotnet tool`（`clickra`）以及 Linux、macOS、Windows 的免安裝命令列壓縮檔，4.0.0.0 的 GitHub Release 附的就是這三個。
- **Launcher。** 開始功能表與右鍵都先經過它；它負責啟動新介面、剛更新完的重試與提示、`--version`。
- **Core 與 Desktop 還在用的共用程式碼**（`src/Shared`、版面計算若被 Desktop 或測試引用）。刪之前逐一查引用，不靠資料夾名稱判斷。

## 3. 會改變的行為

Store 安裝的使用者：**沒有任何改變**。

免安裝的 Windows 命令列壓縮檔（`clickra-cli-win-x64.zip`）會改變，這是唯一對外可見的差異：

| 用法 | 現在 | 之後 |
| :--- | :--- | :--- |
| 不帶參數執行 | 開經典儀表板 | 顯示用法說明 |
| 帶命令執行（例如 `compress-pdf a.pdf`） | 開進度視窗 | 在主控台顯示進度與結果，和 Linux、macOS 版一致 |
| 需要選項的命令（列印、分割、批次改名、Markdown） | 開小視窗選 | 用參數指定；沒給必要參數時顯示該命令的用法 |
| `--deploy` | 部署右鍵選單（免安裝版） | 待確認，見第 6 節 |

Windows 版要從視窗程式（`WinExe`）改成主控台程式（`Exe`），否則看不到輸出。

## 4. 做法

1. **先盤點，不動手**：列出 `Dashboard`、`Progress`、`UI`、`Native`、`Clickra.Fluent` 每個檔案被誰引用（`src`、`tests`、`scripts`、`.github`、`packaging`），分成「可刪」「要保留並搬到哪」「不確定」。回報後才開始刪。
2. 命令列的無視窗路徑：確認每個命令在 Windows 上不開視窗也能跑完（Linux 的路徑已經是這樣，`TestSuite.CliHeadless` 有測）。需要選項的四個命令補齊參數與用法說明。
3. 刪除視窗程式碼與 Fluent 專案；`Clickra.csproj` 拿掉只給視窗用的套件、圖示與設定。
4. 腳本與 CI：`build_common.ps1`、`build_store.ps1`、`reinstall_msix.ps1`、`run_tests.ps1`、`bump_version.ps1`、`verify_icon_assets.ps1`、`pr_preflight.py`、`pr_verification.py`、`ci.yml`、`dependency-security-scan.yml`、`scripts/architecture/generate_layers.py` 裡的 Fluent 與舊視窗相關步驟。
5. 測試：`TestSuite.DashboardLayout`、`TestSuite.ProgressWindow` 等只測舊視窗的刪除；測到共用邏輯的改成測 Core 或 Desktop 的對應部分，**不可為了讓測試通過而刪掉仍有意義的檢查**。架構守衛加一條：`src/Clickra.CLI` 不得出現視窗類別。
6. 語言檔：只有舊介面用的字串鍵移除（`TestSuite.LocalizationOrphans` 會抓）；`packaging/msix/Strings` 同樣檢查。
7. 文件：`ARCHITECTURE.md`、`docs/development/` 裡描述 Fluent、儀表板、雙軌的段落改成現況；過時的整份文件移到 `docs/development/archive`。Launcher 的說明文字（「routes to Fluent (optional) or NativeAOT Dashboard」）更正。

## 5. 驗證

- 完整測試通過；刪掉幾個測試、搬了幾個，列表回報。
- 三個平台的命令列建置成功（CI 既有的 Linux x64、macOS ARM64、Windows x64）與 `dotnet tool` 打包成功。
- Windows 命令列實機：`clickra`（用法）、`clickra --version`、`compress-pdf`、`merge-pdf`、`pdf2img`、`split-pdf`（帶參數）各跑一次，主控台有進度與結果、結束碼正確、沒有任何視窗。
- 安裝檔：大小與 4.0.1.0 相比不變或變小；升級安裝後開始功能表、右鍵（一般動作與四個要選選項的動作）、設定、歷史都正常。**安裝檔的內容不應因為這個 PR 而改變**，用檔案清單比對。
- `git grep` 不再有 `Clickra.Fluent`、`DashboardWindow`、`ProgressWindow`（歷史性文件與 CHANGELOG 除外）。

## 6. 開始前要確認的

1. **`--deploy` 的去留。** 它是給免安裝版註冊右鍵選單用的；右鍵之後會呼叫誰？舊做法是呼叫 `Clickra.exe` 開進度視窗，視窗刪掉後這條路就斷了。選項：(a) 移除 `--deploy`，免安裝版只當命令列用；(b) 保留但右鍵改成只跑無視窗命令。盤點時查清楚現況再由使用者決定。
2. **Fluent 獨立套件有沒有上架過。** 如果 Partner Center 上有 `Clickra.Fluent` 這個套件或附加項目，需要使用者去下架或停止更新；原始碼刪除後無法再為它出版本。
3. **有沒有人在用 Windows 免安裝版的視窗。** 沒有統計資料；CHANGELOG 要寫明這項改變。

## 7. 提交

分支：`refactor/remove-legacy-ui`，從**主視窗排隊的 PR 合併之後**的 `main` 開。

1. `refactor(cli)`：命令列在 Windows 上走無視窗路徑；四個要選選項的命令補參數與用法。
2. `refactor(cli)`：刪除 `Dashboard`、`Progress` 與只有它們用的 `UI`、`Native`。
3. `refactor(shell)`：刪除 `Clickra.Fluent` 與 `AppxManifest.Fluent.xml`。
4. `chore(ci)`：腳本與 CI 清掉相關步驟。
5. `test(core)`：測試刪除、搬移與新的架構守衛。
6. `docs(docs)`：架構與開發文件、本計畫狀態、ROADMAP。
7. `chore(msix)`：升版號、CHANGELOG、Store 說明。

版本號：開 PR 前依 release_guideline 第 2 節決定，須經使用者同意。（這個 PR 改到 `src/`，必須升版；它沒有讓 Clickra 多會做什麼。）

第 1 節的盤點回報、以及第 1 個提交完成後，各停一次。
