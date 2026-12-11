# PDF 壓縮技術深度評估與未來優化規劃 (PDF Compression Technical Review & Future Roadmap)

> 狀態：計畫中（[F2-9] 分階段）

本文件針對 Clickra 現有的 **Native PDFsharp + GDI+** 壓縮實作進行技術剖析，並對比 **PDF 規格書 (PDF Reference)** 及業界一流工具（如 `pdfsizeopt`、`qpdf`、`Ghostscript`）的設計，提出 Clickra 在 PDF 壓縮領域的後續深度優化方向。

---

> [!IMPORTANT]
> **2026-11-20 決定**：產品不再移除內嵌字型（`UnembedLargeFonts` 不再由任何壓縮程度或選項觸發，「小檔案」也不例外），也不提供選項。理由：PDF 在每台電腦長得一樣，正是因為字型包在檔案裡；拿掉字型會讓沒有該字型的電腦顯示不同字形甚至缺字。要讓檔案更小，改走本文件中**不影響外觀**的方法，優先序：圖可達性垃圾回收、物件壓縮流、字型子集合併、Flate 影像無損重壓；下方 2.3 的「安全字型剝離」不再實作。「精簡內容串流」維持一律開啟、不出現在介面上。

## 1. Clickra 目前實作現狀評估（2026-12-11 更新）

Clickra 現已具備跨平台（Windows WIC/GDI+ 與 macOS/Linux Skia）的原生 PDF 壓縮核心（`PdfImageStreamCodec`、`PdfDrawnImageAnalyzer`、`PdfLosslessStreamOptimizer`）：
1. **直接解碼與精準 CTM 降樣式**：直接讀取 PDF 圖片資料流（8-bit 灰階與 RGB，支援 `/FlateDecode`、`/DCTDecode` JPEG 與未壓縮串流），並由內容串流 CTM（含巢狀 Form XObject）計算實際繪製 DPI（`1.25×` 緩衝、單邊最多縮 `4×`、短邊不低於 `128 px`）。
2. **圖形／截圖與照片分流**：RGB `<= 256` 色、灰階 `<= 32` 階或前 16 色涵蓋 `>= 70%` 畫面者判定為圖形／截圖，維持無損 Flate（`small`/`balanced` 依 DPI 縮小、`high` 不縮小）；照片與掃描頁走有損 JPEG（含單通道 `/DeviceGray` JPEG 與 `/SMask` 同步無損縮放），並以圖片區域 `PSNR >= 30 dB` 且 `SSIM >= 0.985` 把關畫質、JPEG 重存最低節省 `10%`。
3. **無損串流重壓與去重**：對所有 Flate 資料流（含 `/SMask` 與既有 `/DecodeParms` `/Predictor` 串流）以 `.NET ZLibStream` 最高等級無損重壓，修正舊版 PDFsharp `FlateDecode.Encode` 產出截斷 zlib 串流導致 `/SMask` 損毀的問題；並以內容＋字典鍵雜湊合併重複圖片／`/SMask`／內嵌字型，輸出未變小時直接原樣輸出（未加密來源）。
4. **後續主要缺口**：結構可達性垃圾回收（DFS GC）、物件壓縮流（`ObjStm` / `XRef`）、1-bit JBIG2／Zopfli 與字型子集合併仍待下方第一～三階段實作；CMYK／Indexed／JPEG2000／特別色目前依安全原則保持原樣。

> [!NOTE]
> 這些技術在處理「包含大量大圖的掃描檔或簡報」時效果顯著，且 AOT 啟動速度在 10 毫秒內，非常適合右鍵選單的一鍵即完成。然而，相較於 Adobe Acrobat 的「最佳化 PDF」或 Ghostscript，我們在 **PDF 規格支援度** 與 **深度無損精簡** 上仍有很大的升級空間。

---

## 2. 深度優化方向規劃 (Technical Roadmap)

以下依據技術難度、壓縮收益以及對 PDF 相容性的影響，將未來的優化方向分為三個階段：

```text
  [現有 Clickra C#/GDI+ 壓縮]
               │
               ▼
[第一階段: 結構與垃圾回收 (低難度/高收益)]
               │
               ▼
[第二階段: 進階圖片編碼 (中難度/中收益)]
               │
               ▼
[第三階段: 字型子集重建 (高難度/高風險)]
```

---

### 2.1 第一階段：結構精簡與流壓縮 (Object & Stream Level Optimization)

這是技術難度最低，但對**電子書與公文類 PDF** 體積縮減最為顯著的優化手段。

#### 1. 物件壓縮流 (Object Streams) 與 交叉引用流 (Cross-Reference Streams) [PDF 1.5+]
* **原理**：在傳統 PDF 1.4 中，每個 PDF 物件（如 Dictionary、Array）都是純文字，且在 `xref` 交叉引用表中佔用一個固定 20-byte 的行。而在 PDF 1.5 中，引入了物件流 (`ObjStm`)，允許將多個非 Stream 物件（例如字型字典、頁面配置物件）封裝至一個單一的 Stream 中，再以 `/FlateDecode`（ZIP 壓縮）進行整體壓縮。
* **做法**：重寫輸出儲存模組，將零散的物件合併至 `Object Streams` 中，並改用二進位 `Cross-Reference Streams` 替代純文字 `xref` 表。
* **預期收益**：**結構性開銷減少 10% ~ 20%**，特別是物件極多（如 CAD 轉出的 PDF）的檔案。

#### 2. 圖可達性垃圾回收 (Unreachable Objects Garbage Collection)
* **原理**：許多 PDF 經過軟體多次編輯、編輯器不當存檔後，內部存在大量沒有被任何頁面或 Catalog 引用到的「孤立對象」（如已被刪除的舊圖、舊字型、舊頁面殘留）。
* **做法**：實現一個從 Catalog（根節點）開始的 **深度優先搜尋 (DFS)** 可達性演算法。遍歷整棵物件樹，將所有未標記為可達的物件徹底從文件結構中移除。
* **預期收益**：對於經過頻繁修改的 PDF，**可減少 5% ~ 50% 不等的冗餘體積**。

---

### 2.2 第二階段：進階影像編碼與無損重壓 (Advanced Image Encoding)

影像通常佔據 PDF 70% 以上的體積。除了現有的 JPEG 重壓縮外，我們需要針對不同類型的影像套用最合適的編碼。

| 影像類型 | 最佳編碼 | Clickra 目前做法 | 未來優化做法 |
| :--- | :--- | :--- | :--- |
| **黑白掃描文字** | `/JBIG2Decode` | 轉換為 RGB JPEG (極大且模糊) | 套用 JBIG2 編碼 (體積縮減為 1/10) |
| **PNG/螢幕截圖** | `/FlateDecode` + Zopfli / 7-Zip | 轉換為 JPEG (邊緣產生雜訊) | 採用強力預測器無損重壓縮 |
| **高品質相片** | `/JPXDecode` (JPEG 2000) | 轉換為 `/DCTDecode` (JPEG) | 轉換為 JPEG 2000，消除網格雜訊 |

#### 1. JBIG2 雙值影像壓縮 (JBIG2 Bi-level Compression)
* **原理**：專門為 1-bit 黑白掃描文件設計的壓縮法。JBIG2 會分析頁面上出現的字形，將相同的字形（例如所有的英文字母 'e'）對齊並共用同一個點陣圖，只需儲存字形庫與座標，因此壓縮率極為驚人。
* **做法**：引進開源的 JBIG2 編碼核心（例如 `jbig2enc` 封裝，或基於 C# 的二進位壓縮實作），將 1-bit 的點陣圖轉換為 JBIG2 流。
* **預期收益**：**黑白掃描文檔體積縮減 80% 以上**，且文字邊緣依舊銳利，無 JPEG 雜訊。

#### 2. Flate 影像的 Zopfli / 7-zip 級別無損重壓縮
* **原理**：PDF 內的 PNG 圖片採用 `/FlateDecode`。預設的 Zip 壓縮演算法為了速度，壓縮率並非極限。
* **做法**：使用 **Zopfli 壓縮演算法**（Google 開源的超高壓縮率 Deflate 實作）或 7-Zip 的 Deflate 演算法，在背景對這些流進行重複壓縮。雖然計算耗時較長，但因 100% 無損，非常適合高品質要求的壓縮。
* **預期收益**：**無損影像體積縮減 10% ~ 30%**。

---

### 2.3 第三階段：字型子集深度去重與重構 (Font Subset Reconstruction)

字型是 PDF 檔案中最難處理、但對非圖片型 PDF 影響最大的部分。

#### 1. 字型子集合併 (Font Subset Merging)
* **面臨問題**：Clickra 目前是比對字型檔的 SHA-256 來去重。但很多 PDF 在合併（Merge）後，每頁都嵌入了相同字型的不同「子集」（例如第一頁含有 Arial 字符集 A，第二頁含有 Arial 字符集 B）。因為子集不同，SHA-256 不同，目前的去重無法生效，導致檔案內塞了數十個同名但字元不全的 Arial 檔案。
* **做法**：解構 TrueType/OpenType 二進位字型結構，將同名且設定相同的字型子集進行「字元聯集（Union）合併」，重構出單一字型子集並更新頁面中的 `/Widths` 與 `/ToUnicode` 字典。
* **預期收益**：**大幅解決合併 PDF 後，檔案異常膨脹的問題**（可縮減數 MB 空間）。

#### 2. 安全字型剝離與標準字型替換 (Standard 14 Font Replacement)
* **面臨問題**：Clickra 現有的 `UnembedLargeFonts` 只是直接將大於 100 KB 的字型檔刪除。這會使沒有安裝該字型的系統（特別是手機端、Mac 或 Linux）打開時變為亂碼或排版破裂。
* **做法**：
  1. 檢查該字型是否能被 PDF **標準 14 字型 (Standard 14 Fonts)** 替代（如 Times, Helvetica, Courier）。
  2. 若不能，在移除嵌入時，必須在 `FontDescriptor` 字典中完整保留 `/FontName`、`/Flags`、`/FontBBox`、`/ItalicAngle`、`/Ascent`、`/Descent`、`/CapHeight`、`/StemV` 等度量屬性（Metrics）。這樣即使字型被剝離，PDF 閱讀器也能根據這些數據，在本地系統中尋找最接近的字型進行無缝縮放與替代渲染，確保排版不跑位。
* **預期收益**：移除中文字型等龐大資源時，**檔案體積減少數 MB 至數十 MB**，同時保持排版不跑位。

---

## 3. 建議 Clickra 後續最佳實作路徑

考量到開發成本與 Clickra 的「輕量、原生、極速」定位，建議採用以下漸進式實作路徑：

1. **短期 (Milestone 1 - v3.7.0)**:
   * 實作 **「圖可達性垃圾回收 (DFS GC)」**，這在現有的 PDFsharp 結構下極易開發，且對雜亂的 PDF 去重效果立竿見影。
   * 優化 `UnembedLargeFonts`，在刪除字型時強制補齊字型度量字典 (Font Metrics Descriptor)，防止跑版。

2. **中期 (Milestone 2 - v3.8.0)**:
   * 導入 **Object Streams (ObjStm)**，將文字與結構物件打包壓縮，使 Clickra 輸出的 PDF 達到 PDF 1.5 現代化標準。
   * 對 `/FlateDecode` 影像引進更進階的壓縮器，以無損方式進一步減小體積。

3. **長期 (Milestone 3 - v3.9.0/v4.0.0)**:
   * 引入 JBIG2 支援，徹底解決「黑白掃描公文檔」壓縮後模糊且檔案龐大的痛點。

---

## 4. 實測依據：演講海報 PDF 物件組成（2026-12-09）

以下為針對實務 PDF（`AI重塑資安_演講海報.pdf`，原始大小 `1,746,032` bytes / `1.67 MB`，目前壓縮後 `1,733,823` bytes / `1.65 MB`）之全物件實測組成，作為 `[F2-9]` 後續壓縮改進的量化依據：

| 類別 | 數量 | 合計大小 | 備註 |
| :--- | ---: | ---: | :--- |
| `/Image` 主圖（頁面 `/XObject`） | 59 | 約 `0.42 MB` | 其中 53 張因 `< 300,000` px 被跳過；另 **6 張為 `200.0` DPI 且 `> 300,000` px 的大圖**（`30,182`～`95,030` bytes），僅因串流小於 `100 KB` 門檻被跳過 |
| `/Image` `/SMask` 透明遮罩 | 59 | 約 `1.21 MB` | 依附於主圖的獨立 `/SMask` 串流（主圖與遮罩共 118 個 `/Image` 物件合計 `1,635,346` bytes / `1.56 MB`）；**目前壓縮邏輯完全不會單獨處理未被重取樣的 `/SMask`** |
| 內嵌字型（`/BCDEEE+Calibri-Bold`） | 1 | `65,125` bytes（`65 KB`） | — |
| 頁面內容串流 | 1 | `21,649` bytes | — |
| 其他串流與結構開銷 | 4 + 結構 | 約 `23,912` bytes | — |

**結論**：該檔 1.67 MB 中超過七成體積（約 `1.21 MB`）來自目前的壓縮流程完全沒有處理的 `/SMask` 透明遮罩，且 6 張 200 DPI 大圖因 100 KB 門檻被跳過。後續 `[F2-9]` 實作時，**無損重壓所有資料流（含 `/SMask`）應列為最優先項目**。
