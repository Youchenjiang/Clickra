# Changelog

## [v4.8.3.0] - 2027-01-02

- **一行就能裝好命令列工具**：有 .NET 8 以上時，執行 `dotnet tool install -g Clickra` 就會從 nuget.org 安裝，不需要帳號或權杖。支援 Windows（x64）、macOS（Apple Silicon）與 Linux（x64）。
- **用 .NET 安裝的命令列工具，在 Windows 上會畫出完整的 PDF 頁面**：以前只畫得出文字，所以 PDF 轉圖片，以及轉成 Markdown 時的圖表，會缺少圖形。HEIC 圖片現在也能讀取。

## [v4.8.2.0] - 2027-01-02

- **命令列打錯指令會回報失敗**：打錯指令名稱、少寫檔案，或只給檔案沒寫指令時，結束碼是 1，寫腳本時看得出沒有轉成。以前顯示了錯誤，結束碼卻是 0。打錯名稱時也會提示用 `--help` 查看所有指令。
- **找不到檔案時只留一行說明**：命令列不再多印一串程式內部訊息，細節寫在記錄檔裡。翻譯不存在的 PDF 也會回報失敗。
- **移除密碼時會說檔案不見了**：PDF 已經移走或刪除時，以前會說它沒有密碼。

## [v4.8.1.0] - 2027-01-02

- **安裝檔變小了**：拿掉用不到的程式碼，Windows 的安裝檔約少 9 MB，macOS 與 Linux 也變小。
- **右鍵的小視窗少用一些記憶體**：開著等你選的時候，在 Windows 約少六分之一。

## [v4.8.0.0] - 2027-01-02

- **PDF 可以轉成 Markdown**：以學術論文為主，兩欄的文章會照閱讀順序轉出標題、段落、清單、註腳與參考文獻。主視窗的卡片叫「轉成 Markdown」，右鍵選單是「轉為 Markdown」，命令列是 `pdf2md`。Windows、macOS 與 Linux 都能用，不需要網路。
- **圖片、表格與演算法各自保留**：圖存在旁邊的資料夾；表格變成 Markdown 表格，太複雜的存成圖片；演算法與程式碼放進程式碼區塊，縮排不變；公式變成 LaTeX，讀不出來的存成圖片。
- **掃描的頁面保留成圖片**：沒有文字可以讀取的頁面整頁存成一張圖片，完成後會說明是哪幾頁。
- **還讀不好的版面**：海報、地圖與多格的摺頁沒有固定的閱讀順序，轉出來的段落可能會亂。

## [v4.7.1.0] - 2027-01-01

- **新功能會標上「新」**：更新後新增的功能，主視窗的卡片右上角有小小的「新」，用過一次就消失，沒用過的兩週後消失。不跳視窗，右鍵選單不變；第一次安裝時都不標。
- **更新內容從設定就能看**：設定的「關於」裡，版本號旁邊多了「更新內容」，點了會用瀏覽器打開。
- **macOS 與 Linux 會提示有新版**：打開主視窗時向 GitHub 查詢最新的版本號碼，有新版時右上角出現一行小字，點了打開下載頁。設定裡能關掉。查詢時只送出程式名稱，不會傳出檔案或個人資料。Windows 由商店自動更新，不查也不提示。

## [v4.7.0.0] - 2027-01-01

- **圖片可以旋轉、翻轉**：向左、向右或 180 度，也能左右翻轉、上下翻轉。主視窗的卡片叫「旋轉與翻轉」，右鍵選單一個方向一項，點了就轉。命令列是 `rotate-left`、`rotate-right`、`rotate-180`、`flip-horizontal` 與 `flip-vertical`。
- **圖片可以裁切**：在圖片上拉出要留下的範圍，能選固定比例，也能用鍵盤調整。一次選多張時，大小都相同就用同一個範圍，不同時一張一張拉。命令列是 `img-crop`。
- **PDF 可以旋轉**：整份一起轉，文字、連結與書籤不變。和圖片一起選時，右鍵選單會列出三個旋轉，按一次全部一起轉。
- **用不到可以隱藏**：設定裡能分別關掉右鍵選單的旋轉、翻轉與裁切。
- **原檔不動**：結果另存新檔，檔名後面加上 `_rotated`、`_flipped` 或 `_cropped`。JPG 與 PNG 會留下拍攝日期、地點與色彩資訊，WebP、HEIC、TIFF 與 GIF 不會。動畫與有好幾頁的圖片不處理，會說明原因。

## [v4.6.2.0] - 2026-12-31

- **中文介面叫「搞定啦」**：繁體和簡體中文的視窗、右鍵選單、開始功能表、通知與訊息都改用這個名稱，和商店一致。其他語言、指令與檔案位置維持 Clickra，原本的設定與歷史紀錄都會留著。
- **右鍵選單跟著設定裡選的語言**：以前只看 Windows 的語言，所以視窗換成英文後，選單可能還是中文。沒有選語言時，仍然跟著 Windows。開始功能表裡的名稱一律跟著 Windows 的語言。
- **Markdown 範本的小圖看得到內容了**：以前只顯示頁面中間，看起來幾乎空白，現在顯示頁面開頭。
- **商店換上新介面的截圖**：五種語言各五張。

## [v4.6.1.0] - 2026-12-30

- **商店名稱直接說出用途**：繁體中文是「搞定啦：右鍵就能轉檔」，簡體中文是「搞定啦：右键转换文件」，英文、日文與韓文在 Clickra 後面加上「右鍵轉檔」的說法。安裝後的名稱是 Clickra，開始功能表與右鍵選單也用這個名稱。
- **商店介紹重寫成一般人搜尋的說法**：用途分成轉檔、PDF 工具與一次處理很多檔案三段，並說明哪些功能需要 Office 或 LibreOffice、什麼時候會連上網路。
- **沒有 Office 也能轉檔寫進 App 說明**：以前寫成一定要有 Microsoft Office，其實有 LibreOffice 也可以。
- **商店的功能清單不再少幾行**：以前有括號的功能不會送到商店。開發者名稱也會一起送出。

## [v4.6.0.0] - 2026-12-30

- **Word 檔可以轉成 Markdown**：標題、清單、表格、註腳、公式、程式碼、連結與圖片都會轉，圖片放在旁邊的資料夾。主視窗的卡片叫「轉成 Markdown」，右鍵選單是「轉為 Markdown」，命令列是 `word2md`。Windows、macOS 與 Linux 都能用，不需要網路。`.docx` 不需要 Word；舊的 `.doc` 需要 Word 或 LibreOffice。圖表與 SmartArt 不會轉，完成後會說明。
- **Markdown 轉成 Word 後可以再轉回來**：程式碼的語言、圖片檔名這類資訊會留在 Word 檔裡，外觀不變。HTML 區塊與註解不會轉回來。
- **Markdown 轉 PDF 與 Word 不再漏字**：以前大括號裡的字、`&lt;` 這類符號、不認得的標籤、公式與註腳可能不見或顯示不對，現在都會出現。
- **Markdown 轉出的 Word 檔更完整**：註腳是真正的 Word 註腳，待辦清單有核取方塊，連到檔案、電子郵件與標題的連結可以點。

## [v4.5.0.0] - 2026-12-30

- **簡體和繁體中文可以互相轉換**：Word 檔（`.docx`、`.doc`）、純文字、Markdown 與字幕（SRT、VTT、ASS、SSA）都能轉，兩個方向都有。主視窗的卡片叫「簡繁轉換」，右鍵選單有「轉為繁體中文」與「轉為簡體中文」，命令列是 `to-traditional` 與 `to-simplified`。Windows、macOS 與 Linux 都能用，不需要網路。結果另存成新檔，檔名後面加上「_繁體」或「_简体」。
- **依整個詞選字**：「头发」變成「頭髮」，「发现」變成「發現」。用詞也會換成當地的說法，例如「软件」變成「軟體」；不想換時，在主視窗取消勾選，或在命令列加上 `--keep-words`。
- **Word 檔的排版不變**：電腦有 Word 時用 Word 內建的轉換，沒有時直接改檔案裡的文字，頁首、表格與文字方塊都會轉。舊的 `.doc` 會存成 `.docx`，需要 Word 或 LibreOffice。
- **讀得懂舊的文字檔**：Big5、GBK 與 UTF-16 都能讀，轉換後存成 UTF-8。Markdown 的程式碼與連結、字幕的樣式不會改到。
- **PDF 翻譯成繁體中文時選字更準**：以前逐字替換，「头发」會變成「頭發」。

## [v4.4.0.0] - 2026-12-30

- **在資料夾上按右鍵就能批次轉檔**：選一個或多個資料夾，選單會列出適合裡面檔案的功能，直接轉換這一層的檔案，不必先打開資料夾全選。不含子資料夾；隱藏檔、系統檔與 Office 開著文件時留下的 `~$` 暫存檔會略過。裡面沒有適合的檔案時會說明。網路資料夾讀得比較慢時，選單先列出全部功能，不會卡住。Linux 的 Dolphin 現在也能在資料夾上使用。
- **選取多個資料夾可以批次重新命名**：以前視窗打開是「0 個檔案」，不能預覽也不能改名。現在改的是資料夾本身，裡面的檔案不變；檔案和資料夾也可以一起改。要選兩個以上才會出現，只改一個時用 Windows 的「重新命名」就可以。
- **改名不會只改一半**：有一個改不了時，全部恢復原本的名稱，並說明是哪一個、為什麼。以前互換名稱時中途失敗，可能留下暫時的檔名。
- **只改大小寫也有作用**：以前把名稱全部改成大寫或小寫，會顯示「不變」。
- **改名後會打開正確的資料夾**：以前可能打開設定裡存放轉檔結果的資料夾。不同資料夾裡同名的檔案，現在也可以在主視窗一起改名。
- **資料夾裡的檔案依編號排**：右鍵選單與主視窗加入資料夾時，第 2 頁排在第 10 頁前面，合併時不必再調整。
- **命令列與右鍵選單取用相同的檔案**：轉換資料夾時，隱藏檔、系統檔與 `~$` 暫存檔不再轉換。`batch-rename <資料夾>` 仍然改裡面的檔案。

## [v4.3.0.0] - 2026-12-30

- **PDF 可以轉成能編輯的 PPTX**：文字、圖形、線條、漸層與圖片都變成 PowerPoint 裡可以各自移動、修改的物件，不是整頁一張圖。主視窗、右鍵選單與命令列（`pdf2pptx`）都有，可以只轉選定的頁面。
- **掃描的 PDF 也能轉**：整頁都是圖片的頁面會先辨識文字（中文、英文、日文），文字變成文字方塊，底下的圖案拆成圖形。辨識可能有錯字，完成後會列出要校對的頁面。頁數多的檔案一頁一頁處理，不會越轉越占記憶體。
- **辨識模型用到才下載**：第一次轉掃描頁時，從 PyPI 下載約 27 MB 的模型，之後不必再下載。文件內容不會上傳。沒有網路時，掃描頁保留成圖片，其他頁面照常轉換。macOS 12 不能辨識文字，需要 macOS 13 以上。辨識文字的元件讓安裝檔大了約 7 MB。
- **命令列會列出完成後的提醒**：例如合併後少了書籤或輸出改了檔名，以前只有主視窗看得到。

## [v4.2.7.0] - 2026-12-30

- **輸入密碼時不會停在中文輸入法**：以前游標移到密碼欄位，中文輸入法還開著，按鍵會變成別的字。現在直接打出英文、數字與符號，離開欄位就恢復原本的輸入法；有中文的密碼可以貼上。macOS 維持系統的輸入法。
- **可以看到自己輸入的密碼**：欄位右邊多了眼睛按鈕，按一下顯示，再按一下隱藏。滑鼠與鍵盤都能用。
- **輸入密碼後按 Enter 就開始解鎖**：右鍵小視窗與主視窗都可以，「解密 PDF」頁等於按「開始」。密碼不正確時，游標會回到欄位，可以直接重打。欄位還是空的時候按 Enter 不會有動作。
- **API 金鑰的欄位也一樣**：不使用輸入法，也可以顯示輸入的內容。

## [v4.2.6.0] - 2026-12-30

- **學術範本改成 IEEE 雙欄論文版面**：Markdown 轉 Word 或 PDF 選「學術」時，標題橫跨整頁、內文分成兩欄、表格改為三線表，寬的表格與圖片自動跨欄，圖表說明跟著圖表，逗號與句號不會跑到行首，頁尾有頁碼。以前只有單欄，和其他範本差不多。
- **Word 裡的圖片不再被切掉**：以前 Markdown 轉 Word 時，圖片可能只剩一行字的高度。每種範本都修好了。
- **Word 的編號清單各自從頭開始**：以前文件裡第二個編號清單會接著前一個的號碼。
- **參考文獻保留作者的縮寫**：以前「1. A. Author」的「A.」會不見，Word 與 PDF 都會。
- **標楷體顯示正確**：Word 檔改用 Word 認得的字型名稱；PDF 裡的粗體與斜體也看得出來了。

## [v4.2.5.0] - 2026-12-30

- **商店版附上 WebP 需要的檔案**：WebP 圖片需要 Visual C++ 執行檔（`vcruntime140.dll`），以前安裝套件沒有附；沒有從其他程式裝過它的電腦，可能無法讀寫 WebP。現在會一起安裝，缺少時也不能打包。
- **只裝一部分 Microsoft Office 也能用右鍵選單轉檔**：以前沒有 LibreOffice 時，Word、Excel、PowerPoint 要三個都裝，否則右鍵選單的小視窗會說找不到 Office 轉檔工具。現在只看這個檔案需要的那一個。
- **自動測試涵蓋更多實際情況**：沒有 Office 工具、PowerPoint 正在忙、沒有印表機或只能單面列印、檔案或資料夾已經不見，以及處理中關閉視窗。
- **每個 PR 都會檢查 Windows 下載檔需要的檔案**：桌面版與命令列版缺少 Windows 沒有內建的檔案時會擋下來，發布前也會檢查商店套件。

## [v4.2.4.0] - 2026-12-29

- **macOS 桌面版改成 dmg**：打開後把 Clickra 拖到「應用程式」就裝好了，不必再解壓縮。Apple Silicon 與 Intel 都有；仍是未公證的預覽版，第一次開啟要在系統設定放行。
- **Linux 桌面版改成 AppImage**：設為可執行後直接開啟，不必解壓縮。x64 與 ARM64 都有。右鍵選單與變更語言後的重新開啟，會記住 AppImage 檔案本身的位置。
- **修正 Linux x64 桌面版在 Ubuntu 24.04 等系統打不開**：4.2.0.0 到 4.2.3.0 需要太新的系統元件（glibc 2.43）。現在支援 Ubuntu 24.04、Debian 13、Fedora 40 或更新的版本，打包時也會檢查。
- **Windows 命令列版補上缺少的檔案**：zip 裡以前只有 `Clickra.exe`，不能讀寫 WebP 圖片；現在附上需要的檔案，自動測試也改從解壓縮後的檔案執行。
- **更新 macOS 與 Linux 的安裝說明**：中文 README 補上桌面版的安裝步驟，並更正兩個平台支援的圖片格式。

## [v4.2.3.0] - 2026-12-29

- **Office 轉 PDF 不再啟動 PowerShell**：Word、Excel、PowerPoint 改由 Clickra 直接控制。以前會在背景啟動隱藏的 PowerShell，有些防護軟體會因此跳出警告，每次轉檔也要多等它啟動。
- **安靜模式的完成通知也不再啟動 PowerShell**：通知改由 Clickra 自己送出，會顯示 Clickra 的名稱與圖示，點一下會開啟那一筆工作。
- **取消或逾時後不會留下背景的 Office**：以前取消轉檔後，Word 或 Excel 可能留在背景；現在會結束 Clickra 自己啟動的那一個，並刪除沒寫完的 PDF。你自己開著的 PowerPoint 不會被關掉。
- **有密碼的 Word 與 Excel 檔案會直接回報失敗**：不再停在看不見的密碼視窗，等到兩分鐘逾時。
- **修正 macOS 與 Linux 同時轉兩批 Office 檔案時，第二批會失敗**：現在會等 LibreOffice 空出來再繼續。
- **每個 PR 都會編譯 Windows 桌面版並提供試用版**：以前只有發布時才會編譯。

## [v4.2.2.0] - 2026-12-29

- **PDF 翻譯會使用你這次選的翻譯服務**：以前在翻譯卡片上選了「自訂 AI 服務」但沒有按「設為預設值」，文字仍然會送到 Google 翻譯；反過來，預設是自訂 AI、這次改選「Google 翻譯」時，也會送到自訂 AI。現在一律送到畫面上選的那一個。只在這次使用、沒有儲存的 API 金鑰，也會在記錄檔中隱藏。
- **關閉 Clickra 後會清掉右鍵選單留下的背景程序**：這一步在 4.0 換新介面時漏掉了，解除安裝時 Windows 可能顯示 Clickra 仍在執行。
- **PDF 翻譯略過的步驟會寫入記錄檔**：以前遇到讀不到的圖片、字型或連結會直接略過，沒有留下紀錄；現在會寫明是哪一步、為什麼。
- **修正發布流程漏發 .NET 工具套件**：附件檢查改為核對實際下載的資料夾；另外新增只補發 .NET 工具套件的流程，不會再次建立 GitHub Release 或送審商店。
- **整理 PDF 壓縮、設定讀取與測試的程式結構**：拆開過於複雜的壓縮與圖片縮放程式，修正同一張圖片的記憶體被釋放兩次；移除已停用的 `active.tmp` 工作紀錄；轉檔動作改由外部傳入設定。
- **清完程式碼檢查工具累積的舊問題**：SonarCloud 302 個、DeepSource 42 個，以及這次改動新掃出的問題；PDF 翻譯過長的函式都拆開，文字比對加上時間上限；移除四個 4.0 之後沒人使用的類別。

## [v4.2.1.0] - 2026-12-29

- **結果用詞統一為「完成」「取消」「失敗」**：原本的「停止」改為「取消」、「你已停止」改為「已取消」、「沒有完成」與「需要處理」改為「失敗」，原因另外寫在說明裡；處理中關閉視窗的選項改為「取消剩下的 N 個」或「取消工作」。取消後會說明還有幾個檔案沒有轉換，並提示可到「歷史」再處理一次。五種語言同步更新。
- **多個 PDF 需要密碼時可以一次取消**：右鍵精簡視窗在有兩個以上的檔案等待密碼時，新增「取消剩下的」按鈕，已完成的檔案會保留；主視窗的「全部停止」同步改名為「取消剩下的」。
- **輸入密碼時關閉視窗會先詢問**：以前按右上角的 X 只會略過目前這一個檔案，再問下一個；現在會詢問是否取消剩下的檔案，也可以選擇「回去輸入密碼」。
- **輸出檔名相同時自動改名並保留兩者**：圖片各動作，Word、Excel、PowerPoint 與 Markdown 轉檔，以及 PDF 壓縮、解密、合併、翻譯、分割、轉圖片的結果，若與選取的檔案、同一批的其他結果或資料夾裡既有的檔案同名，會自動加上編號（例如 `a (2).png`）；分割出的每一份與轉出的每一頁圖片也各自編號，圖片動作不再因為檔名相同而整批不處理。同時執行的工作會先保留檔名，不會互相蓋掉。結果畫面、精簡視窗、「歷史」與安靜模式的通知會寫明原因和新的檔名。
- **「歷史」列出實際產生的檔案**：PDF 分割與轉圖片以前只記錄預定的檔名，暫停後繼續的工作也會列出不存在的檔名；現在都記錄真正寫出的檔案，「開啟所在資料夾」可以定位到它。工作中途失敗時，已經完成的檔案也會正確顯示為完成。
- **修正有密碼的 PDF 分割或轉圖片後檔名變成隨機字元**：輸出的檔名現在以原本的檔案命名。
- **按鈕置中與精簡視窗文字完整顯示**：修正共用按鈕的文字沒有水平置中；精簡視窗的密碼說明、密碼錯誤、取消與失敗訊息改為自動換行，不再以省略號截斷。
- **新增 Intel Mac 與 Linux ARM64 版本**：桌面預覽版與命令列版新增 macOS Intel（`osx-x64`）與 Linux ARM64（`linux-arm64`）套件，並在 CI 上實際啟動驗證。
- **macOS 與 Linux 可以把圖片轉成 GIF**：新增兩個平台共用的 GIF 編碼器（`ManagedGifEncoder`），顏色較少（256 色以內）的圖片保留原本的顏色，照片與漸層使用自適應調色盤。
- **macOS 可以讀取 HEIC 與 TIFF、輸出 HEIC**：透過系統的 ImageIO 處理，包含方向校正、sRGB 色彩轉換與品質設定；是否可用依系統實際支援的格式判斷。
- **發布文字把關**：新增 N1–N6 發布文字檢查（Draft 提醒、正式版阻擋），發布後核對 GitHub Release 的內文與附件；`gh_guard` 可唯讀查詢 Release，並新增 `pr_tool release-notes`。

## [v4.2.0.0] - 2026-12-17

- **修正 Windows「PDF 轉圖片」輸出尺寸與內嵌解析度**：以前轉出的圖片比設定的大（約 4/3 倍），且會受到螢幕顯示縮放（125%、150% 等）影響而變大。現在三個平台都會嚴格依照你選擇的 DPI 準確輸出像素尺寸，並在 PNG、JPG 與 WebP 檔案中寫入一致的解析度資訊。
- **右鍵「PDF 轉圖片」改為先顯示選項，並改寫清晰度說明**：從右鍵執行「PDF 轉圖片」時會先展開精簡視窗讓你選擇格式、圖片清晰度與是否拼成長圖；清晰度選單改為說明用途與檔案大小取捨的文字。
- **macOS 與 Linux 補齊 PDF 轉圖片、分割縮圖與列印（預覽）**：在 macOS 與 Linux 上現在可以直接將 PDF 轉成 PNG／JPG／WebP 圖片、在分割 PDF 時檢視頁面縮圖與放大預覽，並透過系統列印服務（CUPS）進行向量列印（支援多頁合一、紙張／雙面能力偵測與列印預覽）。
- **缺字偵測與系統字型安裝提示（macOS／Linux）**：當 PDF 未內嵌中文字型且系統缺少對應字型時，macOS／Linux 會先以隨附字型補繪繁體中文與日文，若仍偵測到無法顯示的字元（如韓文或簡體專用字），會在轉圖片完成訊息、分割縮圖與列印預覽畫面提示安裝對應系統字型。
- **修正精簡視窗分割雙擊放大、多螢幕定位與列印份數排版**：修正右鍵精簡視窗在分割 PDF 時雙擊無法放大的問題，放大時自動加大視窗並保持在原螢幕置中，工具列在窄寬度時自動換行；修正多螢幕下精簡視窗先出現在主螢幕的問題；修正列印選項「份數」輸入框的高度、對齊與文字置中。
- **歷史紀錄缺檔名顯示與空路徑防護**：當歷史紀錄缺少檔案路徑時，列表與展開內容會顯示替代文字並停用「開啟資料夾」與「再做一次」；右鍵、主視窗與命令列入口均會擋下空白檔案路徑。
- **修正 PDF 壓縮進度回報倒退**：修正高併發壓縮時進度條數字偶發倒退的問題。

## [v4.1.3.0] - 2026-12-11

- **讓更多 PDF 真的變小並提升畫質保護**：現在可直接壓縮 PDF 內的 JPEG 照片、掃描檔與透明圖片，並將圖表與螢幕截圖維持清晰不糊掉；在「小檔案」「平衡」「高品質」之間能更準確守住畫質下限。
- **修正帶透明圖片的 PDF 壓縮後圖片損毀，以及部分軟體無法開啟或列印的問題**：修正壓縮含有透明圖片的 PDF 時圖片可能出現黑塊或雜訊的問題，並修正壓縮後的 PDF 在部分閱讀器或印表機無法正常開啟、列印的可能。
- **壓縮不動時保留原檔並說明原因**：當檔案無法再變小時（例如主要是文字和線條圖、圖片已經很小再壓會變糊，或含有無法處理的圖片格式），會直接保留原檔並說明原因（加密 PDF 仍會輸出已解除限制的版本）。
- **macOS 右鍵設定說明改善**：設定頁的 Finder「服務」說明文字可自動換行，並改為更清楚的使用者引導。

## [v4.1.2.0] - 2026-12-10

- **macOS 與 Linux 桌面版補齊 PDF 壓縮、Markdown 轉 Word、圖片處理與右鍵整合（預覽）**：在 macOS 與 Linux 上現在可以直接壓縮 PDF、把含圖片的 Markdown 轉成 Word，以及將圖片轉成 PDF／合併／拼接／壓縮／轉換 PNG、JPG、WebP 格式，並支援從 Finder「服務」或 Linux 檔案管理員右鍵帶入檔案（PDF 轉圖片、列印與輸出 GIF／HEIC 仍僅支援 Windows）。
- **PDF 壓縮失敗時會誠實回報張數（三平台適用）**：若 PDF 內有圖片無法重新壓縮，完成訊息會說明有幾張圖片沒有壓縮，不再誤顯示「已經很難再壓縮」（Windows 版僅包含此項文字回報修正，其餘功能與行為維持不變）。

## [v4.1.1.0] - 2026-12-08

- **提供 macOS 與 Linux 桌面版預覽下載（未簽章）**：GitHub Releases 新增 macOS（Apple Silicon `Clickra.app` zip）與 Linux（x64 GNOME `.tar.gz`）桌面版預覽封裝與安裝說明，並依實測停用尚未支援的動作（如 `compress-pdf`、`md2word`、PDF 轉圖與列印）且標示原因；Windows 版功能與行為維持不變。

## [v4.1.0.0] - 2026-12-08

- **跨平台桌面端預覽基礎（macOS／Linux）**：新增平台能力表 `PlatformCapabilityCatalog`，於非 Windows 平台停用不支援的動作並顯示原因、為分割／列印預覽與設定頁補上平台防護，並依作業系統調整首頁檔案管理員用語（Windows 行為維持不變）。

## [v4.0.2.0] - 2026-12-05

- **修正切換回「轉檔」分頁時最近處理未重新整理**：從「歷史」或「設定」切回「轉檔」分頁時，會同步重新讀取歷史紀錄，與「歷史」分頁保持一致。
- **Windows 免安裝命令列統一無介面執行並移除舊介面原始碼**：移除已停用的舊版 Fluent／經典儀表板與進度視窗程式碼及 `--deploy`，Windows 免安裝 CLI（`clickra-cli-win-x64.zip`）全面改於主控台輸出進度與用法說明（Store 安裝版功能不變）。

## [v4.0.1.0] - 2026-12-05

- **主視窗處理中可以再加工作**：不用等手上的工作結束，現在可以回到首頁繼續選檔與開始新工作；主視窗最多同時處理 2 件工作，其餘依序排隊，排隊中的工作也可點「先做這個」插隊優先處理，或隨時移除、停止。
- **修正處理畫面的停止按鈕文字**：將主視窗處理中畫面右下角的按鈕文字由「取消」修正為「停止」。

## [v4.0.0.0] - 2026-11-30

- **新介面成為預設桌面介面**：`Clickra.Desktop`（NativeAOT Avalonia）正式取代舊版介面成為唯一預設介面，`ClickraLauncher.exe` 一律啟動 `Clickra.Desktop.exe`。
- **右鍵執行改用精簡小視窗且支援多批並行**：檔案總管右鍵執行一律改以新的精簡視窗顯示（列印、批次改名、Markdown 與分割先顯示專屬選項畫面，其餘動作直接開始並顯示進度），可同時處理多批工作並支援批次結束後逐檔解鎖、安靜模式通知與 Office 引擎排隊狀態顯示。
- **移除舊介面與精簡套件體積**：主套件不再包含舊的 Fluent 介面與經典儀表板（`Clickra.exe`），MSIX 下載大小約 40 MB（40.4 MB）。
- **升級無痛保留既有資料**：從 3.x 升級安裝時，既有的設定、轉換歷史紀錄與右鍵選單勾選項目皆原樣保留。

## [v3.24.2.0] - 2026-11-30

- **PDF 解鎖備援遺失項目提示**：當 `PdfUnlockStep` 或 `DecryptPdf` 走 `PdfPig` 逐頁複製備援，且來源 PDF 含有書籤、表單欄位或附件任一種時，於主視窗結果列、精簡視窗（並暫停自動關閉以便檢視）及歷史紀錄說明中顯示「完成，但書籤、表單欄位或附件無法保留」，並於 `ClickraLog` 記下 `INFO`（含遺失類型）；來源無此類項目或走正常途徑解鎖時不顯示提示。

## [v3.24.1.0] - 2026-11-30

- **修正特定加密 PDF 解鎖後損毀卻回報成功之問題**：某些軟體產生的加密 PDF（例如將 `/Encrypt` 寫在 trailer 內直接字典的檔案）以前在移除密碼或前置解鎖時，可能被處理成打不開的壞檔卻顯示成功。現在會在解鎖與解密輸出後重新開啟驗證（未加密、頁數相符、首／中／末頁內容串流與 `FlateDecode` 可正常解碼），並改以 `PdfPig` 偵測密碼與逐頁複製備援；若仍無法解鎖則刪除輸出並明確告知「Clickra 還不能移除這個 PDF 的密碼或使用限制」，同時於 `ClickraLog` 記錄加密參數（`/V`、`/R` 與是否為 trailer 直接字典）。

## [v3.24.0.0] - 2026-11-29

- **損毀的 Office 檔案不再被誤報為沒有安裝 Office**：修正 Word、Excel 與 PowerPoint COM 開檔失敗時的錯誤分類，僅 `0x80040154` 回報未安裝 Office；開檔失敗或檔案損毀（如 `0x80070570`、`0x800A1401`、`0x800A03EC`、`0x80CB4000`）改顯示「{app} 打不開這個檔案，檔案可能已損毀」，並於 `ClickraLog` 保留完整 HRESULT 與原始錯誤輸出。
- **新介面右鍵執行模式（尚未納入正式套件）**：`Clickra.Desktop` 新增精簡執行視窗、等待引擎鎖定狀態、批次最後逐檔密碼解鎖、安靜模式通知與 `ClickraLauncher` 路由支援；正式 MSIX 套件目前尚未包含 `Clickra.Desktop.exe`，既有右鍵執行行為維持不變。

## [v3.23.1.0] - 2026-11-29

- **PowerPoint 轉檔不影響使用者開啟中的簡報**：轉 PDF 前判斷 PowerPoint 是否由 Clickra 啟動；若使用者已開啟 PowerPoint，不再更改 `DisplayAlerts` 與呼叫 `Quit()`，並改以暫存複本匯出磁碟已存檔內容，避免關閉使用者正在編輯的簡報（含 OneDrive／SharePoint 雲端路徑）。
- **Office 轉檔逾時僅結束自啟行程與 Excel 唯讀開啟**：PowerPoint、Word、Excel 腳本回報自啟行程 PID，逾時僅結束 Clickra 啟動的單一行程（共用使用者 PowerPoint 時改記 `ClickraLog.Warn` 而不強制結束）；Excel 改以唯讀方式開啟，確保開啟中的檔案也能順利轉出 PDF。

## [v3.23.0.0] - 2026-11-28

- **集中錯誤日誌系統 (`ClickraLog`)**：新增每日輪替錯誤日誌（`logs/clickra-yyyy-MM-dd.log`，單檔上限 5 MB、保留 14 天、跨行程 `Local\ClickraLogMutex_v1` 序列化寫入），記錄所有轉換失敗、內層例外與外部工具結束碼／輸出，並自動遮罩資料夾路徑、密碼與 API 金鑰；串接桌面端未處理例外、「查看日誌」與問題回報引導，以及 CLI 啟動／結束與警告紀錄。
- **歷史狀態與停止摘要優化**：區分使用者停止（`你已停止`，處理畫面並顯示完成與未處理數量）與意外中斷（`意外中斷，沒有做完`，含超時孤兒任務改記 `Abandoned` 並寫入 `WARN` 日誌），歷史明細改於展開區完整顯示使用者友善原因並展開標籤欄寬。

## [v3.22.11.0] - 2026-11-28

- **Office 引擎跨行程互斥鎖定**：為 PowerPoint 與 LibreOffice 各自建立跨行程具名互斥鎖（`OfficeEngineLock`），於每個檔案轉換前取得、完成後釋放，等待期間於進度顯示「等 PowerPoint 空出來…」等提示並支援取消中斷；Word 與 Excel 維持獨立行程並行不加鎖。

## [v3.22.10.0] - 2026-11-28

- **桌面端檢視記錄檔與單一再轉一次按鈕**：修正設定頁「檢視記錄」按鈕改以 `explorer /select` 選取 `history.log`（檔案不存在時僅開啟 Clickra 資料夾而不建立空目錄）；結果頁將重複的每列「再轉一次」按鈕整合至結果摘要旁單一按鈕；補齊壓縮、翻譯與列印三批解鎖單元測試。

## [v3.22.9.0] - 2026-11-26

- **PDF 密碼當場解鎖與略過 (In-place PDF Password Unlock and Per-file Skip)**：壓縮、合併、翻譯、列印、分割、PDF 轉圖片、解密全面改用 `PdfUnlockStep` 當場解鎖，只有使用限制時不問密碼、同批同密碼只問一次；密碼列提供「解鎖並繼續」「略過這個檔案」「全部停止」三鍵，說明註明輸出檔不帶密碼；解密遇到無密碼檔案改為略過不再整批拒絕；目錄頁移除預先停用卡片與 `NeedsUnprotectedInput`；右鍵無介面執行預設略過並於進度視窗顯示略過原因。

## [v3.22.8.0] - 2026-11-26

- **暫停工作永久保留與英文文案潤飾**：移除暫停工作的保留天數與自動過期機制，暫停的工作永久保留直至使用者手動停止；清理過期的設定項與按鈕，並潤飾英文與日文介面文字與解鎖用語。

## [v3.22.7.0] - 2026-11-25

- **檔案列返回鈕與拖放穿透**：還原轉檔畫面檔案窄列「‹」返回起始按鈕與淡出過場，修正 DragOverlay 面板的點擊穿透屬性以確保檔案拖放正常運作。

## [v3.22.6.0] - 2026-11-25

- **桌面端列印預覽工作區 (Desktop Print Preview Workspace)**：桌面端新增即時列印預覽工作區，支援每張多頁向量排版、縮圖格子、超出可列印範圍警示、多檔案批次切換與用紙統計，並提供全螢幕放大預覽與設定頁列印預設值。

## [v3.22.5.0] - 2026-11-25

- **列印排版引擎與預覽計算 (Print Layout Planner & Batch Planner)**：於 Core 實作共用列印排版規劃器（`PrintLayoutPlanner`）與批次用紙預估（`PrintBatchPlanner`），支援每張 1/2/4/6/9/16 頁、橫向 Z/直向 N 排列、頁框、符合紙張/實際大小/自訂比例、色彩模式與多份分份，並提供 `PrintPreviewQuery` 即時預覽查詢與系統印表機探索快取。

## [v3.22.4.0] - 2026-11-25

- **檔案列返回按鈕 (File Row Back Button)**：將轉檔畫面檔案窄列右側的「重新選檔案」文字按鈕改為最左側的「‹」圖示按鈕，維持層次單一返回路徑，並於進入動作頁時淡出保留位置。

## [v3.22.3.0] - 2026-11-25

- **Window Titlebar**: Fix window caption minimize button icon vertical optical centering.
- **Drag & Drop**: Allow WM_DROPFILES through UIPI message filter for native dashboard and drag overlay.
- **History Sort**: Sort completed task history items strictly by task started time descending.

## [v3.22.2.0] - 2026-11-23

- **修正列印視窗的「自動」方向被預設值蓋掉 (Fix Print Dialog Choices Overridden by Saved Defaults)**：經典列印視窗選「自動」方向、「單面」或不勾「加深字跡」時，這些選項等於預設值而沒有傳給列印，改由「設定 › 功能預設值」補上；若預設值存的是「直向」，預覽顯示橫向的頁面仍會以直向印出（縮小置中）。列印視窗現在一律傳出畫面上的每個選項（`PrintPdfOptions.ToExplicitDictionary`），並新增測試確保明確傳入的選項不會被預設值取代。
- **修正旋轉 90 度的頁面印成直向且內容被擠窄 (Fix Rotated Pages Printing Squeezed)**：PdfPig 的頁面寬高已經套用 `/Rotate`，列印與經典列印視窗卻又對調一次，使「直式 A4 + 旋轉 90 度」的頁面（例如 iText 產生的表單、清冊）被當成直向：選「自動」會印成直向，選「橫向」則內容被擠成窄長條置於上方中間。改為直接使用 PdfPig 的寬高，並新增旋轉頁面的測試。

## [v3.22.1.0] - 2026-11-21

- **Core 進度與錯誤訊息多語系 (Localized Core Progress and Error Messages)**：壓縮、解密、合併、分割、PDF 轉圖片、列印、圖片轉格式、壓縮圖片、拼接、圖片轉 PDF、Markdown、Office／LibreOffice 與翻譯的進度與錯誤訊息全部改由語系檔取字，依任務語言顯示五種語言。約 40 條寫死在處理器裡的中文與 2 條英文錯誤改為 `core_*` 鍵；既有訊息鍵改用具名參數（`{name}`、`{page}`、`{app}`），並依《介面文字寫法》重寫：用詞統一、拿掉內部步驟（批次、段落、結束碼）、可以自己處理的錯誤加上做法（安裝 HEIF 影像延伸模組、改用另一種 Office 引擎、先分割再翻譯）。Office 與 LibreOffice 的結束碼與輸出改放在內部例外，不再顯示給使用者。新增 `Localization.Format` 與 `TestSuite.CoreMessageLocalization` 三項架構測試。
- **修正待繼續清單的分隔符號亂碼 (Fix Garbled Separator in Paused Tasks)**：`HistoryFeed.cs` 在 3.20 的重構中編碼損壞，Fluent 介面與經典儀表板「待繼續」第二行的「·」顯示成「繚」；同時還原檔案內的中文註解。

## [v3.22.0.0] - 2026-11-20

- **預覽桌面版多語系 (Desktop Preview in Five Languages)**：`Clickra.Desktop` 約 420 條介面文字全部改為語系鍵（`ui_*`），補齊繁中、簡中、英文、日文、韓文；介面依語言選用系統字型（日文漢字、簡體字與韓文使用各自字形），換語言後於設定頁提示「重新開啟 Clickra 後套用」並提供「立即重新開啟」。繁中文字依新訂的《介面文字寫法》逐條審過：用詞統一（處理、停止、完成／沒有完成、使用限制）、拿掉多餘的猜測與說明、檔名加「」、不用稱呼。新增架構測試，擋下寫死在畫面裡的中日韓文字、缺翻譯、各語言參數不一致與被拆開的半句。
- **壓縮 PDF 一律保留內嵌字型 (Keep Embedded Fonts in PDF Compression)**：「小檔案」不再移除超過 100 KB 的內嵌字型，避免壓縮後的檔案在沒有該字型的電腦上顯示不同；內容串流精簡改為固定開啟。同步移除 Fluent 介面、經典儀表板與預覽桌面版的「移除嵌入字型」「最佳化 PDF 結構」開關及對應設定鍵，舊設定值與舊呼叫參數（`strip_fonts`、`minify_content`）一律忽略；「小檔案」仍會移除 XMP 中繼資料與頁面縮圖。
- **處理途中找不到檔案改為失敗 (Report Missing Inputs as Failures)**：單檔處理器（壓縮 PDF、Office 轉 PDF 等）遇到處理途中消失的檔案時，不再略過後回報成功（例如壓縮 3 個、中間一個不見卻顯示完成 3 個），改為整批回報失敗並標示「找不到檔案」；逐檔用例預設依例外分類失敗原因。
- **預覽桌面版：繼續暫停的工作前先檢查檔案 (Desktop Preview: Check Files Before Resume)**：按「繼續」時先檢查剩下的檔案，檢查完才移出「待繼續」；部分找不到時提供「只處理其他 N 個」，全部找不到時提供「移除這個工作」；動作在此視窗無法執行時把工作放回「待繼續」，不再無聲遺失。
- **預覽桌面版：暫停的工作不設保留天數 (Desktop Preview: No Retention Setting)**：設定頁拿掉「暫停的工作保留」，「待繼續」的時間欄改為「暫停了 N 天」；「建議新功能」郵件只列副檔名，不再附各類型檔案數量。經典介面的保留天數維持不變，至 4.0 舊介面退場時一併調整。
- **4.0 規劃文件 (4.0 Planning Docs)**：新增桌面端多語系計畫與介面文字寫法規範（用詞表、標點、語系鍵存放規則），總計畫補上從 3.21 到 4.0 的順序表。

## [v3.21.0.0] - 2026-11-19

- **跨平台桌面端全新介面預覽 (Modern Desktop App Preview)**：實作 `Clickra.Desktop` 統一桌面端介面（維持預覽，可使用 `--desktop` 或環境變數 `CLICKRA_DESKTOP=1` 開啟）。提供現代檔案拖放、動作目錄與動作頁、動態選項卡片（支援儲存自訂預設值）、歷史紀錄及設定頁面。
- **PDF 密碼感知與解密整合 (Protection-Aware PDF Decrypt & Restriction Bypass)**：目錄自動識別帶有密碼或列印/複製限制之 PDF，醒目標示解密動作並向使用者說明受限狀態；卡片密碼先試機制，且對於僅限制列印或複製的 PDF 無需密碼即可直接移除限制。
- **視覺化 PDF 分割與多頁放大預覽 (Visual PDF Split Workspace & Full-Area Preview)**：分割頁面縮圖依照 PDF 頁面原始長寬比排版，杜絕拉伸變形；支援雙擊開啟全內容區放大預覽（整頁/符合寬度縮放、線條圖示工具列、Esc 與快捷鍵支援），且在每一頁或每 N 頁模式下亦能即時點選縫隙調整切點。
- **專屬任務工作區與細緻互動體驗 (Focused Task Workspaces & Refined Interactions)**：串接長圖拼接與合併順序調整工作區、批次重新命名即時預覽、Markdown 視覺化範本卡片；支援視窗位置與尺寸記憶、關閉時背景持續轉檔及多檔案命名自適應。
- **確立 4.0 正式版整備清單與版本節奏 (Version Rhythm & 4.0 Release Readiness Checklist)**：本版定位為預覽推進版（v3.21.0.0），啟動器優先順序與正式發布套件暫維持現有穩定介面；同步於規格書訂定邁向 4.0 正式版之 11 項整備清單（多語系、實機驗收、當場解鎖、右鍵精簡視窗、體積裁剪等），確保品質完備後再切換為預設介面。

## [v3.20.2.0] - 2026-11-18

- **修復 Windows PDF 渲染與 WIC 圖片解碼引擎 (Fix Windows PDF Render & WIC Decoder Regression)**：修正自 v3.20.0.0 起因單一 `net8.0` 目標發布導致 Windows 發布版本缺少 `WINDOWS` 前置編譯符號，造成 PDF 轉圖片、列印與分割預覽退化為僅繪製文字層（照片、向量色塊、表格線與架構圖消失）之嚴重回歸。於 `Clickra.CLI` 與 `Clickra.Desktop` 專案檔中針對 Windows 執行時期目標（`-r win-*`）加入條件式 `net8.0-windows10.0.19041.0` TFM 覆蓋，完整恢復系統原生 `Windows.Data.Pdf` 向量光柵化引擎與 WIC 圖片解碼支援。
- **持續整合新增 Windows 桌面目標建置驗證 (CI Windows Desktop Target Matrix Build)**：於 GitHub Actions CI 矩陣中為 `Clickra.Desktop` 增補帶有 `-r win-x64` 的 Windows 專案建置 step（`dotnet build -c Release -r win-x64 -warnaserror`），確保 Windows 專屬 TFM 於 CI 流程中維持常態編譯驗證，並在通用目標與 Windows 目標間建立雙重防護守衛。
- **多平台目標發佈規範與架構邊界澄清 (Clarify Multi-Target Delivery Invariants)**：更正 v3.20.0.0 條目描述：自該版起 CLI 於跨平台發布與 .NET 全域工具中維持單一通用 `net8.0` 目標；本版起僅於 Windows 專屬 NativeAOT 與 MSIX 發布中使用條件式 `net8.0-windows10.0.19041.0`，Linux、macOS 與 .NET 全域工具維持純 `net8.0`，待跨平台 PDFium 與影像引擎就緒後重回單一 TFM。

## [v3.20.1.0] - 2026-11-15

- **Avalonia 11 跨平台桌面應用專案架構 (Avalonia 11 Fluent Desktop Shell)**：落實跨平台新世代第三階段（Avalonia Desktop 介面外框）。建立全新 `src/Clickra.Desktop` 專案，採用 Avalonia 11.2.8 與 NativeAOT 單檔編譯，打造現代頂部三分頁導航（轉檔、歷史、設定）與深淺色自適應介面。
- **動態系統材質與思源黑體向量字型 (Dynamic Mica Backdrop & Embedded Noto Sans TC)**：引進 Windows 11 Mica 雲母微透材質與 macOS AcrylicBlur 模糊材質，於實體區塊維持實心底色以保障對比度；內嵌 Google Noto Sans TC（Regular 與 SemiBold，OFL 1.1）字型子集，徹底杜絕跨平台 CJK 缺字與渲染歧異。
- **流暢微動效與平滑進入動畫 (Smooth Micro-Interactions & Reduced-Motion Detection)**：全面配置 0.1 秒按鈕與清單微動效；於 `Motion.cs` 實踐方向性左右滑入分頁切換與箭頭旋轉，並主動監聽系統「減少動態效果」設定以滿足無障礙與效能體驗。
- **單一啟動路由器桌面支援與 MSIX 打包整合 (Packaged Desktop Routing & MSIX Layout Integration)**：於 `ClickraLauncher.exe` 擴充 `TryLaunchDesktop` 原生路由，確保 Windows MSIX 套件與開始功能表原生啟動新版桌面主程式；同步將 Avalonia 桌面與執行時期相依整合至 `build_msix.ps1` 與 `reinstall_msix.ps1` 本地驗證產線。
- **跨平台桌面架構防線與規格命名防護 (Universal Desktop Architecture & Contract Guards)**：於測試套件新增 `TestSuite.DesktopArchitecture.cs`（守衛總數增至 99 項），全面防護 Avalonia 11、NativeAOT、專案依賴單向性，以及禁止過時 `Clickra.App` 歷史命名回流。

## [v3.20.0.0] - 2026-11-12

- **跨平台通用 CLI 與 .NET Global Tool 發布 (Universal CLI & .NET Tool Distribution)**：落實跨平台新世代第二階段（Universal CLI）。配置 `PackAsTool` 產出官方 `Clickra` .NET 全域工具，全平台開發者僅需一行 `dotnet tool install -g Clickra --add-source https://nuget.pkg.github.com/Youchenjiang/index.json` 即可直接在終端使用 `clickra`。
- **Core 多目標與 CLI 跨平台解耦架構 (Core Multi-Targeting & CLI Cross-Platform Decoupling)**：將 `Clickra.Core` 升級為支援 `net8.0;net8.0-windows10.0.19041.0` 多目標編譯，CLI 則採單一 `net8.0` 目標以支援跨平台工具封裝；在 `WicImageHelper`、`PdfToImageProcessor` 與 `PdfPageThumbnailRenderer` 中透過 `#if WINDOWS` 安全隔離 WinRT 與 WIC API，確保純 `net8.0` 環境下零編譯錯誤與警告。
- **GitHub Actions 跨平台 NativeAOT 矩陣與發布自動化 (Cross-Platform Matrix & Release CI)**：在 `ci.yml` 新增 Linux (x64) 與 macOS (ARM64) NativeAOT 原生編譯與 .NET Tool 封裝驗證；在 `release.yml` 實現發布時自動打包 `clickra-cli-linux-x64.tar.gz`、`clickra-cli-osx-arm64.tar.gz`、`clickra-cli-win-x64.zip` 上傳至 GitHub Release Assets，並自動推送 NuGet 套件至 GitHub Packages。
- **通用套件與多平台契約架構守衛 (Universal Package Architectural Guards)**：於測試套件新增 `TestSuite.UniversalPackage.cs`（守衛總數提升至 97 項），全面防護 Core/CLI 多目標定義、.NET Tool 指令命名與授權規範、CI/Release 跨平台工作流程一致性與 WinRT 前置編譯器防護。

## [v3.19.10.0] - 2026-11-12

- **CLI 無頭終端模式解耦 (CLI Headless Execution Decoupling)**：落實跨平台新世代第二階段（Universal CLI）。新增 `--headless` 指令選項，在非 Windows 系統預設啟用靜默無頭模式；將 Win32 DPI 感知、父進程終端附加、ProgressWindow 視窗訊息循環等 Windows 專有 API 封裝並加上 `OperatingSystem.IsWindows()` 守護，非 Windows 平台安全平移至終端執行。
- **跨平台 ANSI 彩色終端進度條 (Cross-Platform Rich ANSI Terminal Progress)**：升級 `WriteConsoleProgress`，在互動式終端下提供 ANSI 彩色標籤、Unicode 平滑進度方塊（`█`/`░`）與即時百分比反饋；在管道重導向或 CI 環境中平滑切換至單行里程碑輸出，並全面連通 `RunQuietUseCase` 轉檔進度。
- **平台環境與轉檔引擎診斷 (Platform & Engine Diagnostics)**：新增 `--info` 與 `--diagnostics` 命令，完整輸出作業系統、CPU 架構、.NET 執行時期版本，並經由 Presentation 邊界安全查詢 Microsoft Office COM 與 LibreOffice 轉檔引擎之就緒狀態與安裝路徑。
- **PR 審查驗證工具鏈強化 (PR Verification Tooling Hardening)**：在 `scripts/pr_verification.py` 中導入正面審查樣式比對 (`clean_pattern`)，根治審查機器人（如 LlamaPReview）留下「No blocking issues found」時被誤判為存在未處理問題之誤報問題。

## [v3.19.9.0] - 2026-11-12

- **Office 轉檔引擎策略模式解耦 (Office Conversion Strategy Abstraction)**：落實跨平台新世代第一階段（Core 解耦）。抽取 `IOfficeConversionStrategy` 契約介面，將 Office 轉檔能力劃分為 `LibreOfficeConversionStrategy`（跨平台無頭 CLI）與 `MicrosoftOfficeConversionStrategy`（Windows COM 自動化），解除歷史上各處理器對 Windows PowerShell COM 的直接綁定。
- **策略解析與平滑回退調度器 (Office Conversion Strategy Resolver & Smooth Fallback)**：引入 `OfficeConversionStrategyResolver` 統一調度轉檔策略。在非 Windows 系統或無 Office 環境自動採用 LibreOffice 無頭轉檔；在 Windows 系統發生 COM 可恢復崩潰時自動平滑回退至 LibreOffice，保障批次轉檔穩定性。
- **處理器層解耦與可靠性測試套件 (Processor Decoupling & Reliability Test Suite)**：重構 `WordToPdfProcessor`、`ExcelToPdfProcessor` 與 `PptToPdfProcessor` 統一經由策略調度器執行；於測試套件新增 `FakeOfficeStrategy` 驗證路由與自動回退邏輯，達成 100% 綠燈與零破壞性回歸。

## [v3.19.8.0] - 2026-11-11

- **跨平台字型探測與回退抽象 (Cross-Platform Font Discovery & Fallback Abstraction)**：落實跨平台新世代第一階段（Core 解耦）。新增 `PlatformFontResolver`，將硬編碼之 `C:\Windows\Fonts` 依賴解耦為支援 Windows、Linux（`/usr/share/fonts`、`~/.local/share/fonts`）與 macOS（`/Library/Fonts`、`~/Library/Fonts`）之多路徑探測機制，並支援 `CLICKRA_FONTS_DIR` 容器與無頭環境字型注入。
- **Office 轉檔引擎跨平台調用與環境自適應 (Cross-Platform LibreOffice Invocation & Engine Safety)**：重構 `LibreOfficeHelper` 與 `OfficeEngineDetector`，自動適配各平台可執行檔名稱（Windows `soffice.exe` / Unix `soffice`）與 Unix 安裝路徑（`/usr/bin/soffice`、`/Applications/LibreOffice.app`），安全隔離 Windows 專有 Win32 Registry 與 kernel32 `SetErrorMode`，確保非 Windows 平台平滑自適應。
- **跨平台路徑與字型偵測單元測試 (Cross-Platform Discovery Unit Tests)**：新增跨平台字型目錄探測、回退字型解析、以及無 COM 環境下 Office 引擎自適應測試，保證全平台安全回退與零破壞性回歸。

## [v3.19.7.0] - 2026-11-11

- **PDF 縮圖與預覽契約純化 (PDF Thumbnail & Preview Query Contracts)**：落實核心解耦與架構債務清理（根治 E3、C2、E9 技術債）。建立 `PdfPageThumbnailQuery` 與 `PdfPrintPreviewQuery` 應用層查詢邊界，並由 `VisualSplitModel.RenderPage` 統一提供畫面預覽點，徹底終結 Win32 與 WinUI 畫面端直接穿透呼叫底層繪圖類別 `PdfPageThumbnailRenderer` 之架構違規。
- **UI 字型選擇與紙張維度模型解耦 (UI Font Selector & Paper Dimension Isolation)**：將語言字型選取抽離至 `LocalizedUiFontSelector`，使排版與底層點陣圖渲染分離；將 `PaperSizeRegistry` 與 `PaperDimension` 提升至 `Pdf.Print.Application`，消除畫面端對 `Print.Processing` 的直接依賴。
- **畫面端禁絕底層繪圖架構守衛 (Presentation Renderer Boundary Guard)**：於架構測試新增 `TestPresentationDoesNotDependOnRawPdfPageThumbnailRenderer`（守衛總數增至 94 項），靜態斷言 CLI 與 Fluent 介面絕無直連底層渲染實作，全面結清架構清單之所有殘留債務。

## [v3.19.6.0] - 2026-11-11

- **L0 入口單一啟動路由器重構 (Unified L0 Launcher Router)**：落實核心解耦與模組標準化 Phase 7（根治 B2 技術債）。確立 `ClickraLauncher.exe` 為全專案唯一的 L0 UI 啟動與派送路由器，支援 MSIX 打包 COM 啟動與本機開發非打包啟動；當回退至原生 Win32 Dashboard 時注入 `CLICKRA_LAUNCHER_ROUTED=1` 環境標記，徹底杜絕各入口各自為政與重複嘗試。
- **消除 CLI 與 Shell 端重複啟動邏輯與延遲 (Eliminate Duplicate Routing in CLI & Shell)**：重構 `ClickraStartup.cs`，移除 90 餘行冗餘之 Win32 註冊表掃描與 `LoadLibraryExW` 執行階段探測；同步重構 `ClickraShell/ComMethods.cs`，移除繞過啟動路由器直連 Fluent 的分支，所有右鍵操作統一委派至 `ClickraLauncher`。
- **單一啟動來源架構防禦守門 (Single-Sourced Launcher Routing Architectural Guard)**：於架構測試新增 `TestLauncherRoutingIsSingleSourced`（守衛總數增至 93 項），靜態斷言 `ClickraStartup.cs` 與 `ClickraShell` 絕無私有 Fluent 偵測與啟動分支，永久保證 L0 啟動派送的單一來源原則。

## [v3.19.5.0] - 2026-11-11

- **儲存層單向解耦與資料契約純化 (Storage Contracts Decoupling & Pure Data Records)**：落實核心解耦與模組標準化 Phase 6（根治 E7 循環相依債務）。將儲存層共用之資料結構與列舉（`ConversionStatus`、`StorageTaskReasons`、`HistoryEntry`、`CompleteTaskRequest`、`ResumedTaskInfo`、`ParkedRetentionInfo`、`TaskFileData`、`LegacyActiveRecordCompletion`）抽離至獨立契約檔案 `TaskRecords.cs`，消除 `ClickraStorage`、`TaskRecordStore` 與 `LegacyActiveRecordStore` 之間的雙向相依。
- **純粹資料契約架構防禦守門 (Pure Data Contract Architectural Guard)**：於架構邊界測試強化驗證，嚴格守護 `TaskRecords.cs` 為 100% 零 I/O、零互斥鎖（`File.`、`Directory.`、`RunWithMutex`、`System.IO`）之純淨資料契約，確保底層持久化邏輯與上層契約徹底單向解耦。

## [v3.19.4.0] - 2026-11-10

- **兩層領域分類重構與對稱子模組標準化 (Two-Tier Domain Taxonomy & Symmetrical Sub-modules)**：徹底落實模組架構統一憲章 Phase 5 收尾階段。將核心模組收斂至五大一級領域：`Doc/` (Word, Excel, Ppt, Markdown, Shared)、`File/` (BatchRename)、`Img/` (Compression, FormatConvert, Merge, Stitch, ToPdf, Shared)、`Pdf/` (Compression, Decrypt, Merge, Print, Split, ToImage, Translation) 與 `Sys/` (HistoryTasks, Settings)。
- **三道機械化架構防線 (Three Defense Lines Architecture Guards)**：新增自動化 CI 架構防禦守門：
  - 防線一（領域根層純淨）：一級領域根目錄嚴禁散落 `.cs` 原始碼，只能存放子模組目錄。
  - 防線二（領域共用封裝與隔離）：`Shared/` 子目錄嚴禁實作 `IConversionUseCase`，跨領域嚴禁跨層依賴外領域之 `Shared` 底層。
  - 防線三（功能子模組 100% 對稱）：非 `Shared/` 的功能子模組嚴格對齊 `Application/`、`Processing/` 黃金結構，且各有專屬 UseCase 實作。

## [v3.19.3.0] - 2026-11-10

- **畫面端硬編碼指令禁絕 Roslyn AST 守衛 (Presentation Hardcoded Command Elimination Guard)**：落實模組化統一實施憲章之機制四（Guard 4）。於測試套件引入 Roslyn C# 語法分析器，全面掃描全專案畫面端代碼（Clickra.Fluent、Clickra.CLI/Dashboard、Clickra.CLI/Progress、Clickra.Core/Presentation 及各模組 Presentation），嚴格禁止任何針對具體指令 ID 的硬編碼條件分支（`==`、`!=`、`.Equals(...)`、`switch` 語句、`switch` 表達式及 `is` 模式比對），強制落實前端 100% 盲盒多型架構。
- **工作區相容性檢查重構 (Convert Workspace Compatibility Cleanup)**：重構 `ConvertWorkspaceController.IsCommandCompatible`，移除遺留之 `BatchRenameCommand` 直接比對分支，統一委派至 `IsKnownCommand` 多型宣告。

## [v3.19.2.0] - 2026-11-10

- **模組黃金標準目錄標準化 (Module Structure Standardization)**：落實模組化統一實施憲章之機制三（根治 E6/E8 技術債）。將 PdfTranslation 歷史過渡目錄 Execution/ 徹底消除，PdfTranslateProcessor 歸位至 Processing/，達成全專案 13 個核心模組在子目錄結構（Application/、Processing/、Domain/、Presentation/、Infrastructure/）上的 100% 黃金標準對齊。
- **架構邊界目錄白名單硬性守門 (Module Directory Whitelist Architectural Guard)**：於架構測試新增目錄白名單驗證，嚴格禁止任何模組目錄建立未獲授權之私有子資料夾（如 Execution/），防止架構侵蝕與目錄結構退化。
- **Options 配置放置與分層穿透防護守門 (Options Placement & Layer Leakage Guard)**：新增自動化架構守門，強制所有 *Options.cs 只能駐留在 Application/（防止 E4 技術債），並防護展示層直接穿透引用底層 *.Processing 處理器。

## [v3.19.1.0] - 2026-11-09

- **單一執行管線歸一 (Single Pipeline Engine Unification)**：徹底落實模組化統一實施憲章之機制二（根治 D1 技術債）。將散落在 CLI 與 Native 適配層中批次命名等用例之獨立執行邏輯，全數收斂至核心層 `ConversionExecutionService.Execute` 單一執行管線。
- **批次命名生命週期整合 (Batch Rename Task Lifecycle Integration)**：將 `BatchRenameUseCase` 執行路徑對齊 `ConversionUseCaseBase` 之 `StartExecution` 與生命週期狀態轉換，統一回報進度、任務標識與取消狀態。
- **架構邊界單一執行擁有者守門 (Single Execution Owner Guard)**：於架構邊界測試新增 `TestBatchRenameWorkflowHasSingleExecutionOwner`，防止展示層與 CLI 繞過 `ConversionExecutionService` 私自呼叫底層執行器。

## [v3.19.0.0] - 2026-11-09

- **用例自宣告契約架構重構 (Polymorphic Self-Declaration Contracts)**：依據模組化統一宣言消除 GUI、CLI 與適配層中針對轉換命令的硬編碼分支邏輯；於 `IConversionUseCase` 引入 `RequiredInputType`、`Capabilities`、`GeneratesHistoryTask` 與 `AcceptsAllFileExtensions` 自宣告屬性，實現轉檔用例的自我描述與多型派送。
- **批次命名用例標準化 (Batch Rename Use Case Standardization)**：將批次命名重構為標準化 `IConversionUseCase` 並註冊至核心用例目錄，無縫整合用例生命週期與架構隔離守門，支援事務性更名與取消回滾機制。
- **轉檔工作區萬用副檔名支援 (Unrestricted Extension File Picker)**：針對自宣告支援所有副檔名的用例（如批次命名），檔案選取器支援選取任意副檔名文件，不再受限於預設文件副檔名清單。

## [v3.18.0.0] - 2026-11-05

- **資料夾與檔案批次命名 (Folder & File Batch Renaming)**：推出 `[F2-21]` 批次命名核心規則引擎與 CLI 工具（`Clickra batch-rename`），支援自訂流水號與補零、前後綴、正則與字串尋找取代、日期時間戳插入、大小寫轉換、副檔名修改、Windows 保留字元與裝置名稱安全過濾，以及雙階段 GUID 循環安全交換更名（`A ⇄ B`）。
- **Windows 檔案總管智慧選單整合 (Smart Context Menu Integration)**：檔案總管右鍵選單新增「批次命名」操作，採用智慧選取閾值策略 — 選取單一不支援檔案時完全隱藏 Clickra 選單，選取 2 個以上檔案時即時提供批次命名入口。
- **儀表板「檔案整理」分組整合 (Dashboard Convert Workspace Integration)**：於 Dashboard 轉檔區全新劃分「檔案整理 (File Organization)」分組，提供無縫的拖曳選取、卡片選取與批次命名發起介面。
- **原生進度視窗自適應雙欄介面 (Responsive Modern Controls & Live Preview)**：在原生 `ProgressWindow` 中無縫整合可自適應縮放的雙欄幾何排版，提供現代化深色 UI 控制項與即時雙欄檔名預覽，支援 Enter 立即執行更名。

## [v3.17.0.0] - 2026-11-04

- **PDF 轉圖片功能 (PDF to Images)**：全新推出 PDF 逐頁轉為圖片功能 (`pdf2img`)，支援將多頁 PDF 文件批次轉換為高品質 PNG 影像序列，並無縫整合至 Windows Explorer 右鍵選單與 Fluent UI 儀表板。
- **原生 Direct2D / WIC 渲染架構 (Native Direct2D Rendering Engine)**：採用純原生 Windows Direct2D 與 WIC API 渲染，維持 NativeAOT 極致效能與零肥大外部相依性。
- **轉換命令三重安全防線 (Conversion Execution Safeguards)**：
  - 新增架構守門測試 (`TestConvertCommandExecutionCoverage`)，強制 100% 覆蓋所有 21 項轉換命令在 Adapter 與 UseCase 目錄的註冊。
  - `NativeConversionExecutionAdapter` 加入自動兜底查表機制，防止未來新功能遺漏接合。
  - 建立新增轉換命令標準作業程序（SOP）與查核清單 (`docs/development/new_command_checklist.md`)。

## [v3.16.5.0] - 2026-11-03

- **Windows 檔案總管右鍵選單語境感知文案統一 (Context-Aware Shell Menu Phrasing)**：全面重構 5 國語言（繁中、簡中、英文、日文、韓文）右鍵選單標籤；去除「Word 轉 PDF」、「圖片轉 PDF」等冗餘來源前綴，統一採用語境感知動詞短語（如「轉為 PDF」、「轉為圖片」、「合併」、「壓縮」、「分割」），大幅提升右鍵操作清爽度與語意一致性。

## [v3.16.4.0] - 2026-11-03

- **修復 MSIX 安裝包缺失應用程式圖示 (Fix Missing App & Menu Icons in MSIX Package)**：修復 Release CI 建置在獨立環境打包 MSIX 時未執行圖示生成管線，導致安裝後圖示缺失的問題；打包腳本加入圖示自癒補編與完整性嚴格斷言。
- **強化發布預檢與分支前綴版本守門 (Strict Preflight Branch & Release Bump Enforcement)**：在 `pr_preflight.py` 預檢工具中將 `hotfix/` 與 `release/` 分支前綴、PR Labels 以及發布工作流變更納入強制版本遞增判斷，確保發布版本與修復更新不再遺漏版本升級。

## [v3.16.3.0] - 2026-11-03

- **現代化 Fluent 2 原生向量圖示系統 (Modern Fluent 2 Vector Icon System)**：全面重構儀表板與右鍵選單功能圖示，以原生 GDI+ 幾何向量路徑（SVG 規範）繪製，支援 16px 至 256px 全尺寸抗鋸齒渲染與任意 DPI 縮放；統一紙張、折角、箭頭與微光（Glow）視覺語彙。
- **純輸入來源驅動色彩規範 (100% Source-Driven Color Governance)**：嚴格依據輸入來源檔案類型決定品牌色彩，徹底消除目標格式與分類混色；將 PDF 規範為深石墨藍灰（Slate Blue-Grey, `#475569`），PowerPoint 規範為亮橘色（Fluent Orange, `#D83B01`），通過嚴格 CI 架構守衛測試。
- **卡片文案與群組標題精煉對齊 (Unified Action Cards & Group Labels)**：格式轉換卡片全面統一採用箭頭表示法（如 `Word → PDF`、`MD → PDF`、`圖片 → PNG`），動作卡片標準化為動詞+名詞語法（`合併圖片`、`拼接圖片`、`翻譯 PDF`、`解密 PDF`）；四大功能群組重整為四字精煉標題（格式轉換、合併分割、檔案壓縮、實用工具），繁簡英日韓五國語言同步對齊。
- **自動化圖示生成管線 (Automated Vector Icon Generation Pipeline)**：新增 `IconGen` 工具專案與 `generate_shell_menu_icons.ps1` 腳本，直接將 SVG 規格編譯為多尺寸 ICO/PNG 資產，達成圖示生成零手動介入。

## [v3.16.2.0] - 2026-11-01

- **自動化發佈與 CI Release Tag 整合 (Automated Tagging & Release CI)**：PR 合併至 `main` 且偵測到新版本時，CI 工作流程將自動建立並推送 Git Release Tag（`vX.X.X.X`），並自動觸發 GitHub Release 建置與發佈流程，大幅降低發布維護成本。
- **發佈預檢版本鎖步與發佈防護 (Strict Preflight Version Bump Lockstep)**：強化本機 `pr_preflight.py` 治理機制，針對觸及核心程式碼或封裝資源之 PR，強制檢查發佈版本是否已從遠端既有 Tag 遞增，並鎖步驗證 MSIX 清單、版本日誌與 5 國語言商店資訊。
- **MSIX 清單與專案版本一致性守護 (MSIX Manifest & Build Props Architecture Guard)**：新增自動化架構守護測試，確保 `Directory.Build.props`、MSIX 清單與 Fluent 清單之版本號永遠維持嚴格一致，杜絕版本遺漏或分歧。

## [v3.16.1.0] - 2026-10-31

- **PDF 列印方向控制 (Print Orientation Controls)**：新增直向、橫向與自動方向切換按鈕，CLI 支援 `--orientation <auto|portrait|landscape>` 旗標；徹底解決橫向簡報或寬版頁面強制擠壓為直向的排版變形問題。
- **等比例自適應縮放與安全邊距 (Aspect-Preserving Scaling & Safe Margins)**：繪製時維持原始頁面寬高比，預覽畫面與實體列印皆套用 3% 內縮邊距，達成所見即所得並杜絕印表機硬體邊緣裁切。
- **印表機 DEVMODE 橫向初始化 (DEVMODE Landscape Initialization)**：在文件列印啟動時即預先配置印表機橫向設定，確保 HP、Canon 等各廠牌實體印表機驅動程式皆能精確套用頁面方向。
- **旋轉頁面智慧識別 (Rotated Page Detection)**：自動辨讀 PDF 內嵌旋轉視角標記（90° / 270°），依旋轉後實際視覺尺寸決定版面方向與預覽縮圖。

## [v3.16.0.0] - 2026-10-31

- **PDF 直接串流列印與雙面選項 (Direct PDF Printing & Duplex Controls)**：支援從 CLI (`print-pdf`) 與 Windows 檔案總管右鍵選單直接列印 PDF；串流引擎直接以 GDI+ PrintDocument 發送至 Windows Print Spooler，不建立暫存磁碟檔案，具備單面/長邊翻頁/短邊翻頁雙面設定與紙張規格自動偵測。
- **原生深色列印設定視窗與即時預覽 (Native Print Dialog & Live Preview)**：提供純向量深色 Win32 列印對話框，具備即時預覽卡片、紙張長寬比規格標籤、頁面巡覽、全螢幕燈箱高解析放大拖曳與份數快速加減。
- **自適應排版與對比增強 (Page Fit & Contrast Enhancement)**：支援「符合紙張大小」自動等比縮放居中，以及「加深字跡與增強對比」灰階直方圖動態等化處理，大幅提升列印清晰度與暗部易讀性。
- **五國語言在地化與選單圖示整合 (Locales & Shell Menu Integration)**：完成繁體中文、簡體中文、英文、日文、韓文之列印設定介面字典，並整合 Explorer 右鍵選單專屬高解析度多尺寸圖示資產。

## [v3.15.0.0] - 2026-10-30

- **自定義 AI 論文翻譯引擎 (Custom AI Paper Translator)**：支援 OpenAI 相容 API 規格之雲端模型（包含 Google Gemini API 與自建 LLM），可自訂 API 端點與模型名稱，並提供金鑰安全遮罩、動態文字設定控制項與單次請求覆蓋能力。
- **加密 PDF 安全防護與快速解密 (Encrypted PDF Guard & Decryption)**：轉檔前自動偵測加密狀態，防護非預期覆寫；視覺化 PDF 分割器全面支援加密預覽與記憶體安全密碼解鎖。
- **原生 Win32 向量對話框與無障礙支援 (Native Dialogs & A11y)**：全面取代系統 MessageBox，以純 GDI+ 向量繪製深色主題對話框（確認、警示、提示、密碼輸入），具備流暢鍵盤巡覽與 UI Automation 無障礙名稱。
- **五國語言嵌入式架構 (Embedded Locale JSON)**：將語系字典抽離為嵌入式 JSON 資源，完整支援繁體中文、簡體中文、英文、日文、韓文五國語言，顯著降低 NativeAOT 記憶體開銷。
- **核心用例架構重組 (Conversion Use Cases Migration)**：全面淘汰舊版 Runner，PDF、圖片、Office 文書與 Markdown 轉換統一由 `IConversionUseCase` 目錄管理，轉換發起時進行不可變設定快照。
- **翻譯強韌度與配額退避 (Translation Rate Limits & Retries)**：支援 HTTP 429 配額超限自動重試、Google 驗證頁面識別與 MyMemory 語言與文字腳本推斷，長篇翻譯更穩定。
- **原生排版與高 DPI 命中優化 (High-DPI Layout & Visual Splitter)**：修復 Win32 Dashboard 在 150%/200% 縮放下下拉選單錯位與底部吸附欄命中問題，修復視覺化 PDF 分割器縮圖與燈箱縮放。
- **平行化建置與工程治理 (Parallel CI & PR Governance)**：NativeAOT 建置全面平行化，CI 時間縮減 40% 以上；導入統一 `pr_tool.py` 治理工具，落實嚴格架構守門與審查清單防護。
- **Microsoft Store 清單現代化 (Store Listings Polish)**：消除全形縮排與過濾括號 Bug，改採流暢兩段式簡練敘述，並完整揭露 Office 雙引擎與網路翻譯行為。

## [v3.14.0.0] - 2026-10-09

- **Markdown 文件轉換 (Markdown → PDF / Word)**：新增 Markdown 轉 PDF 與 Word，支援標題、清單、引用、程式碼區塊、表格、連結與本機圖片，並整合 CLI、Native Dashboard、Fluent 與 Explorer 右鍵選單。
- **共用文件樣式與 Word 範本 (Shared Layout / Word Template)**：提供 Default、Minimal、Academic 內建樣式，並可匯入 DOCX 作為 PDF 與 Word 共用的排版來源；範本會在轉換前重新驗證，遠端 Markdown 圖片維持不下載的 local-first 行為。
- **圖片右鍵工作流程補齊 (Image Context Menu Parity)**：Explorer 右鍵選單補齊 PNG、JPG、WebP、GIF、HEIC 格式轉換與圖片壓縮，並加入一致性 guard，避免已註冊的圖片命令日後從 Shell 遺漏。

## [v3.13.1.0] - 2026-10-05

- **轉換與設定版面精簡 (Responsive Workspace Polish)**：NativeAOT Convert / Settings 與 Fluent Convert 重新整理成更緊湊的響應式版面，在 200% DPI 等高縮放環境下減少不必要捲動與留白，並讓下拉選單的繪製、命中與互動位置保持一致。
- **設定範圍更清楚 (Settings Scope Cleanup)**：NativeAOT Settings 不再提供屬於單次轉換流程的圖片壓縮全域設定；PDF 壓縮仍保留在 Settings，尚未有正式發行路徑的 Fluent add-on 入口也暫時隱藏。
- **Windows Shell / MSIX 相容性 (Shell / MSIX Reliability)**：補齊 Explorer 所需的 unplated 多尺寸圖示資產，重新安裝工具改以精確套件 identity 鎖定 Clickra，並強化 Shell command registry 與 UI 命令的一致性驗證。

## [v3.13.0.0] - 2026-10-04

- **暫存任務續跑與保留控制 (Parked Task Resume / Retention Controls)**：Native Dashboard 與 Fluent History 現在可直接續跑或取消暫存轉換，並以共用 Core preflight 保留原 task identity、輸入清單與續跑索引；每個暫存任務也可獨立延長、縮短或重設保留期限。
- **歷史狀態與版面單一來源 (Shared History Feed / Layout)**：歷史狀態文字、檔案摘要、保留期限、警示狀態與 Native Dashboard 幾何配置移至共用 Core model，降低兩套 UI 對同一任務顯示不一致的風險。
- **PDF 壓縮設定分組 (PDF Compression Settings Groups)**：Native Dashboard 與 Fluent Settings 新增一致的圖片與其他最佳化分組標題，讓壓縮選項更容易理解與瀏覽。
- **MSIX 在地化資源 (Localized MSIX Resources)**：套件 DisplayName / Description 改由五語系 `ms-resource` 解析，打包流程會建立並驗證 `resources.pri`，讓安裝後的 Windows 套件資訊能正確套用語系。
- **產品圖示更新 (Product Icon Refresh)**：導入 A1 system identity 與 A3 Store-facing branding 的正式資產分工，更新 Fluent、Shell、MSIX 與 Windows 多尺寸 ICO，並以 CI/pre-push gate 驗證尺寸、alpha、ICO frame 與角色 wiring。

## [v3.12.0.0] - 2026-10-03

- **設定平台現代化 (Settings Platform Modernization)**：Core 新增集中式 `SettingDescriptor` / `SettingPageRegistry`，統一定義設定項目的標題、說明、控制項種類、選項與數值範圍，降低 Native Dashboard 與 Fluent Settings 的規格漂移。
- **描述器驅動設定介面 (Descriptor-driven Settings UI)**：Native Dashboard 與 Fluent Settings 會從共用 registry 自動產生支援的設定控制項，新設定不再需要在兩套介面重複維護相同 metadata。
- **跨執行中程序即時同步 (Live Settings Synchronization)**：設定檔變更會安全刷新共用 cache，並透過 `SettingsReloaded` 讓其他正在執行的 Clickra UI 即時更新設定值與相關文字。
- **數值設定邊界一致性 (Numeric Settings Bounds)**：數值與滑桿設定共用 Core 宣告的範圍、預設值與 clamp 規則，並補強步進溢位保護與 UI 邊界 guard。

## [v3.11.1.0] - 2026-10-02

- **進度與分割器介面一致性 (Progress / Splitter UI Parity)**：Visual PDF Splitter 與 Progress Window 補齊五語系文字、邊界行為與 task-progress 對齊，降低 Native / Fluent / Shell 之間的顯示與操作差異。
- **系統匣還原與取消控制 (Tray Restore / Cancel Controls)**：進度視窗最小化到系統匣後，可從右鍵選單直接還原或取消目前轉換，並保留左鍵快速還原行為。
- **向量圖示與無障礙名稱 (Vector Icons / Accessibility)**：進度狀態、分割器導覽與縮放控制改用共用向量圖示，避免字型 glyph 差異，同時為 Fluent icon-only controls 保留在地化 UI Automation 名稱。
- **暫存任務到期可視性 (Parked Retention Visibility)**：Native Dashboard 會顯示暫存任務的剩餘保留時間、即將到期警示、檔案索引與停止原因，狹窄版面也會避免文字覆蓋 retention 標籤。
- **發佈與 Store 驗證可靠性 (Release / Store Reliability)**：發佈簽章流程改為 provider-neutral fail-closed，並新增已發布 Store 套件的公開解析、Microsoft delivery 驗證與 GitHub Release reconciliation 路徑。

## [v3.11.0.0] - 2026-09-29

- **LibreOffice 既有安裝納管 (LibreOffice Adoption)**：Native Dashboard 與 Fluent Settings 現在可將符合條件的既有系統 LibreOffice 明確交由 Clickra 管理，不必重新安裝才能使用 Clickra 的更新與解除安裝流程。
- **可驗證的管理身分 (Verified Management Identity)**：Clickra 會將管理權綁定到唯一可驗證的 MSI ProductCode 與 soffice.exe 系統路徑，只有目前身分仍完全一致時才允許 Clickra 執行解除安裝。
- **模糊安裝狀態 Fail-closed (Ambiguous Install Fail-closed)**：若同時存在 32/64 位元系統安裝、找不到唯一 MSI 身分、路徑不一致或安裝已被替換，Clickra 會保留 LibreOffice 並拒絕取得或使用解除安裝管理權。
- **管理狀態與同意提示 (Management Status & Consent)**：五語系介面新增納管確認、成功、外部安裝與管理身分無法驗證提示，讓使用者清楚知道哪些 LibreOffice 由 Clickra 管理、哪些仍由 Windows 管理。

## [v3.10.0.0] - 2026-09-28

- **警告零容忍建置 (Warning-free Builds)**：產品專案與測試統一啟用 warnings-as-errors，CI 與 pre-push gate 會在發佈前阻擋新的編譯警告。
- **測試產物隔離與清理 (Test Artifact Isolation)**：測試資料改存於使用者私有的 Clickra TestRuns 目錄，並加入可驗證的 stale-artifact 清理流程，避免共用暫存目錄與舊測試產物干擾。
- **暫存任務保留控制 (Parked Task Retention Controls)**：Native Dashboard 新增 0–365 天的暫存任務保留設定、stepper 與常用預設，並與 Fluent 共用設定登錄的預設值與最大值。
- **到期狀態與提醒 (Retention Expiration Alerts)**：Fluent History 會顯示暫存任務剩餘保留時間、即將到期與已到期狀態，並以五語系警示提示使用者及時繼續或取消任務。
- **保留期限一致性 (Retention Boundary Consistency)**：Core、Native Dashboard 與 Fluent 共用相同的最大保留天數與嚴格少於 24 小時的即將到期邊界，避免不同介面產生不一致判定。

## [v3.9.0.0] - 2026-09-28

- **CLI 多語系支援 (CLI Localization)**：命令列介面的說明、狀態與錯誤訊息擴充為繁體中文、簡體中文、英文、日文與韓文，並以共用 Core localization 資源維持一致。
- **診斷郵件在地化 (Diagnostics Email Localization)**：診斷郵件的主旨與內容會依目前語系產生對應文字，降低跨語系支援時的理解成本。
- **系統匣與視覺分割器在地化 (Tray / Visual Splitter Localization)**：系統匣提示、還原操作與 Visual PDF Splitter 的按鈕、區段、頁數與預覽標籤全面改用共用翻譯資源。
- **翻譯完整性檢查 (Translation Gap Diagnostics)**：新增缺漏翻譯偵測、分語系報告與完整字典 parity 測試，避免新增功能只補到部分語言。
- **發佈可靠性 (Release Reliability)**：GitHub Release 建立流程與 public PR governance 進一步收斂，降低 release target 與公開分支歷史被誤操作的風險。

## [v3.8.1.0] - 2026-09-27

- **LibreOffice 安裝所有權保護 (LibreOffice Ownership Safety)**：Clickra 只會移除自己安裝與管理的 LibreOffice；偵測到使用者自行安裝的 LibreOffice 時會保留原安裝並顯示對應提示。
- **設定登錄集中化 (Settings Registry Consolidation)**：Core、原生介面與 Fluent 介面統一使用共享設定鍵、預設值與 ownership helpers，降低不同介面之間的設定漂移。
- **PDF 壓縮三段預設 (PDF Compression Presets)**：PDF 壓縮滑桿統一為 Small、Balanced、High Quality 三個明確位置；舊版儲存的第 4 段 High 設定會自動保留為新的 High 預設，不會降級成 Balanced。
- **設定檔清理 (Settings Cleanup)**：載入設定時會移除已退役的 PDF 壓縮鍵，同時保留所有有效設定，避免舊設定長期殘留造成行為不一致。
- **發佈與維護可靠性 (Release / Maintenance Reliability)**：CI、安全掃描、Store submission verification 與文件權威邊界進一步收斂，降低發布與後續維護時的狀態誤判。

## [v3.8.0.0] - 2026-09-26

- **圖片格式轉換 (Image Format Conversion)**：新增 `img-to-png`、`img-to-jpg`、`img-to-webp`、`img-to-gif` 與 `img-to-heic`，並透過 shared Core registry/runner 同步提供給 legacy CLI、Native dashboard/progress 與 Fluent UI。
- **內建 WebP runtime (Bundled WebP Runtime)**：WebP 編碼與解碼改由隨應用程式封裝的 Imazen.WebP/libwebp 提供，不再依賴 Microsoft Store 的 WebP codec。
- **HEIC/HEIF fail-closed 檢查 (HEIC/HEIF Safety)**：系統缺少必要的 HEIF/HEIC decoder 或 encoder 時會顯示在地化錯誤並停止；`.heic`、`.heif`、`.hif` 輸入皆套用一致的 preflight。
- **輸出路徑安全 (Output Safety)**：轉換前拒絕同格式輸入、不支援的目標格式與重複輸出碰撞，並讓 CLI / Native flow 正確處理明確指定的輸出資料夾與失敗 exit code。

## [v3.7.3.0] - 2026-09-25

- **Headless CLI 錯誤碼 (Headless CLI Exit Codes)**：命令派送拋出例外時會將 process exit code 設為 `1`，讓 scripts、CI 與排程工作可靠辨識轉換失敗；成功命令（例如 `--version`）仍維持 exit code `0`。

## [v3.7.2.0] - 2026-09-25

- **Office 引擎可靠性 (Office Engine Reliability)**：Office readiness 改以 `CLSIDFromProgID` 檢查 COM 註冊，避免 NativeAOT 發布環境依賴 reflection-only API，並保留 Word / Excel / PowerPoint 的自動引擎選擇。
- **取消與 fallback 安全 (Cancellation / Fallback Safety)**：使用者取消 Microsoft Office 轉換後不再啟動 LibreOffice 第二次嘗試；明確指定 Microsoft engine 時也會直接回報原始失敗。

## [v3.7.1.0] - 2026-09-25

- **破壞性操作安全 (Destructive-operation Safety)**：覆寫既有輸出前若 recovery backup 建立失敗就立即停止；rollback 或 backup cleanup 失敗會明確回報並保留 recovery artifact，避免無保護覆寫或靜默遺失復原資料。
- **LibreOffice 卸載保護 (LibreOffice Uninstall Safety)**：只允許 Clickra 移除自己管理的 LibreOffice 安裝，不再誤刪使用者自行安裝的 Office engine。
- **發佈流程可靠性 (Release Pipeline Reliability)**：版本同步保留每個檔案原有的 UTF-8 BOM 狀態；Store publisher 遇到既存 pending submission 時改為 fail closed，不再自動刪除前一版 submission。

All notable changes to Clickra will be documented in this file.

## [Unreleased]

### Added

- Markdown 文件轉換：新增 `.md` / `.markdown` → PDF 與 DOCX，支援標題、段落、清單、引用、程式碼區塊、表格、連結與本機相對圖片，並整合 CLI、NativeAOT Dashboard、Fluent UI 與 Explorer 右鍵選單。
- Markdown 文件樣式與範本：提供 Default、Minimal、Academic 內建樣式，以及 DOCX 範本匯入；PDF 與 DOCX 共用 renderer-neutral typography/layout model，Academic 模式支援正文首行縮排與左右對齊。
- Markdown 單次轉換選項：紙張大小、文字縮放、程式碼主題與文件範本在開始轉換前選擇，不污染全域設定；NativeAOT 轉換頁的主要「開始轉換」動作固定於 viewport 底部，功能卡片增加時僅捲動內容區。
- HEIC 輸入與 HEIC 輸出支援：圖片轉換命令現已接受 HEIC 輸入，並新增 `img-to-heic` 命令將 PNG/JPG/WEBP/GIF/HEIC 轉出為 HEIC（輸出依賴系統 HEIF/HEIC 編碼器）。
- 編碼器預檢：`img-to-heic`／`img-to-webp`／`img-compress`（WebP/HEIC 輸入）在轉檔前先檢查系統編碼器；缺少免費的 Windows「HEIF 影像延伸」或「WebP 影像延伸」時，以本地化訊息提示並提供一鍵開啟 Microsoft Store 安裝，不再於轉檔中途直接失敗。
- 圖片壓縮（`img-compress`）：全新獨立的圖片壓縮功能，支援 0–3 品質等級（比照 PDF 壓縮滑桿）與最大長邊尺寸（原始／4K／FHD／HD），可與改尺寸一併使用；輸出至 `<名稱>_compressed.<原副檔名>`，壓縮後反而變大時自動略過以保護來源。PNG 若不超過 256 色會以無損的索引式調色盤重新編碼（截圖與圖表通常可省 40% 以上）。Fluent 與原生儀表板設定頁皆可調整。

### Changed

- 同格式轉換排除：選取的檔案已是目標格式時（如選 PNG 時的「轉成 PNG」），對應的 `img-to-*` 命令會自動停用或隱藏，jpg/jpeg 視為同格式；Fluent、原生儀表板、右鍵選單與 CLI 一體適用。
- 修正右鍵選單 img-to-webp／img-to-heic／img-to-gif 顯示錯誤標籤的問題，並新增 `img-compress` 右鍵項目與圖示。

<!-- Remainder of changelog is preserved unchanged below -->

## [v3.7.0.0] - 2026-09-02

- **PDF Translation Hyphenation**：技術術語跨行連字自動重組（如 Cop-peliaSim → CoppeliaSim），並調整 CJK 字體縮放比例以提升可讀性。
- **右鍵選單圖示 (Context Menu Icons)**：所有 Shell 轉檔指令現在在 Windows 11 及傳統右鍵選單中顯示在地化圖示。
- **每任務檔案佇列 (Per-task File Queue)**：取代單一 active.tmp，改為個別任務進度檔案；新增歷史記錄、任務暫停/恢復與過期任務清理，提升多工作業可靠性。
- **卸載安全機制 (Uninstall Safety)**：終止 COM 代理程序前先驗證模組路徑，避免誤殺無關程序。
- **WinUI 3 Fluent Dashboard**：全新 WinUI 3 介面，包含設定、歷史、轉檔與關於頁面；以可選 MSIX 套件形式提供（Store 可選套件權限待審核中）。
- 修復 PDF 解密失敗時出現重複彈窗的問題。
- 限定 Store 發佈步驟僅在版本標籤推送時觸發。

## [v3.6.5.0] - 2026-08-08

- **視覺化 PDF 分割標記 (Visual PDF Splitter)**：於進度視窗新增視覺化分割介面，支援自訂分段、全拆單頁與固定頁數三種模式，提供頁面縮圖預覽與放大檢視，並以分號分隔的多區段規格一次輸出多個檔案。
- **主視窗「分割 PDF」按鈕 (Split PDF Button)**：轉檔頁「PDF 工具」群組新增「分割 PDF」按鈕，可直接從主視窗呼叫分割功能，並一併修復圖片合併／圖片拼接按鈕無法點選的問題。
- **「切開」功能 (Split at Current Page)**：分割視窗的頁面導覽列新增「切開」按鈕，可在目前預覽的頁面將選中分段直接切成兩段，方便快速拆出單一頁面。
- **PDF 翻譯穩定性修復 (PDF Translation Stability)**：修正 PDF 翻譯流程中版面溢出計算與流程式正文旗標處理的問題，並重構翻譯測試註冊結構以提升可維護性。
- 修復視覺分割器首次開啟時版面殘留舊畫面、單頁分段顯示為 `P.28-28`、視窗未放大導致底部按鈕被裁切，以及密碼輸入控制項重疊於分割介面的問題。

## [v3.6.4.0] - 2026-07-22

- **PDF 翻譯可靠性 (PDF Translation Reliability)**：限制文件、provider 與 fallback 的 deadline 和重試範圍；以純 .NET MyMemory 請求、批次拆分及 provider fallback 復原可恢復的失敗。未翻譯原文、破損粗體標記、重複片語與異常英文殘留均會觸發 fallback，且只在翻譯與 health gate 全部通過後原子發布輸出。
- **來源排版與文字結構保存 (Source Layout and Text Structure Preservation)**：保存標題階層、來源字級、對齊錨點、續行、混合／整段粗體、旋轉文字及圖說標記；新增同欄 layout planning、CJK reflow 與固定區邊界平衡，避免段尾縮字、標題漂移、裁切、底部溢位及異常欄位空白。
- **固定內容與繪圖保護 (Protected Content and Drawing Preservation)**：保護圖表、合併／窄欄表格、程式碼、公式、灰色 prompt、作者資訊與參考文獻等 bypass 區域，並重建向量標記、邊框、遮罩及 overlay，避免翻譯覆蓋、Table III 列遺失或原始圖形受損。
- **PDF 連結保存 (PDF Link Preservation)**：依 annotation occurrence 重建內部引用與外部超連結，避免重複文字造成錯誤配對或遺失連結。
- **診斷與回歸門檻 (Diagnostics and Regression Gates)**：擴充 PDF layout health report，加入來源對譯文的逐頁逐欄渲染占用比較，並以 ASTER 標題、摘要、Table III、圖說、受保護區域、連結、provider fallback 及輸出品質檢查作為 deterministic regression gates。

## [v3.6.3.0] - 2026-07-09

- **CI/CD 自動化發布與多國語言支援 (CI/CD Release Automation & Multi-language Support)**：
  1. 補全並整合繁體中文、英文、日語、韓語、簡體中文 5 國語言的原生 MSIX 套件資源封裝。
  2. 新增 GitHub Actions 提交規範檢查（Conventional Commits 驗證）。
  3. 將 Microsoft Store 上架流程整合至 GitHub Actions CI/CD 自動化發布管線。

## [v3.6.2.0] - 2026-07-05

- **SSL/TLS 憑證校驗安全加強 (SSL/TLS Certificate Verification)**：修復了 `MyMemoryTranslator` 的 `HttpClient` 中繞過 SSL/TLS 憑證驗證的安全漏洞。移除了非安全的 `RemoteCertificateValidationCallback`，啟用預設的系統安全證書驗證以防範中間人 (MITM) 攻擊，並將支援的連線協議擴充為 `Tls12` 與 `Tls13`。

## [v3.6.1.0] - 2026-07-05

- **PDF 翻譯崩潰修復 (PDF Translation Crash Fix)**：修正了 `PdfBypassedParagraphRenderer` 中在處理具有多字元配對（如 PDF 字元合字 ligatures「fi」等）的數學公式字元序列時，因使用 Concatenated Needle 長度做為 `formula.Letters` 陣列索引而導致的 `IndexOutOfRangeException` 崩潰問題。現在改為依據 `formula.Letters` 物件列表的實際長度進行準確的逐一元素比對。

## [v3.6.0.0] - 2026-07-02

- **PDF 壓縮與最佳化 (PDF Compression & Shrinking)**：實作內建的 PDF 壓縮處理核心，不依賴任何外部工具。
- **結構化優化引擎 (Structural PDF Optimizer)**：支援重複嵌入字型去重、頁面 Stream 註解與空白簡化、大字型剝離（Unembedding）等結構化精簡。
- **GDI+ 圖片降樣式與編碼 (Native Image Downsampling)**：使用 GDI+ 進行圖片的高品質雙立方（Bicubic）降樣式與 JPEG 編碼重壓縮，並對低解析或小圖片自動跳過壓縮以維持圖表清晰度。
- **Dashboard 設定頁 Slider 拉條 UI**：實作一個緊湊、4 停靠點的橫向 Slider UI，一鍵連動 DPI 與品質設定，省下設定頁面 60% 垂直空間。
- **測試與重組**：補齊 PDF 壓縮自訂參數的單元測試，並重構 Git 提交歷史為乾淨、原子、無過渡期垃圾的原子提交。

## [v3.5.0.0] - 2026-06-29

- **LibreOffice Offline Office Engine**: Added Auto, Microsoft Office, and LibreOffice engine modes for Word, Excel, and PowerPoint to PDF conversion.
- **Managed LibreOffice Setup**: Added built-in manifest metadata, official MSI download, SHA256 verification, version matching, background installation, quiet removal, and restart-aware status handling.
- **No-Office Fallback**: Allows users without Microsoft Office to run Office-to-PDF conversion locally through LibreOffice while preserving local processing.
- **Dashboard Settings**: Added Office engine controls, LibreOffice status messaging, clearer download/network failures, and simplified overview engine status.
- **Convert Tool Groups**: Reorganized the Convert tab into Office, PDF, and Image groups so the nine main actions are easier to scan.

## [v3.4.0.0] - 2026-06-21

- **Excel to PDF Conversion**: Added new right-click context menu command to convert Excel spreadsheets (.xlsx/.xls) to PDF using Microsoft Excel COM automation
- **Shell Extension Integration**: Added Excel to PDF menu item with localized labels in 5 languages (en, zh-TW, zh-CN, ja, ko)
- **Dashboard UI**: Added Excel conversion card with drag-and-drop auto-detection and Excel engine status indicator in Overview tab
- **CLI Support**: Added `excel2pdf` command with directory expansion and progress display
- **Developer Documentation**: Added 18-step checklist for adding new conversion commands and Conventional Commits guide

## [v3.3.3.0] - 2026-06-21

- **PDF Translation Pipeline Modularization**: Decomposed monolithic `FileProcessor` (2000+ lines) into 80+ dedicated classes organized by domain (paragraphs, tables, diagrams, gray prompts, annotations, rendering, translation)
- **Layout Analysis Improvements**: Enhanced table detection, diagram region bypass, paragraph role/semantic classification, and page reading order extraction
- **Translation Rule Documentation**: Added comprehensive translation rules specification (`docs/translation_rules.md`) covering layout analysis, bypass logic, translation correction, and rendering rules
- **PDF Translation Diagnostics**: Added reusable diagnostic scripts for analyzing translation quality, mask coverage, and rendering correctness
- **CLI Batch Progress**: Added real-time PDF translation progress display and explicit output directory support
- **Simplified-Traditional Chinese Converter**: Integrated 7800+ character mapping pairs for simplified-to-traditional Chinese conversion
- **Test Infrastructure**: Added C# integration test suites and Python PDF regression testing framework
- **Font Resolver Enhancement**: Rewrote `ClickraFontResolver` with improved CJK and math symbol mapping

## [v3.3.2.0] - 2026-06-19

- **Dependency Updates**: Updated PDFsharp 6.1.1 → 6.2.4, PdfPig 0.1.8 → 0.1.14, System.Drawing.Common 10.0.8 → 10.0.9
- **Build Script Fixes**: Fixed CHANGELOG rotation regex in bump_version.ps1, removed invalid /q flag from build_msix.ps1
- **Naming Conventions**: Renamed LogicalWidth/Height → GetLogicalWidth/Height, PowerShellInteropHelper → PowerShellHelper, ProcessorHelper → ProgressCalculator
- **Code Quality**: Replaced magic numbers with named constants (IDC_HAND), fixed null reference warnings

## [v3.3.1.0] - 2026-06-18

- **Architecture Refactoring**: Comprehensive codebase refactoring for improved maintainability
- Extract shared UI helpers to `UIHelper.cs` (GetRoundedRectPath, Lighten, GetSystemColorizationColor, etc.)
- Create `MultiFileProcessorBase` for processor loop boilerplate
- Create `ProgressCalculator` for progress calculation utilities
- Split `ShellExtension.cs` into 5 separate class files
- Split `DashboardWindow.Paint.cs` by tab (Overview, History, Settings, About, Dropdowns)
- Extract `WM_LBUTTONDOWN` handler to separate file
- Rename methods for consistency (LogicalWidth → GetLogicalWidth, ImagesToPdf → ConvertImagesToPdf, etc.)
- Remove duplicate Win32 constants and magic numbers

## [v3.3.0.0] - 2026-06-10

- **PDF Decryption & Inline Password Input**: Added high-performance PDF password removal feature
- Implemented non-flickering, inline password input field in progress window
- Protected unencrypted files from redundant decryption prompts

## [v3.2.0.0] - 2026-05-31

- **Dashboard History Layout Optimization**: Adaptive history layout and filename width calculation
- Target Translation Language Simplification
- Correct Failure Recording with precise "Error/Cancel" status display

## [v3.1.0.0] - 2026-05-30

- **Dashboard Stabilization**: Enforced single-instance check
- Progress Minimize-to-Tray with progress percentage updates
- Cancellation warning dialog for background conversion processes
- Horizontal scrollbar for overflow progress status

## [v3.0.9.0] - 2026-05-26

- **About Tab, Full i18n & Dashboard Enhancements**: Added About tab with collaboration links
- Expanded localization to ja-JP, ko-KR, zh-CN
- Minimize-to-system-tray, custom output folder picker
- Expandable history cards with elapsed time and file paths
- Adaptive layout for window maximization, high DPI support

## [v3.0.8.0] - 2026-05-21

- **Conversion History & Dashboard Enhancements**: Local conversion history tracking
- Quick Convert tab, localized user language switching
- Refactored `DashboardForm` into clean static partial files

## [v3.0.7.0] - 2026-05-21

- **Dynamic Progress Bar & Toast Notifications**: Pure Win32/GDI+ animated progress window
- WinUI 3 style shimmer effects, system accent color integration
- Native Windows Toast notifications

## [v3.0.6.0] - 2026-05-15

- **Native Dashboard & Word-to-PDF**: High-performance Win32 dashboard
- Microsoft Word conversion engine
- Achieved 100% NativeAOT project structure

## [v3.0.5.0] - 2026-05-13

- **Diagnostic & Compatibility Fix**: Improved PPT conversion error handling
- Store compliance improvements

## [v3.0.4.0] - 2026-05-11

- **Critical Shell Fix**: Resolved Windows 11 context menu visibility issues
- Supporting system-specific IIDs and synchronizing CLSID across manifests

## [v3.0.3.0] - 2026-05-07

- **Store Compliance**: Fixed version revision number requirements

## [v3.0.2.0] - 2026-05-05

- **Cross-version Stability Release**: Fixed Win10/11 compatibility and installer errors

## [v3.0.1.0] - 2026-04-25

- Logic Decoupling & Dev Guidelines
- Split image processing and introduced AI-driven automation

## [v3.0.0.0] - 2026-04-24

- **NativeAOT Shell Extension**: Full Win11 modern menu support with Asset Embedding

## [v2.0.0] - 2026-04-21

- Shift to C# CLI with interactive installer

## [v1.0.0] - 2025-12-07

- Initial release (Python-based legacy)
