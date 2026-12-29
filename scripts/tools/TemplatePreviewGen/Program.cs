using System.Drawing.Imaging;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Core.Presentation.Convert;

namespace Clickra.TemplatePreviewGen;

/// <summary>
/// Converts one sample Markdown file with each built-in template and saves the first page as a small
/// PNG for the template cards on the desktop convert page. Re-run whenever a template changes.
/// </summary>
public static class Program
{
    private const int PreviewWidth = 240;

    private const string Sample = """
        # 期末報告

        這是一份範例文件，用來比較不同範本的字型、行距與標題樣式。Clickra 會把 Markdown 轉成排好版的文件。

        ## 研究方法

        - 蒐集資料並整理成表格
        - 比較三種做法的差異
        - 寫下結論與建議

        ## 程式碼

        ```csharp
        var result = Convert("report.md");
        Console.WriteLine(result);
        ```

        > 範本只影響外觀，內容不會改變。
        """;

    // The paper layout needs text for both columns and a table across them to show what it does.
    private const string PaperSample = """
        # 期末報告：雙欄論文版面

        ## 摘要

        這是一份範例文件，用來比較不同範本的字型、行距與標題樣式。標題橫跨整頁，內文分成兩欄，欄位較多的表格會自動跨欄。

        ## 1. 研究方法

        本研究蒐集三個月的使用紀錄，整理成表格後比較三種做法的差異，再依結果提出建議。每一種做法都以相同的資料重複測試五次，並取平均值。

        - 蒐集資料並整理成表格
        - 比較三種做法的差異
        - 寫下結論與建議

        ## 2. 資料來源

        資料來自公開的測試集，內容包含文字、圖片與程式碼。為了避免偏差，所有檔案都先移除可以辨識個人的資訊，並由兩位同學分別檢查。檢查結果不一致時，由第三位同學決定。

        ## 3. 結果與討論

        如表 1 所示，本研究的做法在三項指標上都有較好的表現，平均時間只有人工整理的七分之一。正確率提高的主要原因，是排版規則只有一份，兩種輸出不會各自計算。

        不過仍有兩個限制。第一，表格的文字過長時需要換行；第二，圖片的解析度太低時不會放大，因此版面上會留下空白。

        ## 4. 結論

        範本只影響外觀，內容不會改變。未來將加入更多版面，並支援使用者自訂的欄數、字型與頁面邊界，讓同一份內容可以用在不同的場合。

        後續工作包含三個方向：改善長表格的分頁方式、讓圖片說明可以交互參照，以及提供參考文獻的格式檢查。這些功能都會沿用同一份排版規則，避免 Word 與 PDF 的結果不同。

        表 1　三種做法的比較

        | 做法 | 檔案數 | 平均時間 | 正確率 | 備註 |
        | --- | --- | --- | --- | --- |
        | 人工整理 | 120 | 42.5 | 91% | 需要兩人檢查 |
        | 規則比對 | 120 | 18.2 | 84% | 規則需要維護 |
        | 本研究 | 120 | 6.4 | 95% | 自動產生報告 |
        """;

    public static async Task<int> Main()
    {
        string root = FindRepoRoot() ?? throw new InvalidOperationException("Run inside the Clickra repository.");
        string outputDir = Path.Combine(root, "src", "Clickra.Desktop", "Assets", "TemplatePreviews");
        Directory.CreateDirectory(outputDir);

        // Keep the user's own settings and history untouched.
        string work = Path.Combine(Path.GetTempPath(), "clickra-template-previews-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        Environment.SetEnvironmentVariable("CLICKRA_DATA_DIR", Path.Combine(work, "data"));

        try
        {
            foreach (string theme in new[] { MarkdownPdfOptions.ThemeDefault, MarkdownPdfOptions.ThemeMinimal, MarkdownPdfOptions.ThemeAcademic })
            {
                string dir = Path.Combine(work, theme);
                Directory.CreateDirectory(dir);
                string markdown = Path.Combine(dir, "sample.md");
                await File.WriteAllTextAsync(markdown, theme == MarkdownPdfOptions.ThemeAcademic ? PaperSample : Sample);

                var controller = new ConversionExecutionController();
                var plan = controller.Prepare("md2pdf", [markdown], new Dictionary<string, object>
                {
                    [MarkdownPdfOptions.ThemeKey] = theme,
                    [MarkdownPdfOptions.PaperKey] = MarkdownPdfOptions.PaperA4,
                });
                var result = await controller.ExecutePreparedAsync();
                if (result.Status != ConversionExecutionPresentationStatus.Succeeded)
                {
                    await Console.Error.WriteLineAsync($"[{theme}] conversion failed: {result.Error}");
                    return 1;
                }

                string pdf = plan.Outputs[0];
                using var page = PdfPageThumbnailQuery.RenderPageFromFile(pdf, 1, PreviewWidth);
                if (page is null)
                {
                    await Console.Error.WriteLineAsync($"[{theme}] could not render {pdf}");
                    return 1;
                }
                string png = Path.Combine(outputDir, theme + ".png");
                page.Save(png, ImageFormat.Png);
                await Console.Out.WriteLineAsync($"[{theme}] {png}");
            }
            return 0;
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch { /* temp folder */ }
        }
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.targets"))) dir = dir.Parent;
        return dir?.FullName;
    }
}
