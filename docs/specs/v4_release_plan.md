# 4.0 上線計畫：縮小範圍，12 月發佈

> 狀態：**4.0.0.0 已於 2026-12-02 送 Microsoft Store 審核**（新介面已成為預設並移除舊介面）；本文件以下第 0～3 節保留為 4.0 上線排程之歷史紀錄。
> 原則：4.0 的定義是「新介面成為預設介面，而且不比 3.x 差」。不是「4.0 想做的都做完」。凡是 3.x 也沒有、或 3.x 用舊方式也能用的，一律移到 4.1。

## 0. 2026-11-29 修訂：4.0 提前到「打包」那個 PR

本節取代第 3 節的 PR 順序與日期；其餘各節（範圍判斷、右鍵接手、驗收清單）仍然有效。

**為什麼修訂**：`main` 上的版本號一變，CI 就會自動打 tag、執行 `release.yml` 並送上 Microsoft Store。原本把 3.24、3.25 當成「候選版」的排法不成立——每個 PR 一合併就上線，等於 4.0 在驗收之前分幾次悄悄切換。

**關鍵事實**（2026-11-29 實測）：

- Store 的主套件目前不含 `Clickra.Desktop.exe`（16.8 MB）。右鍵接手的程式都在 `Clickra.Desktop.exe` 裡，所以它合併到 `main` 對 Store 使用者沒有任何變化；啟動器找不到 `Clickra.Desktop.exe` 時照舊走 `Clickra.exe`。
- 套件加入新介面、同時保留 `Clickra.exe`：52.2 MB，超過 50 MB 上限。加入新介面並拿掉 `Clickra.exe` 與 Fluent：約 39.9 MB，不需要裁剪。
- 套件清單的進入點是 `ClickraLauncher.exe`，沒有註冊命令列別名，拿掉套件裡的 `Clickra.exe` 不影響其他進入點。

**已完成並已上 Store**：#255（3.22.10）、#256（3.22.11）、#257 錯誤日誌與停止用詞（3.23.0）、#258 不關使用者的 PowerPoint（3.23.1）。

**剩下的順序**：

| 順序 | 分支 | 內容 | 合併到 `main` 後 Store 使用者的變化 |
| :--- | :--- | :--- | :--- |
| A | `feat/context-menu-desktop` | 新介面接手右鍵執行（[context_menu_desktop_plan.md](context_menu_desktop_plan.md)）。啟動器必須保留「找不到 `Clickra.Desktop.exe` 就走 `Clickra.exe`」並有測試 | 沒有（新介面還沒打包） |
| **B = 4.0.0.0** | `feat/package-desktop` | 套件加入 `Clickra.Desktop.exe` 與原生 DLL；套件**不再包含** `Clickra.exe` 與 Fluent 選用套件（只改打包腳本與 `release.yml`，不刪原始碼）；啟動器一律開新介面；`build_store.ps1` 超過 50 MB 就失敗；版號 4.0.0.0、CHANGELOG、商店說明與截圖 | 主畫面與右鍵執行一次換成新介面 |
| C | `refactor/remove-legacy-ui` | 4.0 上線後：從原始碼刪除 `Clickra.Fluent`、`Clickra.CLI/Dashboard`、`Clickra.CLI/Progress` 與只屬於它們的語系鍵、設定鍵、測試、CI 步驟（總計畫清單 8 的五道檢查） | 沒有（純整理） |

**驗收在 B 合併之前做**：用 `feat/package-desktop` 分支打出來的套件安裝後，照第 5 節清單跑一輪；問題修進該分支（或先進 `main`，再同步進來）。全部通過才合併 B，合併就是 4.0 上線，之後沒有舊介面可退。

**B 合併之前不得進 `main` 的東西**：任何會讓套件加入 `Clickra.Desktop.exe`、或讓啟動器預設開新介面的變更。

3.x 的修正（像 PowerPoint 那次）照舊直接進 `main` 並自動上 Store，再同步進 B 的分支。

## 1. 為什麼要改

原本的上線前清單有 14 項，從 11-14 到現在完成了多語系、密碼解鎖、列印預覽三大項，但清單仍在變長（這週又多了同時處理、錯誤日誌）。照原順序，4.0 至少還要 6 到 8 個 PR 加一輪完整驗收，預估要到明年 1 月。每多拖一週，新介面就多一週只有 `--desktop` 的人看得到，回報的問題也只能等。

## 2. 清單逐項重新判斷

| # | 項目 | 現況 | 4.0 怎麼處理 |
| :--- | :--- | :--- | :--- |
| 1 | 多語系 | 介面 PR #245、Core 訊息 PR #246 已合併；英文、日文已審（11-25） | **完成**，760 寬度的截斷檢查併入驗收 |
| 2 | 實機驗收 | 未做 | **必做**，第 5 節，一輪做完 |
| 3 | 有密碼的 PDF 當場解鎖 | PR #254 已合併（3.22.9） | **完成** |
| 4 | 右鍵執行的精簡視窗 | 未做；畫面已在畫布「右鍵執行」一列定案 | **必做**（使用者 2026-11-28 決定）：4.0 的右鍵執行與進度視窗就由新介面接手，做法見第 3.2 節 |
| 5 | 設定沿用 | 新舊介面讀同一份 Core 設定、歷史、任務紀錄 | **只驗收**，不另開 PR；有問題再修 |
| 6 | 發佈流程 | 未做 | **必做**前兩項（啟動器預設開新介面、正式套件包含 `Clickra.Desktop`）；macOS／Linux 照原計畫在 4.0 之後 |
| 7 | 體積 | `Clickra.Desktop.exe` 約 64 MB（11-18）；MSIX 下載大小推算約 50 MB | **必做**：4.0 的 MSIX 下載大小上限 50 MB（使用者 2026-11-28 決定），做法見第 3.1 節 |
| 8 | 舊介面退場 | 已盤點 | **4.0 就移除 Fluent 與經典儀表板，不留備援**（2026-11-28）。新介面接手右鍵執行後，3.x 右鍵進度視窗與套件裡的 `Clickra.exe` 也在 4.0 一起移除 |
| 9 | ViewModel 測試 | Core 測試完整，ViewModel 幾乎沒有 | **移到 4.1**；4.0 靠 Core 測試加實機驗收 |
| 10 | 商店素材 | 未做 | **必做**，驗收時順便截圖 |
| 11 | 文件 | 部分 | **必做**，跟發佈 PR 一起 |
| 12 | 共用頁面預覽元件 | 分割與列印已共用放大預覽 | **視為完成**；合併要用時再抽縮圖 |
| 13 | 列印預覽與選項 | PR #249～#251 已合併 | **完成** |
| 14 | 合併的縮圖與預覽 | 未做 | **移到 4.1**（3.x 也沒有） |

原排程中不在清單、但排在 4.0 前的兩項：

- **Office 改走 COM**（[office_com_direct_plan.md](office_com_direct_plan.md)）：防毒軟體攔 PowerShell 是現有問題，3.x 一樣有，和新介面無關。**4.0.1 第一個做**。
- **功能圖示辨識度**（[feature_icon_recognition_plan.md](feature_icon_recognition_plan.md)）：**移到 4.1**。

本週新發現的三件：

| 項目 | 4.0 怎麼處理 | 理由 |
| :--- | :--- | :--- |
| 「查看日誌」打開空資料夾、「再轉一次」按鈕重複 | **必做**（小） | 按了沒用的按鈕會讓人以為壞了 |
| PowerPoint、LibreOffice 同時轉檔互相關掉 | **必做**（小） | 現有 bug：兩批右鍵 PPT 同時轉，一批會失敗 |
| 錯誤日誌（[error_log_plan.md](error_log_plan.md)） | **必做** | 4.0 切換預設介面後一定會有回報，沒有日誌就查不出原因 |
| 主視窗處理中不能開始另一件（排隊、插隊、依引擎同時跑） | **移到 4.1，排第一** | 3.x 的 Fluent 主視窗也一次只做一件，4.0 沒有退步；畫面設計還沒定，硬塞進 4.0 會再拖兩週。4.0 先確認處理中畫面不會「沒有回應」 |

## 3. 4.0 只剩這幾個 PR

| 順序 | 分支 | 內容 | 版本（預估） | 預計 |
| :--- | :--- | :--- | :--- | :--- |
| 1 ✓ | `fix/desktop-view-log-and-rerun`（PR #255，11-28 合併） | 「查看日誌」選取 `history.log`；結果頁只留一個「再轉一次」；補壓縮、翻譯、列印的解鎖測試 | 3.22.10 | 11-29 |
| 2 ✓ | `fix/office-engine-lock`（PR #256，11-28 合併） | PowerPoint 與 LibreOffice 各一個跨行程的具名 mutex，每個檔案轉之前取得、轉完釋放；等待時進度寫「等 PowerPoint 空出來…」；Word、Excel 不鎖（各自開新行程） | 3.22.11 | 11-30 |
| 3 | `feat/error-log` | 依 [error_log_plan.md](error_log_plan.md)；「查看日誌」改指向 `logs` | 3.23 | 12-03 |
| 3b | `fix/powerpoint-user-instance` | 轉檔時不關、不改使用者開著的 PowerPoint；逾時只結束 Clickra 啟動的 Office 行程；逾時留下看不到的簡報時寫一筆日誌（[powerpoint_user_instance_plan.md](powerpoint_user_instance_plan.md)）。排在錯誤日誌之後（使用者 2026-11-28 決定） | 3.23.x | 12-04 |
| 4 | `feat/context-menu-desktop` | 新介面接手右鍵執行：每個右鍵工作一個行程與精簡視窗、安靜模式（第 3.2 節） | 3.24 | 12-09 |
| 5 | `release/desktop-default` | 啟動器與右鍵選單一律走新介面；`release.yml`、`build_store.ps1` 把 `Clickra.Desktop` 打包進 MSIX；README、ROADMAP、規格狀態 | 3.25 | 12-12 |
| 6 | `refactor/remove-legacy-ui` | 移除 `src/Clickra.Fluent` 與選用套件、`Clickra.CLI/Dashboard`、`Clickra.CLI/Progress`，MSIX 不再包含 `Clickra.exe`；只屬於它們的語系鍵（約 334 個）、設定鍵、測試、封裝與 CI 步驟一併移除（依總計畫清單 8 的五道檢查）；CHANGELOG 公告 | 3.26 | 12-15 |
| 7 | `chore/package-size` | 量 MSIX 下載大小，超過 45 MB 才依第 3.1 節裁剪；`build_store.ps1` 加上超過 50 MB 就失敗的檢查 | 3.26.x（候選版） | 12-17 |
| 8 | 驗收修正 | 第 5 節驗收發現的問題，每個問題一個小 PR | 3.26.x | 12-18～12-22 |
| 9 | `chore(msix)` | 升到 4.0.0.0、商店說明與截圖 | **4.0.0.0** | 12-23～12-26 |

第 2 項的 mutex 也是 4.1「依引擎同時跑」的基礎，不會白做。

### 3.1 體積：MSIX 下載大小 50 MB 以下

量的是 `build_store.ps1` 產出的主套件 `.msix` 檔案大小（使用者下載的大小）。

現況推算（11-15 盤點加 11-18 的 64 MB，未重新量）：安裝後約 113 MB，壓縮後約 50 MB。組成：`Clickra.Desktop.exe` 64 MB、Skia 等繪圖元件 15 MB、`Clickra.exe` 25.5 MB、`ClickraShell.dll` 6.4 MB、啟動器等 2.4 MB。第 6 個 PR 拿掉 `Clickra.exe` 後，推算安裝後約 88 MB、下載約 39 MB，應該不用裁剪就達標。

> **2026-11-29 實測**：於 `main`（`464c8aed`）量測 `Clickra_Main.msix`（`16.83 MB`，其中 `Clickra.exe` 壓縮後 `12.25 MB`）與 `Clickra.msix`（`52.23 MB`，同時含 `Clickra.Desktop.exe` 壓縮後 `27.80 MB` 及 `libSkiaSharp` / `av_libglesv2` / `libHarfBuzzSharp` 壓縮後 `7.54 MB`）。推算移除 `Clickra.exe` 與 Fluent 後，主套件 `.msix` 約 **`39.9 MB`**（`4.58 + 35.34` MB），已低於 45 MB 目標與 50 MB 上限，**4.0 不需裁剪**。`.mstat` 量測另顯示可留到 **4.1** 的主要項目：`System.Linq` `9.3 MB`、`ResourceData` `11.5 MB`、`Avalonia.FreeDesktop.AtSpi` / `Tmds.DBus.Protocol` `0.65 MB`（連同 `PdfPig`、`Inter` 字型與 runtime 開關均移至 4.1）。

目標留餘裕：做到 **45 MB 以下**就停，檢查的門檻設 50 MB。

1. **先量**：第 6 個 PR 合併後打一次 MSIX，記下實際大小。已經在 45 MB 以下就只加檢查，下面 2～5 留到 4.1。超過才繼續，並用 `IlcGenerateMstatFile` 加 sizoscope 列出 `Clickra.Desktop.exe` 各組件占多少，結果貼在 PR 說明。
2. **PdfPig 不再整包保留**（估計最大的一塊）：csproj 現在用 6 個 `TrimmerRootAssembly` 把 PdfPig 全部留下。改成只保留實際用反射取得的型別（`TrimmerRootDescriptor`），其餘交給裁剪。11-15 介面殼還沒接 Core 時主程式是 39 MB，接上後多了 25 MB，多半在這裡。
3. **拿掉 Inter 字型**（約省 1.2 MB）：移除 `Avalonia.Fonts.Inter` 與 `.WithInterFont()`，西文改用系統的 Segoe UI。
4. **字型子集**（未壓縮約省 3 MB）：兩個 Noto Sans TC 各 2.2 MB，改成只含五種語系檔用到的字加常用字表；語系檔出現子集沒有的字時測試要失敗。
5. **執行階段開關**：`UseSystemResourceKeys`、`EventSourceSupport=false`、`DebuggerSupport=false`、`IlcFoldIdenticalMethodBodies`。
6. **不動的**：堆疊資訊（`IlcGenerateStackTraceData`）保留，錯誤日誌要靠它；`InvariantGlobalization` 不開，日期與數字格式需要文化資料。

依序做，每做一步量一次，到 45 MB 以下就停。全部做完還超過 50 MB 時，回報量到的數字與剩下最大的幾塊，由使用者決定，不自行動到功能。

每一步之後都要重跑：PDF 分割、壓縮、列印預覽、翻譯、Markdown → PDF（PdfPig 與字型最容易因裁剪而在執行時才出錯），並確認發佈沒有新的裁剪警告。

### 3.2 新介面接手右鍵執行

細部見 [context_menu_desktop_plan.md](context_menu_desktop_plan.md)。重點：

- **沿用 3.x 的運作方式，換上新的畫面**：每按一次右鍵啟動一個新介面的行程，只顯示精簡視窗，做完就結束；不做單一行程與佇列（2026-11-28 改回，取代 4.5 在 11-15 的決定）。這樣保留 3.x 本來就有的同時處理與互不拖累，也省掉行程交接。
- 不用先選選項的動作用精簡視窗；列印、分割、批次重新命名、Markdown 由精簡視窗放大顯示選項，按下開始後原地縮回 440×200 顯示進度。
- 需要密碼時在精簡視窗直接輸入。
- 安靜模式行為和 3.x 相同。
- 第一個 commit 先量啟動時間與記憶體（右鍵到視窗出現 0.5 秒以下、閒置 60 MB 以下），通過才繼續。
- `Clickra.CLI` 專案保留給 `dotnet tool` 與免安裝 ZIP 的純命令列用途，不再放進 MSIX，也不再含任何視窗。

## 4. 4.0 之後的待辦順序

> 2026-12-05 修訂：這一節原本把工作分配到「4.0.1」與「4.1」。那和發行流程不相容——改到程式碼的 PR 必須在同一個 PR 內升版號，合併就是上架，所以版本號只能在開 PR 時依「這次改了什麼」決定（[release_guideline.md](../development/release/release_guideline.md) 第 1、2 節），並經使用者同意，不能預先分配。本文件其他地方寫的「移到 4.1」一律讀作「移到 4.0 之後」。

依序（只排順序，不寫版本號）：

1. 主視窗排隊與插隊（[main_window_queue_plan.md](main_window_queue_plan.md)）：**已實作，使用者同意升第三碼，以 4.0.1.0 發行**（它讓原本會做的事不再把人卡住，沒有讓 Clickra 多會做一件事）。
2. Office 改走 COM（[office_com_direct_plan.md](office_com_direct_plan.md)）。
3. 刪除舊介面原始碼（`refactor/remove-legacy-ui`）；等 4.0 正式版穩定後再做。
4. 體積再裁剪（第 3.1 節的 2～5）、分割與列印精簡視窗的記憶體。
5. 合併的縮圖與預覽（原清單 14）、功能圖示（原排程第 7 步）、ViewModel 測試（原清單 9）。

## 5. 4.0 驗收（一輪，12-18 起）

在 Lab702 這台 Windows 上，用第 7 個 PR 合併後打出的 MSIX 安裝後驗收。每一項截圖，問題記在對照表新分頁「驗收」。

**基本**

- 從 3.22 升級安裝：設定、歷史、待繼續任務、右鍵選單勾選都還在；第一次開啟直接進新介面。
- 五種語言各看一次目錄、列印、設定頁，760 × 600 最小視窗下沒有被截斷的字。
- 深色、淺色；125%、150% 縮放。
- 開始功能表、右鍵選單的「開啟 Clickra」、命令列不帶參數，都開新介面；MSIX 檔案在 50 MB 以下。

**每個動作各跑一次**（各用 2～3 個檔案）

- Word、Excel、PPT → PDF（Office 與 LibreOffice 各一次）；Markdown → PDF、Word。
- 壓縮、合併、分割（三種方式加放大預覽）、PDF → 圖片、翻譯（Google 與自訂 AI 服務）、解密。
- 列印（實際送印前先跟使用者確認）：人事費 PDF（自動、每張 1 頁）；twelve_pages（每張 4 頁、Z 字、長邊雙面）；三個檔案的多檔預覽。
- 圖片：轉 PDF、合成一份、拼長圖、壓縮、轉格式；批次重新命名。

**密碼**（`tmp/enc/` 測試檔）

- 壓縮 3 個、中間一個有開啟密碼：輸入密碼、略過、密碼輸錯、全部停止各一次；同密碼的兩個檔案只問一次。
- 只有使用限制的 PDF：每個動作都不問密碼；有使用限制的表單 PDF 列印一次，看欄位內容是否還在。
- 右鍵壓縮含有密碼的一批：在精簡視窗輸入密碼後完成；按略過則摘要寫略過。

**右鍵執行**

- 主視窗沒開時右鍵壓縮：只出現精簡視窗；全部成功、有檔案沒成功、沒有 Office 轉檔工具各看一次。
- 連續對三批檔案按右鍵：三個精簡視窗錯開、同時進行。
- 主視窗處理中時按右鍵：另開精簡視窗同時進行，主視窗不受影響。
- 安靜模式：不出現視窗，完成時有通知。
- 右鍵列印、分割：精簡視窗放大顯示選項，按下開始後原地縮小。
- 右鍵到精簡視窗出現的時間，和 3.22 各量 5 次。
- 工作管理員裡沒有 `Clickra.exe`，安裝資料夾裡也沒有。

**處理中與歷史**

- 處理中切到歷史頁、設定頁再切回來，畫面有反應、進度繼續走；做完這個檔案後暫停、從歷史繼續；處理中關閉視窗（在背景繼續、停止）。
- 兩批 PPT 同時從右鍵轉 PDF：都成功，後一批顯示等待。

**日誌**

- 讓一個 Word 檔轉失敗：「查看日誌」選取今天的日誌，裡面有結束碼，沒有完整路徑與密碼。

## 6. 已確認的決定（2026-11-28）

1. 主視窗自己的排隊、插隊、同時跑移到 4.1，排第一。
2. 不保留舊介面備援：4.0 移除 Fluent、經典儀表板、3.x 右鍵進度視窗與套件裡的 `Clickra.exe`，右鍵執行由新介面接手。
3. 體積上限：MSIX 下載大小 50 MB。
4. 問題回報郵件說明：「請把已經幫你選好的日誌檔拖到這封信裡。日誌只記錄檔名和錯誤原因，不含檔案內容與密碼。」
