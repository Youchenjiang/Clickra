# Office → PDF 與完成通知：由 Clickra 直接處理（不再經過 PowerShell）

| 欄位 | 內容 |
| :--- | :--- |
| **文件狀態** | 已實作（`refactor/office-com-direct`，2026-12-29），於 4.2.3.0 發布；使用者已確認真正的 Office 轉檔正常，通知待實機驗收（第 5 節） |
| **里程碑** | `[F3-6]` Office Engine Abstraction & Integration Tests |
| **影響範圍** | `Clickra.Core`：`Modules/Doc/Shared/Infrastructure`；`Clickra.Desktop`：安靜模式的完成通知 |
| **起草日期** | 2026-11-15 |
| **相關文件** | [libreoffice_engine_plan.md](libreoffice_engine_plan.md)（沒有 Microsoft Office 時的備援引擎） |

## 1. 為什麼要改

用 Microsoft Office 轉 PDF 時，`PowerShellHelper.RunOfficeInteropScript()` 會在背景啟動：

```
powershell.exe -NoProfile -ExecutionPolicy Bypass -EncodedCommand <Base64 腳本>
```

「看不見的 PowerShell ＋ 略過執行原則 ＋ 編碼過的腳本」正是惡意程式常見的手法。2026-11-15 實測：使用者電腦上的防護軟體跳出「發現程式試圖操作：利用 PowerShell 執行可疑腳本」，發起程式為 `Clickra.Desktop.exe`。

- 上架 Store 或加上程式碼簽章**無法解決**：簽章只影響 SmartScreen 的信任度，這類防護軟體是看行為。
- 3.x 用同一套 Core，轉 Office 文件時同樣會觸發。
- 每次轉檔還要多花 1–2 秒啟動 PowerShell。
- 右鍵安靜模式的完成通知也用同樣的方式啟動 PowerShell（`-ExecutionPolicy Bypass -Command`）。起草時漏列，2026-12-29 使用者決定一起改；只改 Office 的話，警告仍可能因為通知出現。

## 2. 做法

由 Clickra 直接透過 COM 控制 Word／Excel／PowerPoint，步驟和現在的腳本一模一樣，只是拿掉 PowerShell 這一層。

### 2.1 各程式的呼叫步驟（沿用現有腳本）

| 程式 | 步驟 |
| :--- | :--- |
| Word | `Word.Application` → `DisplayAlerts = 0` → `Documents.Open(檔案, false, true)` → `ExportAsFixedFormat(輸出, 17)`（17 = PDF）→ `Close(false)` → `Quit()` |
| PowerPoint | `PowerPoint.Application` → `Presentations.Open(檔案, true, false, false)`（唯讀、不開視窗）→ `SaveAs(輸出, 32)`（32 = PDF）→ `Close()` → `Quit()` |
| Excel | `Excel.Application` → `DisplayAlerts = false` → `Workbooks.Open(檔案)` → `ExportAsFixedFormat(0, 輸出)`（0 = PDF）→ `Close(false)` → `Quit()` |

Word 與 Excel 開檔時多給一個密碼參數（`-`）。沒有密碼的檔案會忽略它；有密碼的檔案會立刻回報密碼錯誤，不會在看不見的對話框等到兩分鐘逾時。PowerPoint 的 `Open` 沒有密碼參數，有密碼的簡報仍靠逾時處理。

### 2.2 NativeAOT 相容的 COM 呼叫

`dynamic`、`Type.GetTypeFromProgID` ＋ `InvokeMember`、Office PIA（`Microsoft.Office.Interop.*`）都依賴執行時反射，**NativeAOT 不能用**。改用原始碼產生式 COM，編譯時就產生封送程式碼：

| 檔案 | 負責什麼 |
| :--- | :--- |
| `ComDispatchInterop.cs` | `[GeneratedComInterface]` 的 `IDispatch`、`DISPPARAMS`／`EXCEPINFO`，以及用 `CLSIDFromProgID`、`CoCreateInstance`（`CLSCTX_LOCAL_SERVER`）啟動程式 |
| `DispatchVariant.cs` | `VARIANT`：文字、整數、是／否、物件、省略的參數。.NET 8 沒有現成的 `ComVariant`（.NET 9 才有），所以自己定義 |
| `AutomationObject.cs` | 讀寫屬性、呼叫方法、釋放參考；Office 忙碌而拒絕呼叫時每 0.25 秒重試，最多 20 秒；失敗時保留成員名稱、錯誤碼與說明 |
| `OfficeDocumentExport.cs` | 三個程式各自的步驟，以及 PowerPoint 是否由 Clickra 啟動的判斷 |
| `OfficeExportRunner.cs` | 專用 STA 執行緒、進度、取消、逾時、刪除沒寫完的 PDF |
| `OfficeProcesses.cs` | 列出行程、確認是 Clickra 啟動的那一個才結束 |
| `OfficeInteropFailure.cs` | 錯誤碼對應到給使用者看的訊息 |

類別名稱用 `AutomationObject` 而不是起草時的 `ComObject`，因為 .NET 的 `System.Runtime.InteropServices.Marshalling` 已有同名類別。呼叫時的語言固定為英文（`0x0409`），和 PowerShell 的做法相同；Excel 遇到沒有安裝的語言會拒絕呼叫。

### 2.3 原本靠 PowerShell 程序擋掉、現在自己處理的事

| 事項 | 做法 |
| :--- | :--- |
| STA 執行緒 | 每次轉換開一條專用 STA 執行緒，結果回報給呼叫端 |
| 找出 Clickra 啟動的行程 | 啟動前後各列一次行程，只多出一個才算；Word、Excel 啟動時持有 `ClickraOfficeStart_*` 鎖，同時進行的工作不會互相混淆。多出不只一個時視為不確定，不結束任何行程 |
| 取消與逾時（2 分鐘） | 只結束 Clickra 啟動的那個行程，並核對程式名稱與啟動時間。改之前按取消只會結束 PowerShell，Word 或 Excel 會留在背景 |
| 使用者開著的 PowerPoint | 規則同 [powerpoint_user_instance_plan.md](powerpoint_user_instance_plan.md)：不關、不改設定、不結束。轉檔用檔案的副本，PDF 先寫到暫存檔，最後才移到定位，所以放棄的工作不會事後寫出檔案 |
| Office 殘留在背景 | 每個物件用完立即釋放；`Quit` 失敗時以行程編號收尾（同樣只限 Clickra 啟動的） |
| 沒寫完的 PDF | 失敗、取消或逾時後刪除；原本就存在的檔案不動 |
| 錯誤與備援 | COM 錯誤轉成 `InvalidOperationException`，`IsRecoverableMicrosoftOfficeFailure` 的判斷不變，照常改用 LibreOffice。Excel 用同一個錯誤碼（`0x800A03EC`）表示密碼錯誤與檔案損毀，所以直接顯示 Excel 自己的說明 |

### 2.4 完成通知

`WindowsToast.cs` 直接呼叫 `Windows.UI.Notifications`。通知以安裝的 Clickra 身分送出（原本借用未註冊的名稱 `Clickra`），所以會顯示 Clickra 的名稱與圖示，並出現在 Windows 的通知設定裡。依 Microsoft 文件，沒有另外註冊 COM 啟動器的封裝應用程式，點通知時會以通知裡的參數啟動，也就是 `ClickraLauncher.exe --show-task …`。沒有安裝、直接執行資料夾裡的程式時，只會顯示文字，點了不會開啟。

送不出通知只寫入記錄檔，不影響轉檔結果。

## 3. 分支與提交

分支：`refactor/office-com-direct`。

1. `fix(core)`：引擎鎖在 macOS／Linux 等待時會出錯（同時跑兩個 LibreOffice 工作的第二個），寫測試時發現。
2. `feat(core)`、`test(core)`：COM 呼叫工具與測試。
3. `refactor(core)` × 3：Word、Excel、PowerPoint 依序改走直接呼叫。
4. `test(core)`：假的 Office，涵蓋步驟、進度、失敗、取消、逾時、引擎選擇與備援。
5. `refactor(shell)`、`test(shell)`：完成通知。
6. `refactor(core)`：移除 PowerShell 腳本、路徑與兩個沒人使用的語系字串。
7. `test(core)`：架構測試，`src/` 任何地方都不得出現 PowerShell。
8. `chore(ci)`：每個 PR 都發佈 Windows 桌面版（NativeAOT，警告視為錯誤），並提供可下載的試用版。

## 4. 自動測試涵蓋的部分

- COM 呼叫：以 C# 寫的假自動化物件經由真正的 COM 指標呼叫，檢查參數順序、型別、參考計數、錯誤與忙碌重試；Windows 上另外控制系統內建的 `Scripting.Dictionary` 與檔案總管物件。
- 三個程式的呼叫順序與參數、PowerPoint 三種「使用者正在用」的情況、使用者在轉檔途中打開 PowerPoint。
- 取消、逾時、`Quit` 失敗、啟動途中取消；真的結束一個以 Word 為名的替身程式。
- 引擎選擇：自動、只用 Microsoft Office、只用 LibreOffice、失敗後備援、沒有引擎、LibreOffice 等待重新啟動。

GitHub 的 Windows 主機沒有 Office，所以真正的轉檔只能實機驗收。

## 5. 實機驗收

- **Word、Excel、PowerPoint 轉檔（第 1～6 項）**：使用者在自己的 Windows 上試過，回報都正常（2026-12-29）；沒有逐項列出結果。
- **右鍵選單的完成通知（第 7、8 項）**：還沒確認。

不必安裝：從 PR 的檢查結果下載 `win-desktop-test-build`，解壓縮後執行 `Clickra.Desktop.exe`，可以試 1～6。第 7、8 項要安裝套件（`scripts/build_msix.ps1` → `scripts/reinstall_msix.ps1 -Launch`）。

1. 轉 Word、Excel、PowerPoint 各一份，檔名含中文與空白：PDF 內容正確，防護軟體沒有警告。
2. 工作管理員：轉完後沒有殘留的 `WINWORD.EXE`、`EXCEL.EXE`、`POWERPNT.EXE`。
3. 轉大檔案時按取消：Office 行程結束，沒有留下 PDF。
4. 開著一份沒存檔的簡報，轉另一份 PPT：原本的簡報還在，關閉時仍會問要不要儲存。
5. 開著 Word 或 Excel 的檔案，轉同一個檔案：能轉，開著的視窗不受影響。
6. 有密碼的 Word、Excel 檔案：幾秒內顯示失敗，不會等兩分鐘。
7. 右鍵選單、開啟「從右鍵選單執行時不顯示視窗」：完成後出現 Clickra 的通知，防護軟體沒有警告。
8. 點通知：Clickra 開啟並顯示那一筆工作。
