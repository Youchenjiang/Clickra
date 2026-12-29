# 發布文字把關，與 macOS／Linux 剩餘平台

> 狀態：已完成（PR #281，4.2.1.0 於 2026-12-29 發布；2026-12-17 使用者同意方向，三項決定見第 10 節）。
> 里程碑：[F1-17] v4.0.0 Unified Cross-Platform Modern GUI（新增階段，不另立編號）。第一部分的工具工作掛在同一個 PR，不另開分支（使用者規則：相關的工具修正併入下一個功能分支）。
> 上層計畫：[unix_feature_parity_plan.md](unix_feature_parity_plan.md)、[unix_pdf_render_plan.md](unix_pdf_render_plan.md)。
> 寫本計畫前已對照 `AGENTS.md`、`.agent/guidelines.md`、`docs/development/release/release_guideline.md`、`docs/ROADMAP.md` 開頭。
> 預計分支：`feat/unix-arch-coverage`（後綴 18 個字元、3 個單詞）。
> 版本號：`4.2.1.0`（Patch；依「4.2 之前必須完成跨平台項目」規則，本分支補齊 4.2.0.0 發布時尚未完成的跨平台架構與格式，因此留在 4.2 系列）。

本計畫分兩部分。第一部分必須先完成，因為它會成為這個分支自己的合併條件。

---

## 第一部分：發布文字把關

### 1. 發生了什麼（4.2.0.0）

4.2.0.0 的三份對外文字都停在 2026-12-12（升版當天），之後 PR #280 又進行了五天：

| 文字 | 給誰看 | 4.2.0.0 的狀況 |
| :--- | :--- | :--- |
| PR 內文 | 審查者 | 仍寫「只含 Step 0、不改變產品行為」，直到合併都沒有更新 |
| `docs/store/StoreListing_*.md` 的「What's new in this version」（5 個語系） | Store 使用者；英文版同時是 GitHub Release 說明 | 3 條，漏了之後加入的 7 項，且寫著「Windows 其餘功能維持不變」 |
| `CHANGELOG.md` 的 4.2.0.0 區段 | 倉庫歷史 | 3 條，同樣漏項，同樣寫「不受影響」 |

漏掉的項目：右鍵 PDF 轉圖片先顯示選項、圖片清晰度選項改寫、右鍵精簡視窗分割雙擊放大修正、多螢幕下精簡視窗先出現在錯誤螢幕、歷史頁缺檔名的顯示、列印份數欄位版面、PDF 壓縮進度倒退。

與事實相反的句子：「Windows 其餘功能、分割縮圖與列印預覽輸出維持不變」。Windows 右鍵 PDF 轉圖片的行為確實變了。

原因：文字在升版當天寫好，之後沒有任何檢查把「文字」與「實際改了什麼」綁在一起。審查時（包含協助審查的 Claude）也沒有回頭讀這三份文字。

### 2. 先更正的事實

規則文件與實際流程不一致，必須先改對，否則後面的檢查會對錯地方：

- `.agent/guidelines.md` 寫「release workflow 會使用合併後的 PR body 作為 GitHub Release notes」。**實際不是。** `.github/workflows/release.yml` 是從 `docs/store/StoreListing_EN.md` 的「What's new in this version」區段取文字。
- 2026-12-17 的回報曾稱來源是 `CHANGELOG.md`，同樣不正確。

所以英文的 Store 文字一份兩用：Store 的「新功能」與 GitHub Release 說明。它過期，兩邊同時錯。

### 3. 四道防線

**3.1 合併前檢查（CI 與工具都要有）**

使用者是在 GitHub 上自行合併，所以檢查必須出現在 PR 的檢查清單上。只放在 `pr_tool verify` 不夠。

適用條件：PR 相對於合併基底有動到 `src/` 或 `packaging/`。

| 編號 | 檢查 | 失敗時輸出 |
| :--- | :--- | :--- |
| N1 | `CHANGELOG.md` 當前版本區段，最後一次修改必須不早於分支上最後一個動到 `src/`／`packaging/` 的 commit | 列出在文字之後才進來的 `feat`／`fix` commit 標題 |
| N2 | 5 個 `StoreListing_*.md` 的「What's new」區段，同 N1 | 同上，並指出是哪個語系 |
| N3 | PR 內文的最後編輯時間不早於分支最後一次推送產品變更的時間 | 列出內文之後才進來的 `feat`／`fix` commit 標題 |
| N4 | 5 個語系的「What's new」條目數相同，且在同一批變更中一起更新 | 列出條目數與各自最後修改的 commit |
| N5 | 當前版本的「What's new」與 `CHANGELOG` 區段不得出現對未變更範圍的保證 | 列出命中的句子 |
| N6 | 每個語系的「What's new」不超過 Store 的字數上限 | 列出語系與字數 |

細節：
- N1、N2 以 commit 順序判斷，不以時間戳判斷，避免 rebase 或時鐘造成誤判。
- N5 的禁用語先列：`remain unchanged`、`unchanged`、`not affected`、`維持不變`、`不受影響`、`保持不變`，以及日、韓、簡中的對應寫法。說明文字只寫改了什麼。
- 檢查邏輯只寫一份，放在 `scripts/`，由 `pr_tool prepare`／`verify`、推送前檢查與 `.github/workflows/policy.yml` 共用。
- 這些檢查擋得住「忘記更新」，擋不住「隨便改一個字敷衍」。後者由 3.3 與 3.4 處理。

**3.2 工具補齊**

- `gh_guard.py`：唯讀查詢 Release（標題、說明、附件清單）。
- `pr_tool.py release-notes <tag>`：受保護地修改 Release 說明，只替換「What's Changed」區段，其餘文字與附件不動；預設只預覽，須逐次授權才執行。
- `pr_tool verify`：新程式碼重複率的門檻維持 0.0%（使用者 2026-12-17 決定，比 SonarCloud 閘門的 3% 嚴格）。把這個數值從程式內的寫死常數改為有名稱、有說明的設定，輸出時同時顯示「專案門檻 0.0%」與「SonarCloud 閘門結果」，讓人看得出是哪一道沒過。

**3.3 發布後讀回核對**

`release.yml` 建立 Release 之後新增一步：讀回 Release 說明與附件清單，與 `StoreListing_EN.md` 的來源文字、預期的附件清單比對；不一致就讓該工作失敗。4.2.0.0 是使用者自己打開頁面才發現的，這一步應該是自動的。

**3.4 規則**

寫入 `.agent/guidelines.md`（紅線摘要同步到 `AGENTS.md`）：

- 更正 Release 說明的來源（見第 2 節）。
- 版號可以早升，但三份文字的定稿是「轉為正式 PR 之前」的固定步驟；轉正式前必須重跑 3.1。
- 說明文字不得保證未變更的範圍。
- 回報「可以合併」之前，必須實際讀過 PR 內文、`CHANGELOG` 當前區段與 5 個語系的「What's new」，與該 PR 的 `feat`／`fix` commit 清單逐項對照，並在回報中寫出對照結果。

### 4. 更正 4.2.0.0 的文字

| 對象 | 做法 | 需要授權 |
| :--- | :--- | :--- |
| `CHANGELOG.md` 的 4.2.0.0 區段 | 補齊漏項、移除「不受影響」 | 否（本地文件） |
| GitHub Release v4.2.0.0 的說明 | 用 3.2 的新工具替換「What's Changed」區段 | 是，逐次 |
| Store 的「新功能」 | 不另外送審（使用者 2026-12-17 決定）。下一版的「What's new」除了該版的變更，也要涵蓋 4.2.0.0 漏寫且使用者看得到的項目 | 隨下一版上架 |

### 5. 第一部分的驗收

- 以 4.2.0.0 合併前的狀態重現：N1、N2、N3、N5 都必須失敗，並列出那 7 個漏掉的項目。
- 文字更新後全部通過。
- 純文件、純腳本的 PR 不受影響。
- 檢查本身有單元測試（`scripts/tests`）。
- 這個分支自己在開 PR 時必須通過這些檢查。

---

## 第二部分：macOS／Linux 剩餘平台

### 6. 現況（4.2.0.0）

| 項目 | 現況 |
| :--- | :--- |
| macOS | 只有 Apple Silicon（`osx-arm64`），未簽章的預覽版 |
| Linux | 只有 `linux-x64`，GNOME 實測過；Nemo／KDE／Thunar 只產生設定檔，未實機確認 |
| 圖片輸出 | PNG／JPG／WebP 可用；GIF、HEIC 在 macOS／Linux 停用 |
| 輸入 | TIFF、HEIC 輸入在 macOS／Linux 停用 |

ROADMAP「目前待辦順序」第 1 項仍寫「4.2 之前完成」，4.2.0.0 已發布，該段文字須在本分支更新為實際狀態。

### 7. 範圍與停點

每個停點都要回報並等使用者確認，才進下一階段。

**停點 0：可行性探測（不改產品）**

以下都是待查證的事項，不是已知結論：

- Intel Mac（`osx-x64`）與 ARM64 Linux（`linux-arm64`）：Avalonia NativeAOT、SkiaSharp 原生函式庫、PDFium 原生函式庫是否都有對應架構的版本；目前 CLI 採用的 Skia「不含相依」變體是否有 ARM64。
- CI 是否有可用的對應執行環境，或必須交叉編譯；交叉編譯的產物能否在 CI 上實際執行驗證。
- 每多一個架構，Release 附件數、套件體積與 CI 時間增加多少。
- GIF 輸出：是否能以不新增原生相依的方式實作。
- HEIC 輸出與 HEIC／TIFF 輸入：可用的編解碼器與各自的授權條款。授權不相容於本專案散布方式的，直接記為不做，不繞道。

回報後由使用者決定階段 1 到 3 哪些要做。

**階段 1：Intel Mac 套件**（桌面版與命令列工具；CI 探針、三平台比對、發布流程）

**階段 2：ARM64 Linux 套件**（同上）

**階段 3：GIF 輸出，以及探測結果允許的輸入格式**

> **GIF 編碼器決策**：macOS 與 Linux 共用純託管 `ManagedGifEncoder`（少色無損精確調色盤＋連續色調 15-bit Median-Cut 自適應調色盤＋LZW），確保兩平台輸出一致且無額外原生相依。Windows 維持既有 WIC GIF 編碼路徑不變。

**macOS 簽章與公證：本計畫不做**

使用者 2026-12-17 決定不申請 Apple 開發者帳號，macOS 維持未簽章預覽。README、設定頁與發布說明照實寫「未簽章預覽」與首次開啟的步驟；不新增任何簽章流程、帳號或密鑰欄位。

### 8. 無法由自動測試結案的項目

以下需要實體裝置或實際環境，CI 做不到，完成前在文件與發布說明中一律寫成「尚未實機確認」：

- 真實印表機的列印結果（macOS／Linux）。
- Finder「服務」選單與 Nemo／KDE／Thunar 右鍵選單的實際外觀與文字。
- Intel Mac、ARM64 Linux 實機啟動（若 CI 只能交叉編譯）。
- 多螢幕下精簡視窗首次顯示是否閃爍（Windows，4.2.0.0 修正後仍待使用者確認）。

### 9. 不在本計畫

- `[F2-9]` 的結構精簡、物件串流、JBIG2、字型子集（見 [pdf_compression_future_roadmap.md](pdf_compression_future_roadmap.md)）。
- Windows 是否改用 PDFium。
- Office 改走 COM（`[F3-6]`，待辦順序第 2 項）。

### 10. 使用者的決定（2026-12-17）

1. **舊的技術債另開重構分支。** ROADMAP 技術債表未結案的 D4、D5 與 PR #279 留下的 D12–D21，不併入本分支，排在本分支之後以獨立的重構分支處理。本分支須在 ROADMAP「目前待辦順序」加入這一項。
2. **重複程式碼門檻維持 0.0%。** 見 3.2。
3. **macOS 維持未簽章預覽。** 不申請 Apple 開發者帳號，見第 7 節。

### 11. 每個階段共同的要求

- 每個 commit 單獨可編譯（含 `scripts/tools`）並通過 `Clickra.Core.Tests`、`Clickra.Desktop.Tests`、`scripts/tests`；測試數量不得減少。
- 自己引入的靜態分析問題、重複程式碼與審查留言在本 PR 清完，不登記為技術債。
- 不以關閉 NuGet 稽核、停用 TLS 驗證或變更全域設定繞過網路錯誤。
- 不以「結束碼為 0 且有輸出檔」當作通過；關鍵數字註明是哪個 commit 的建置。
- 介面文字依 [ui_writing_guide.md](ui_writing_guide.md)，五個語系齊全；介面決定記入 [v4_desktop_ui_layout.md](v4_desktop_ui_layout.md) 第 10 節。
- `docs/development/testing_status.md` 與 `docs/ROADMAP.md` 隨變更同步。
