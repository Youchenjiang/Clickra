# Clickra 踩坑歷史與故障排除日誌 (Troubleshooting Log)

本文檔詳細紀錄 Clickra 在 Windows 10/11 相容性測試與 MSIX 發布過程中遭遇的關鍵問題與技術解決方案。

---

## 問題列表與修復方案

### 1. PDF 壓縮功能失效 (No FontResolver)
- **現象**：其他轉換功能正常，但 PDF 壓縮功能執行失敗。
- **原因**：`NativePdfCompressionEngine.cs` 在調用 `PdfSharp` 進行頁面結構與字型最佳化時，未初始化全局字型解析器。
- **解決方案**：在 `NativePdfCompressionEngine.Compress` 開頭新增防禦性初始化：
  ```csharp
  try
  {
      if (PdfSharp.Fonts.GlobalFontSettings.FontResolver == null)
          PdfSharp.Fonts.GlobalFontSettings.FontResolver = new ClickraFontResolver();
  }
  catch { }
  ```

---

### 2. Windows 10 右鍵選單消失
- **現象**：右鍵選單在 Win11 正常顯示，但在 Win10 檔案總管完全看不到 Clickra。
- **原因**：`AppxManifest.xml` 僅宣告了 Win11 專用的 `desktop4` / `desktop5` (`windows.fileExplorerContextMenus`)，Win10 系統解析時會自動忽略。
- **解決方案**：在 Manifest 中補齊 `desktop9:FileExplorerClassicContextMenuHandler`（`*`, `Directory`, `Directory\Background`）。（注意：不可宣告 `uap:FileTypeAssociation`，以免搶占系統副檔名預設開啟程式）。

---

### 3. 從 Microsoft Store 更新後第一次按右鍵出現存取被拒（原因未明）
- **現象**：從 Microsoft Store 更新套件後，第一次在檔案總管按右鍵執行 Clickra 時偶發存取被拒，重新執行或重啟檔案總管後恢復正常。
- **現況**：原因尚未釐清，目前列為每次發行前實機驗收檢查項目，詳見 [testing_status.md §3.4](testing_status.md#34-只能實機驗的不打算自動化)。
