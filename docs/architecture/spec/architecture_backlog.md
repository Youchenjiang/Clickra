# Clickra 架構待辦問題清單

> 已清理：所有已完成項目（A1–A5、B1–B2、C1–C5、D1–D3、E1–E9）與已刪除的舊介面項目（B3、C2、C3）已移除；目前僅餘以下兩項仍有效的技術債：

| # | 優先 | 問題 | 位置 | 建議 |
|---|---|---|---|---|
| D4 | ⚪ | `LegacyActiveRecordStore` / `ConversionTaskProgressController` 仍保留舊相容紀錄寫入 | `Core/Storage/LegacyActiveRecordStore.cs`、`Core/Application/ConversionTaskProgressController.cs` | 與 `TaskProgressController.cs` 一併於下次會升版的 `refactor/` 移除或評估保留邊界 |
| D5 | ⚪ | 6 個模組的用例直接呼叫靜態 `SettingsController` 讀全域設定，而非由呼叫端傳入 | `OfficeToPdfUseCaseBase.cs`、`ImageFormatConvertUseCase.cs`、`ImgCompressUseCase.cs`、`TranslatePdfUseCase.cs`、`MarkdownConversionUseCaseBase.cs`、`CompressPdfUseCase.cs`、`DecryptPdfUseCase.cs` | 若重構請求選項傳遞時可順便改由呼叫端注入 |
