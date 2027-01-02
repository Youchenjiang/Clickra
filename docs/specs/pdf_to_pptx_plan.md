# PDF → PPTX：把頁面還原成可編輯的物件

> 狀態：已實作（2026-12-30），在 v4.3.0.0 發布。
> 里程碑：[F2-11] PDF to PPTX 的「模式二：可編輯優先」。模式一（整頁放圖片）與模式三（AI 修復）不在這裡。
> 使用者的決定（2026-12-30）：做出來的簡報要可以編輯；一般 PDF 和整頁是圖片的 PDF 一起做。
> 參考做法：使用者自己的 `tool-scripts/media/pdf-to-pptx`（Python）與它的 ADR 0002。只參考做法，沒有搬 PyMuPDF（AGPL）的程式碼。

## 1. 結果是什麼

輸入 `報告.pdf`，輸出 `報告.pptx`，一頁一張投影片。文字、圖形、線條和圖片各自是 PowerPoint 的原生物件，可以單獨選取、修改。

| PDF 裡的東西 | 投影片裡的物件 |
| :--- | :--- |
| 文字 | 文字方塊；同一段的各行放在同一個，保留字型、大小、顏色、粗斜體、字距與對齊 |
| 矩形、圓角矩形、圓 | 對應的內建圖案 |
| 其他形狀 | 任意多邊形，保留曲線 |
| 線 | 線條，保留粗細、顏色與虛線 |
| 漸層 | 線性或圓形漸層 |
| 圖片 | 圖片；被裁切的部分用 PowerPoint 的裁剪保留 |
| 沒有顯示的圖層、頁面以外的東西 | 不放進去 |

整頁是圖片的頁面（掃描、匯出成圖片的簡報）先辨識文字、把文字從圖片擦掉，再把剩下的畫面拆成色塊與圖片，最後疊上文字方塊。

## 2. 怎麼判斷一頁是不是掃描

看得見的文字一個都沒有，而且圖片蓋住頁面的 80% 以上。掃描檔常有一層看不見的辨識文字，那不算看得見的文字，所以仍會重新辨識。讀不出內容的頁面、只有傳真格式（CCITT、JBIG2）或 JPEG 2000 圖片的頁面，也走掃描的路，由系統的 PDF 繪圖引擎畫出來再處理。

## 3. 流程與程式位置

都在 `src/Clickra.Core/Modules/Pdf/ToPptx/`。

| 資料夾 | 做什麼 |
| :--- | :--- |
| `Application/` | `PdfToPptxUseCase`（命令 `pdf2pptx`）與選項 |
| `Processing/` | `PdfToPptxProcessor`（檔案、進度、提醒）、`PresentationConverter`（逐頁分派）、`PageConverter`（一般頁面） |
| `Processing/Reading/` | 用 PdfPig 依繪製順序讀出文字、路徑、圖片與裁切範圍 |
| `Processing/Geometry/` | 多邊形的交集與聯集、圖案判斷 |
| `Processing/Text/` | 把字元組成行與段落、修正字型內部的替代字碼、字型替代 |
| `Processing/Slides/` | 直接寫 PPTX（ZIP 加 XML），不使用 Office 或其他套件 |
| `Processing/Scan/` | 掃描頁：`Recognition/` 找字與認字、`Text/` 量字型大小與粗細、`Layers/` 拆色塊與圖片、`Raster/` 點陣運算 |
| `Infrastructure/` | 呼叫 ONNX Runtime、下載與保管辨識模型 |

沒有用 Python，也沒有用 OpenCV；NativeAOT 編譯沒有警告。

## 4. 文字辨識

- **引擎**：ONNX Runtime 1.23.2（MIT），NuGet 套件 `Microsoft.ML.OnnxRuntime`，只用原生程式庫，透過它的 C 介面呼叫。固定在 1.23.2，因為之後的版本不再提供 Intel Mac 的程式庫。
- **模型**：PP-OCRv6 small（PaddlePaddle，Apache-2.0），RapidOCR 3.10.1 轉好的 ONNX 檔。中、英、日文與數字都能認。

| 檔案 | 大小（bytes） | SHA-256 |
| :--- | ---: | :--- |
| `PP-OCRv6_det_small.onnx`（找字） | 9,929,594 | `090f04abcd9d9a7498bc4ebf677e4cb9bdce1fe4197ddb7e529f1ef44e1ff94f` |
| `PP-OCRv6_rec_small.onnx`（認字） | 21,234,383 | `6f327246b50388f3c176ae304bd95767ea6dc0c9ae92153ef8cbe210b3c14884` |
| 下載的套件 `rapidocr-3.10.1-py3-none-any.whl` | 27,292,350 | `2ee479ab844a802aaffb22b8dd3ae05b5a5f73094578cfdd533c16bf8431a31d` |

- **第一次用到時才下載**，放在 Clickra 資料夾的 `models/`。模型約 27 MB，隨安裝檔附上會讓商店版超過 50 MB。
- 下載位置是 PyPI，由使用者選定（2026-12-30）。程式裡只寫在 `RecognitionModelStore.DefaultPackage` 一處。
- 下載的檔案和裡面的兩個模型都核對 SHA-256；不符就不使用，也不留在電腦上。之後每次開啟再核對一次，壞掉就重新下載。
- 只下載，不上傳：文件內容留在電腦上。

沒有網路時，一般頁面照常轉換；掃描的頁面整頁保留成圖片，並在結果寫明哪幾頁、怎麼補做。引擎無法在這台電腦執行時也一樣，而且不會先下載。

## 5. 使用者看到什麼

- 主視窗：動作卡「轉成 PPTX」，選項只有頁面範圍，下面一行說明掃描頁面會先辨識文字、第一次要下載。
- 右鍵：「轉為 PPTX」，直接開始，不先問選項。
- 命令列：`clickra pdf2pptx 報告.pdf -p 1-3`。檔案的提醒印成 `[Notice]`。
- 辨識過的頁面一律提醒校對，並列出頁碼。頁碼的寫法和頁面範圍相同，可以直接貼回去重做。

## 6. 已知限制

- 印刷色（CMYK）用簡單公式換算，顏色會和專業軟體略有不同。
- 重複圖樣（tiling pattern）填成灰色；群組的透明遮罩與混合模式不處理；註解與表單欄位不放進去。
- 一般頁面裡讀不出來的圖片（JPEG 2000、傳真格式）不放進投影片，並提醒是哪幾頁。
- 有描邊的文字只留填色，看不到外框。
- 表格還原成文字、線條與色塊，不是 PowerPoint 的表格。
- 掃描頁：直排的中文留在圖片裡；歪斜或雜訊多的掃描，字型大小會有些差距；整頁都是照片時不拆圖層，只有文字可以編輯。
- 掃描頁在 4 核心的電腦上一頁約 7～12 秒，過程中最多用掉約 1 GB 記憶體。同時處理多個檔案時，掃描頁排隊進行。
- macOS 13 以上才能辨識文字，這是 ONNX Runtime 的要求；macOS 12 會保留成圖片。

沒有做：Python 版的「只辨識文字、背景留整張圖」模式、指定字型。需要時再加。

## 7. 體積

`onnxruntime.dll` 壓縮後約 5.4 MB，加上它需要的三個 Visual C++ 檔案（`msvcp140.dll`、`msvcp140_1.dll`、`vcruntime140_1.dll`）。商店版的上限是 50 MB（52,428,800 位元組），超過時發布會停下來。

程式碼也要留意：.NET 8 的原生編譯會替 LINQ 的 `Select` 把每一對數值型別各編一份，這個功能的座標、顏色和矩形一度讓執行檔多出約 10 MB，商店版會超過上限。所以用自己的 `Select` 取代。這個寫法後來用到整個 Clickra，見 [package_size_plan.md](package_size_plan.md)。
