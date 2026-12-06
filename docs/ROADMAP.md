# Clickra 發展規劃 (Roadmap)

**規劃週期**：2026 年 12 月起

本文件定義了 Clickra 後續的功能擴張與架構演進方向。

> **文件角色**：ROADMAP 是里程碑／產品方向追蹤，不是 live Git/PR/release/Store state 的權威來源。文中的版本、PR、日期、「目前」「最高優先級」等敘述若帶有時間背景，均視為該時間點的 planning snapshot；執行 branch、release 或 Store 操作前必須重新查目前 repository / GitHub / Store evidence 與當次 rollout governance。

> **里程碑對應**：各子項標題前的編號（如 `[F2-9] Advanced PDF Deep Compression`）即 GitHub 里程碑，命名與 GitHub 一致。

## 目前待辦順序

依目前規劃順序執行（實際版本號於開 PR 時依 [release_guideline.md](development/release/release_guideline.md) 決定）：

1. **Office 改走 COM**：Word／Excel／PowerPoint 轉 PDF 改以 NativeAOT 相容 COM 呼叫，免除 PowerShell 啟動成本與閃退風險（詳見 [office_com_direct_plan.md](specs/office_com_direct_plan.md)）。
2. **待接縫與兩個無人呼叫的檔案**：補齊受測接縫並清理或接回未使用的程式碼（詳見 [testing_status.md](development/testing_status.md)）。
3. **體積再裁剪與精簡視窗記憶體**：精簡多語系字型子集與 ILC 裁剪設定，並優化右鍵精簡視窗記憶體佔用。
4. **合併縮圖與預覽、功能圖示**：整合共用頁面縮圖與放大預覽元件，並提升 16 px 與深色背景下的功能圖示識別度（詳見 [feature_icon_recognition_plan.md](specs/feature_icon_recognition_plan.md)）。
5. **macOS 桌面版與安裝包**：於 macOS 驗證並打包 `Clickra.Desktop`（詳見 [v4_cross_platform_master_plan.md](specs/v4_cross_platform_master_plan.md#從-321-到-40-的順序-sequence-to-40)）。
6. **Linux 桌面版與安裝包**：於 Linux 驗證並打包 `Clickra.Desktop`（詳見 [v4_cross_platform_master_plan.md](specs/v4_cross_platform_master_plan.md#從-321-到-40-的順序-sequence-to-40)）。
7. **macOS／Linux 的右鍵整合**：補齊 macOS Finder Quick Actions 與 Linux 桌面檔案管理員右鍵整合（詳見 [v4_cross_platform_master_plan.md](specs/v4_cross_platform_master_plan.md#1-架構願景與核心思維-architecture-vision)）。

## 1. 視覺體驗與使用者介面 (Visuals & GUI)

- [ ] **[F1-15] v3.19.0 Core Decoupling & Module Standardization**：核心跨平台解耦與模組標準化。

    - 解耦 Windows 專屬依賴（GDI+、Imazen.WebP、Windows.Data.Pdf 轉跨平台 SkiaSharp / PDFium 方案）。

    - 規範詳見：[module_architecture_unification_manifesto.md](architecture/spec/module_architecture_unification_manifesto.md) 與 [v4_cross_platform_unification.md](specs/v4_cross_platform_unification.md)。

- [ ] **[F1-17] v4.0.0 Unified Cross-Platform Modern GUI**：統一跨平台現代 XAML 介面（Windows 桌面端已於 4.0.0.0 成為預設介面，後續補齊 macOS 與 Linux 原生整合）。

    - 規範詳見：[v4_desktop_ui_layout.md](specs/v4_desktop_ui_layout.md)、[context_menu_desktop_plan.md](specs/context_menu_desktop_plan.md)、[feature_icon_recognition_plan.md](specs/feature_icon_recognition_plan.md)、[office_com_direct_plan.md](specs/office_com_direct_plan.md)、[test_coverage_plan.md](specs/test_coverage_plan.md)、[v4_cross_platform_master_plan.md](specs/v4_cross_platform_master_plan.md)，以及已封存之 [v4_release_plan.md](specs/archive/v4_release_plan.md)。

    - 實踐自適應平台融合：macOS HIG Vibrancy、Linux 桌面主題（Adwaita/Breeze），並遵循 100% 來源檔案驅動調色盤。

    - 支援 macOS Finder Quick Actions、Linux 桌面 Actions。

## 2. 核心功能擴張 (Advanced Features)

- [ ] **[F2-9] Advanced PDF Deep Compression**：PDF 進階極限壓縮。

    - 規範詳見：[PDF 壓縮未來演進路線圖 (pdf_compression_future_roadmap.md)](specs/pdf_compression_future_roadmap.md)。

    - **階段一：結構可達性垃圾回收 (DFS GC)**：實作 Catalog 物件樹遍歷，徹底清理編輯殘留的孤立無用物件（Orphan Objects）；（2026-11-20 決定：不再剝離字型，壓縮一律保留內嵌字型，見 v3.22.0.0。）

    - **階段二：二進位物件壓縮流 (Object Streams) [PDF 1.5+]**：引入物件壓縮流 (`ObjStm`) 與交叉引用流 (Cross-Reference Streams)，將大量散落的明文 Dictionary 與 Array 物件打包進行整體 `/FlateDecode` 壓縮。

    - **階段三：影像進階編碼與 Zopfli 無損重壓縮**：針對 1-bit 黑白掃描文件引入 `/JBIG2Decode` 壓縮（可縮減至 1/10 體積且無 JPEG 雜訊）；針對無損 `/FlateDecode` 圖片使用 Zopfli 或 7-Zip Deflate 進行背景極限二次無損精簡。

    - **階段四：字型子集跨頁面合併 (Font Subset Merging)**：解析 OpenType/TrueType 子集二進位，合併同名但字元不全的字型子集，徹底解決多個 PDF 合併後字型資源重複累積、檔案體積異常膨脹的痛點。

- [ ] **[F2-10] PDF to Image**：PDF 轉圖片（頁面導出與長圖拼接）。一鍵將 PDF 頁面匯出為高品質 PNG/JPG/WEBP（階段一「多格式頁面批次匯出」已於 v3.17.0 完成）。

    - [ ] **階段二：智慧直式長圖拼接 (Stitch Mode)**：將多頁 PDF 依序垂直拼合成單張高解析度長圖，適用於手機閱讀、長條圖文與社群分享，具備單圖最大高度限制與安全分卷切分。

    - **架構原則**：採用 Windows 原生 DirectWrite/Direct2D 原生渲染與 WIC 編碼，兼顧渲染速度與 NativeAOT 無外部相依原則。

- [ ] **[F2-11] PDF to PPTX**：PDF 轉 PPTX。並存/整合三種不同定位之模式，供使用者自選或依 PDF 類型自動推薦：

    - **模式一：原樣保真 (Mode 1: Layout Preservation)**：將每頁 PDF 渲染為圖片並嵌入 PPTX。成功率高、相容性最高，且通常可避免版面跑位，但文字不可編輯；仍可能因 PDF 加密、檔案損毀、不支援字型或渲染失敗等情況而無法完成轉換（參考 `pdf2pptx`）。

    - **模式二：可編輯優先 (Mode 2: Text Reconstruction)**：解析 PDF 文字框、圖片與版面結構重建為 PPTX 各元素，支援 OCR 與字型自訂（參考 `pdf2slides`）。在此模式下，引入 `opendataloader` 的空間網格定位，精確記錄文字大小、色彩與位置以還原排版。

    - **模式三：AI 簡報修復 (Mode 3: AI Slide Repair)**：利用 Gemini AI 抹除頁面中的文字並修補背景，再藉由原始文字座標疊加可編輯文字層，使背景與文字完全分離（參考 `NBLM2PPTX`，即 *NotebookLM to PPTX* 的內部原型／概念驗證工具）。

- [ ] **[F2-12] Document De-identification & Redaction**：文件去識別化與隱私防護。

    - 借鑑 `jt-doc-tools` 的隱私防護與實體擦除設計。支援在本地透過正則表達式配合校驗碼算法（中華民國身分證、統一編號、居留證、信用卡 Luhn 碼等）與 PDF 坐標定位，自動搜尋 PDF 內的敏感資料。

    - 提供「遮蔽（Redact，以黑條塗黑並物理擦除底層字元串流）」與「遮罩（Mask，以同大小/字型大小/色彩的 * 號覆蓋重建）」雙重模式，確保敏感資料無法透過選取或複製還原。

    - 提供選用的本地/雲端 AI（Gemini / Ollama）語意檢核，補強 Regex 無法辨識的人名、職稱與特定合約代號。

    - **隱私安全設計**：敏感資料處理與主流程完全解耦，並在記憶體層級實作 Zeroing memory（安全清零），確保身分證字號等高度敏感資料在轉換完成後不留存於記憶體。

- [ ] **[F2-13] Intelligent Scanner Stitching**：智能多圖與掃描件拼合。

    - 借鑑 `jt-doc-tools` 的證件/掃描拼合算法，支援拉入多個掃描影像，自動偵測有內容的區塊（連通域 BFS 與 Y/X 軸對齊合併），進行自適應裁剪。

    - 實作「背景淨白」功能（僅針對亮度高且飽和度低之中性灰底色進行提亮與漂白，過濾折痕與掃描陰影；完整保留彩色印章、彩色照片及印刷色），並將裁剪出的正反面證件（身分證、健保卡）或數張單據發票一鍵拼合成單張 A4 頁面。

- [ ] **[F2-16] Bilingual/Dual-language Translation**：PDF 雙語對照翻譯模式。

    - 參考 `PDFMathTranslate` 的雙語對照實現，支援在輸出文件保留原文與譯文對照，提供更靈活的閱讀體驗；並擴充公式保護層（利用特殊字型如 Symbol / Cambria Math 自動辨識）。

- [ ] **[F2-17] PDF to Markdown/JSON with Hybrid Parser**：PDF 結構化數據與混合解析。

    - **雙欄/多欄排版與 XY-Cut++ 閱讀順序**：借鑑 `OpenDataLoader` 的雙欄與多欄解析算法，在本地 C# 解析中實現 XY-Cut 投影分割，確保學術論文與複雜文件在提取為 Markdown 時具備正確的閱讀順序。

    - **混合解析模式 (Hybrid Local+AI Mode)**：簡單或純文字頁面直接透過本地快速解析器（如 PDFium / PdfPig）處理，複雜表格、公式與圖表則路由至 Gemini API 等 Vision 端，實現 borderless 表格 HTML 重建與 AI 圖片描述。

    - **解耦設計**：於核心（`src/Clickra.Core`）設計 `IDocParserStrategy` 等解析策略介面（Strategy Pattern），使不同解析引擎（PDFium、AI Vision、PdfPig）能夠靈活切換與擴充。

- [ ] **[F2-27] Secure Translation API Migration**：安全翻譯 API 遷移。

    - **背景**：OWASP ZAP 掃描發現目前使用的翻譯 API（MyMemory 等）缺乏安全 headers（HSTS、X-Content-Type-Options、CSP 等），存在安全風險。

    - **目標**：將翻譯 API 遷移至更安全的替代方案，同時保留現有 API 作為 fallback。

    - **Phase 1**：實作 DeepL API Free 翻譯引擎（每月 50 萬字免費、有完整安全 headers）。

    - **Phase 2**：保留 MyMemory / OpenAI 相容介面作為 fallback 或自訂引擎。

    - **Phase 3**：在設定中讓使用者選擇翻譯引擎（DeepL / MyMemory / OpenAI 相容介面）。

    - **Phase 4**：未來版本預設使用 DeepL，其他作為備選。

    - **安全改善**：DeepL、Microsoft Translator、Google Cloud Translation 都有設定 HSTS、X-Content-Type-Options 等安全 headers。

    - **隱私改善**：官方 API 有明確的隱私政策，使用者自己的 API key 不會共用。

    - 詳見 `.github/zap/zap-false-positives.md` 的「Current API Security Limitations」章節。

- [ ] **[F2-29] Conversion-time Options & Target Selection**：把一次性轉換參數移到「執行前選擇」，而不是要求使用者先到設定頁修改全域值。

    - 圖片格式轉換先選目標格式，再開始轉換；壓縮先選壓縮模式、品質／目標大小與尺寸；PDF 等具操作參數的功能亦採相同 preflight UX。

    - 設定頁只保存「預設值」與長期偏好，當次操作可覆寫且不污染後續任務；Explorer 右鍵、`Clickra.Desktop` 與 CLI 必須維持同一套 option contract。

    - 對需要互動的命令建立共用 conversion-options model／prompt contract，避免每個 UI 各自複製一套參數與驗證邏輯。

- [ ] **[F2-30] Advanced Image Compression Modes**：擴充圖片壓縮方式，不只依固定 quality 重新編碼。

    - 支援「品質優先」、「目標檔案大小」、「最大尺寸／解析度」、「移除非必要 metadata」等可組合模式，並評估 JPEG progressive encoding、chroma subsampling 與格式專屬最佳化能力。

    - 對 JPEG/WebP/HEIC 等有損格式，明確選定壓縮等級後應忠實輸出該次重新編碼結果；若輸出未變小則回報結果與原因，不應靜默改回原始 bytes，讓「選了某個程度」卻實際沒套用。

    - 對 PNG/GIF/TIFF 等格式分開定義無損／有損策略與多影格安全規則，避免以單一「壓縮」語意涵蓋彼此不同的編碼能力。

- [ ] **[F2-22] Batch File Categorization**：批次檔案分類。支援依副檔名、日期區間或檔名關鍵字，將檔案自動分類並移入對應的資料夾。

- [ ] **[F2-23] Batch Create Empty Folders**：批量建立空資料夾。支援依指定命名規則與結構要求，一次建立多個指定結構的空資料夾。

- [ ] **[F2-24] Text Encoding & Traditional/Simplified Conversion**：文字編碼與簡繁轉換。支援 Big5/GBK/UTF-8 互轉與原生 `LCMapStringEx` 簡繁字元互轉。

- [ ] **[F2-25] Folder Right-click Direct Conversion**：資料夾右鍵直接轉換。支援直接在資料夾右鍵選單操作，一鍵將資料夾底下的所有支援檔案進行轉換（如 Word 批次轉 PDF、圖片轉 PDF 等），無須進入資料夾手動選取。

- [ ] **[F2-26] Offline Mode / Network Control**：離線模式與網路控制。

    - **需求背景**：部分使用者出於隱私或資安考量，希望在完全離線環境下使用 Clickra，不希望應用程式有任何聯網行為。

    - **功能設計**：於設定頁面新增「網路模式」選項，提供兩種模式：

        - **完全本地模式 (Local Only)**：關閉所有聯網功能，翻譯相關選項灰化並顯示提示，避免任何 HTTP 請求。

        - **允許翻譯聯網 (Online)**：維持現有行為，可使用 MyMemory / OpenAI 相容介面等翻譯 API。

    - **實作範圍**：

        - `ClickraStorage` 新增 `NetworkMode` 設定（`local` / `online`）。

        - 翻譯管線（`BaseTranslator` / `TranslationEngineFactory`）檢查設定，本地模式時跳過網路請求。

        - UI 層級：本地模式時灰掉翻譯相關選項，顯示離線提示訊息。

        - CLI 支援 `--offline` 旗標強制本地模式。

    - **關聯**：此功能與 F2-27（Secure Translation API Migration）互補，提供使用者更完整的網路控制權。

- [ ] **[F2-32] Structured Data Converters (JSON / JSONL / YAML / TOML / XML / CSV)**：純 NativeAOT 結構化資料互轉引擎。

    - **核心價值**：無需肥大第三方函式庫，純 C# 實作通用記憶體資料樹模型，達到微秒級極速互轉與零依賴 NativeAOT 發行。

    - **互轉支援矩陣**：

        - **設定檔互轉**：JSON ↔ YAML ↔ TOML ↔ XML 任意格式雙向轉換。

        - **資料表格互轉**：CSV / TSV ↔ JSON / JSONL ↔ XML。

        - **格式化與壓縮**：JSON / XML Beautify（縮排美化）與 Minify（極限壓縮），YAML 結構語法檢查。

    - **架構降維**：於 `Clickra.Core` 抽象出中立的資料節點模型（基於 `JsonNode` 或輕量標記樹），將 $O(N^2)$ 的轉換器複雜度降為 $O(N)$（每種格式只需實作 Parse 與 Format）。

- [ ] **[F2-33] Graph-based Conversion Pipeline & Multi-hop Route Planner**：圖搜尋多跳轉換管線（RoutePlanner）。

    - **核心價值**：將 Clickra 現行的「單步直連命令（1:1）」進化為「轉檔能力圖（Conversion Graph）」。藉由圖拓撲與 Dijkstra 最短路徑搜尋，自動衍生跨領域的多跳合成轉檔能力（如藉由 `Word -> PDF` 與 `PDF -> PNG` 自動合成 `Word -> PNG`；藉由 `JSON -> CSV` 與 `CSV -> Excel` 自動合成 `JSON -> Excel`）。

    - **排程與生命週期**：

        - **最短路徑與成本導向**：優先直連轉換（Cost = 1）；無直連時搜尋最少中繼跳數（最多 2~3 跳），並防止死循環路徑（Loop Detection）。

        - **原子化中繼生命週期**：所有轉換中繼檔（Intermediate Artifacts）在記憶體串流或專屬暫存區中流轉，任務成功或中斷時保證 100% 清理，零磁碟殘留。

        - **架構解耦**：單步 Command 與多步 Route 採用相同 `IConvertCommand` 邊界合約，CLI 與 UI 無感無縫調度。

- [ ] **[F2-34] Modern Image Formats & Codecs Expansion (AVIF / TIFF / BMP / ICO / SVG)**：現代與專業影像格式擴充。

    - **向量轉點陣 (SVG Rasterization)**：支援 SVG / SVGZ 轉出為高品質點陣圖（PNG / JPG / WEBP / ICO），支援自訂縮放比率與向量平滑邊緣。

    - **次世代與專業格式支援**：

        - **AVIF 編解碼**：結合 Windows 系統 WIC 或輕量原生解碼器，支援超高壓縮率 AVIF 輸入與輸出。

        - **多頁與無損 TIFF**：支援多頁 TIFF 解構為獨立圖片，或多圖合成為單一 TIFF；支援醫療與印刷級無損壓縮。

        - **BMP & 應用程式圖標 (ICO)**：一鍵生成包含多種標準尺寸（16x16, 32x32, 48x48, 64x64, 128x128, 256x256）的 Windows `.ico` 圖標包。

- [ ] **[F2-35] Archive Packaging & Extraction (ZIP / 7Z / TAR / GZ)**：輕量壓縮封裝與快速解壓模組。

    - **核心價值**：在 Windows 右鍵選單與 CLI 提供最直覺的一鍵打包與解壓，無需啟動龐大的第三方壓縮軟體。

    - **一鍵打包 (Packaging)**：右鍵選取多個檔案或資料夾，一鍵封裝為 `.zip` 或 `.7z`，支援壓縮等級配置（Store / Fast / Normal / Maximum）。

    - **一鍵解壓 (Extraction)**：支援解壓縮主流格式（`.zip`, `.7z`, `.tar`, `.gz`, `.tgz`, `.bz2`），提供「解壓至此」與「解壓至獨立資料夾（自動以檔名命名）」，並內建路徑穿越（Path Traversal / Zip Slip）安全防護。

    - **引擎選型**：ZIP/TAR/GZ 100% 採用 .NET 內建 `System.IO.Compression`（零外部依賴）；7Z 透過純 C# 輕量串流或本機工具調度。

- [ ] **[F2-36] Media Audio Extraction & Animated GIF (Lightweight Media Utilities)**：輕量多媒體工具（音訊抽取與動態圖）。

    - **核心價值**：針對非專業剪輯用戶最常遭遇的「影片抽音訊」與「影片做動態圖」場景，提供免開啟大型剪輯軟體的右鍵極速方案。

    - **影片音訊分離 (Audio Extraction)**：右鍵一鍵自常見影片（MP4, MKV, MOV, AVI, WEBM）抽取音訊軌，輸出為 MP3, WAV, M4A 或 FLAC。

    - **動態圖壓製 (Video to GIF/APNG)**：支援將短影片片段或連續圖檔轉換為動態 GIF 或 APNG，內建調色盤最佳化（PaletteGen）防止色階斷裂與雜點，支援幀率（FPS）與尺寸調節。

    - **NativeAOT 合規**：優先整合 Windows Media Foundation (MF) COM 原生 API，維持二進位體積精簡；重度轉換可選取本機 FFmpeg / 備援引擎調度。

- [ ] **[F2-38] Image & PDF Page Collage onto a Sized Canvas**：拼貼。把圖片與 PDF 頁面（可混合）排到同一張可調大小的畫布上：紙張（A4、A3、Letter，直／橫）或自訂尺寸（px、mm），格狀或自動排法（自由排之後再議），預設完整放入、可改填滿裁切，間距、邊界、背景可調，預設輸出多頁 PDF（PDF 頁面保留向量），可改成圖片；只在動作頁使用，不提供右鍵直接執行。

    - 規範詳見：[collage_layout_plan.md](specs/collage_layout_plan.md)。與 F2-13 掃描件拼合共用排版邏輯；頁面縮圖與放大預覽沿用共用預覽元件。

- [ ] **[F2-37] E-book & Universal Document Formats (EPUB / TXT / DOCX / RTF)**：電子書與通用文件擴充。

    - **EPUB 雙向互轉**：解析 EPUB 結構（ZIP + OPF + XHTML），支援將電子書轉為純文字 (TXT)、PDF 或 Word (DOCX)；支援由 Markdown / TXT 打包輸出符合標準的 EPUB 電子書。

    - **RTF 與純文字編碼**：整合 Windows RichEdit 核心，實現 RTF ↔ TXT ↔ DOCX 高速無損互轉。

## 3. 專案架構與規範 (Refactoring)

> [!IMPORTANT] 品質問題追蹤流程
> 當品質/效能問題在 PR 中被發現（靜態分析、圈複雜度過高等）但本次**不重構**時，必須立即將問題記錄到本節技術債清單並隨 PR 提交，提醒下次開分支時優先修正；修正完成後在項目旁標記日期。

- [ ] **[R1-4] Test Suite Architecture Standardization**：測試套件架構標準化（技術債）。

    - **升級測試框架**：後續規劃將自建的 `TestRunner` 升級為業界標準的單元測試框架（如 xUnit 或 NUnit），以利於在 CI 流程中整合更完整的測試報告。

- [ ] **[R1-5] Quality Gate Observations**：品質閘門觀察。

    - **NativeAOT build warnings (2026/09/01 記錄)**：`src/ClickraLauncher/Program.cs:53` 產生 CS0652（將 `int` 與超出其範圍的整數常數比較，條件無意義）；`src/ClickraShell/obj/.../ClickraShell.def` 的 `DllGetClassObject`、`DllCanUnloadNow` export 產生 LNK4104（建議標為 `PRIVATE`）。延後至 Launcher／Shell build-warning 專項處理。

    - **SonarCloud 參數過多 (2026/08/23 記錄)**：`WriteTaskFileInternal` 12 參數、`CompleteTask` 9 參數，均超過 SonarCloud 門檻 7。需引入 `TaskFileData` record 類型封裝參數，或將可選參數改為 options object。

    - **Localization 字典結構性重複 (2026/08/09、2026/08/23 記錄)**：SonarCloud 將 5 種語言字典鍵結構判為重複（含 `"Excel"` 等共同鍵值）。消除需重構成「基底字典 + 語言覆寫」的架構級改動，留待 Localization 專項重構。

    - **Documentation Coverage 基線移動觀察**：DeepSource 的覆蓋率參考值會隨變更集同步移動，單靠補文件追不上；新程式碼仍應持續補 XML 文件，閘門門檻需在後台設定合理值。

### 架構技術債（自 architecture_backlog.md 併入）

| # | 優先 | 問題 | 位置 | 建議 |
|---|---|---|---|---|
| D4 | ⚪ | `LegacyActiveRecordStore` / `ConversionTaskProgressController` 仍保留舊相容紀錄寫入 | `Core/Storage/LegacyActiveRecordStore.cs`、`Core/Application/ConversionTaskProgressController.cs` | 與 `TaskProgressController.cs` 一併於下次會升版的 `refactor/` 移除或評估保留邊界 |
| D5 | ⚪ | 多個模組的用例直接呼叫靜態 `SettingsController` 讀全域設定，而非由呼叫端傳入 | `OfficeToPdfUseCaseBase.cs`、`ImageFormatConvertUseCase.cs`、`ImgCompressUseCase.cs`、`TranslatePdfUseCase.cs`、`MarkdownConversionUseCaseBase.cs`、`CompressPdfUseCase.cs`、`DecryptPdfUseCase.cs` | 若重構請求選項傳遞時可順便改由呼叫端注入 |

## 4. 維護、診斷與離線轉檔插件 (Diagnostics & Offline Fallback)

- [ ] **[F3-4] Remote Manifest & Website Integration**：LibreOffice 遠端 manifest 與宣傳頁整合。

    - 在 Clickra 宣傳頁與 GitHub Pages 架構完成後，將 LibreOffice manifest 從純內建資料擴充為可更新的遠端 manifest，讓新版本 LibreOffice 發佈時可不必等待 Clickra 主程式更新。

    - 增加 manifest 簽章或 checksum metadata 防護，確保遠端資料來源可驗證且可回退到內建 manifest。

- [ ] **[F3-5] LibreOffice Setup Maintenance UX**：LibreOffice 安裝維護體驗強化。

    - **v3.11.0 進度**：新增既有系統 LibreOffice 納管、唯一 MSI ProductCode 與 soffice.exe 路徑綁定，以及解除安裝前的 fail-closed 身分重新驗證；32/64 位元雙安裝、路徑不符或 MSI 身分不明時維持未納管。下載續傳、代理/企業網路提示與安裝取消復原仍待後續完成。

    - 補強下載中斷續傳、代理/企業網路提示、安裝取消復原、以及 Windows Installer pending restart 場景的更細緻狀態說明。

- [ ] **[F3-6] Office Engine Abstraction & Integration Tests**：Office 轉檔引擎抽象化與整合測試。

    - 補上 Auto / Microsoft Office / LibreOffice 模式、Microsoft Office 失敗後 LibreOffice fallback、無可用引擎、pending restart 與使用者指定引擎等整合測試，避免只能靠實機手測驗證。

## 5. PDF 無障礙化與自動標籤 (PDF Accessibility & Auto-Tagging)

- [ ] **[F4-1] PDF Accessibility Audit & WTPDF Rebuild**：PDF 無障礙稽核與 WTPDF 重建。

    - 借鑑 `OpenDataLoader` 與 PDF Association 倡導之規範，對輸入 PDF 進行無障礙 Tag 稽核，判定是否已標記結構樹以供讀屏軟體正常閱讀。

    - 對無標籤的 PDF，實現 100% 本地或 AI 輔助的自動標籤化 (Auto-Tagging)，重建 Headings、List、Table 結構樹，並輸出符合 WTPDF 標準的無障礙 Tagged PDF，協助解決全球無障礙法規合規需求（如 EAA、ADA 508）。

    - **WTPDF 合規與驗證**：遵循 PDF Association 的 WTPDF 規範，並於核心增加結構驗證模組，提供初步結構合規性稽核報告。

## 6. 功能演進期程與能力覆蓋矩陣 (Roadmap Phases & Capability Coverage)

為追趕並超越同類全功能本地轉檔工具（如 Filee），Clickra 依據「**維持 NativeAOT 零依賴優勢、核心功能先行、UI 隨後承接**」的方針，分三階段系統性補齊轉檔生態：

### 實施階段規劃 (Implementation Phases)

```mermaid
flowchart TD
    subgraph Phase1["Phase 1: 高頻轉檔缺口補齊 (近期重點)"]
        F2_10["[F2-10] PDF to Image (長圖拼接)"]
        F2_32["[F2-32] 結構化資料互轉 (JSON/YAML/TOML/XML/CSV)"]
        F2_34["[F2-34] 現代影像與圖標 (SVG/AVIF/TIFF/ICO)"]
    end

    subgraph Phase2["Phase 2: 架構升級與複合管線 (中期目標)"]
        F2_33["[F2-33] Graph-based RoutePlanner (多跳圖路由)"]
        F2_35["[F2-35] 壓縮封裝與解壓 (ZIP/7Z/TAR/GZ)"]
        F2_11["[F2-11] PDF to PPTX (排版保真/文字重構)"]
    end

    subgraph Phase3["Phase 3: 多媒體與通用文件擴展 (中長期拓展)"]
        F2_36["[F2-36] 輕量影音抽取與 GIF (Media Utilities)"]
        F2_37["[F2-37] 電子書與富文字 (EPUB/RTF/TXT)"]
        F2_9["[F2-9] PDF 進階極限壓縮 (DFS GC/JBIG2)"]
    end

    Phase1 --> Phase2
    Phase2 --> Phase3
```

### 領域能力對照矩陣 (Clickra vs. 全能轉檔工具)

| 領域分類 | 格式與能力範圍 | Clickra 現況 (v4.0.2.0) | 目標里程碑 | 預期技術策略 |
| :--- | :--- | :--- | :--- | :--- |
| **PDF 核心操作** | 合併、分割、密碼移除、PDF 壓縮 | ✅ 完整支援 (v3.6.5) | `[F2-9]` 極限壓縮 | 內建 DFS GC、Object Streams、JBIG2 |
| **Office 轉 PDF** | Word / Excel / PPT → PDF | ✅ Office + LibreOffice 雙引擎 | `[F3-6]`、`office_com_direct` | NativeAOT COM 直調 + LibreOffice 備援 |
| **PDF 導出轉檔** | PDF → Image (PNG/JPG/WEBP/長圖) | 🟡 階段一已支援 | `[F2-10]` | 原生 Direct2D/WIC，免重型依賴 (v3.17.0 頁面批次匯出) |
| **PDF 簡報還原** | PDF → PPTX | ❌ 待實作 | `[F2-11]` | 原樣保真圖片嵌入 + 結構重構模式 |
| **學術論文翻譯** | PDF Math Translate (公式保護) | ✅ 獨家純 C# AOT 引擎 | `[F2-16]` 雙語對照 | MyMemory / OpenAI 相容介面 / DeepL API 安全遷移 |
| **影像格式互轉** | PNG, JPG, WEBP, GIF, HEIC | ✅ 支援互轉與無損壓縮 | `[F2-34]` 現代影像 | 補齊 SVG, AVIF, TIFF, BMP, ICO 圖標包 |
| **資料夾與檔案批次命名** | 規則引擎、流水號、正則替換、安全交換更名 | ✅ 完整支援 (v3.18.0) | `[F2-21]` 批次命名 | 兩階段交換暫存目錄、即時差異高亮 |
| **結構化資料** | JSON, YAML, TOML, XML, CSV | ❌ 尚未具備 | `[F2-32]` | 純 C# 記憶體資料樹，零外部依賴 NativeAOT |
| **多跳路由管線** | 自動圖路由 (例如 Word → PDF → PNG) | ❌ 僅 1:1 直連 | `[F2-33]` RoutePlanner | Dijkstra 最短路徑搜尋，原子化中繼生命週期 |
| **壓縮檔管理** | ZIP, 7Z, TAR, GZ 打包與解壓 | ❌ 尚未具備 | `[F2-35]` | 內建 System.IO.Compression，Zip Slip 防護 |
| **輕量多媒體** | 影片抽音訊 (MP3/WAV)、影片轉動態 GIF | ❌ 尚未具備 | `[F2-36]` | Windows Media Foundation COM 或本機調度 |
| **電子書與排版** | Markdown 轉 PDF/Word，EPUB 互轉 | ⚠️ Markdown 已支援 | `[F2-37]` EPUB | 純 C# 解析 XHTML/CSS，產出標準 EPUB/PDF |
