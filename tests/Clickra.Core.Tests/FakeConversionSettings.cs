using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Tests;

/// <summary>Settings that live only in a test; nothing is read from or saved to disk.</summary>
internal sealed class FakeConversionSettings : IConversionSettings
{
    public string Language { get; init; } = "en-US";

    public string OfficeEngineValue { get; init; } = "auto";
    public string LibreOfficePath { get; init; } = "";
    public bool LibreOfficeRemovalPendingRestart { get; init; }

    public int PdfCompressionImageLevel { get; init; }
    public int ImageCompressionLevel { get; init; }
    public int ImageCompressionMaxDimension { get; init; }

    public string PdfToImageFormat { get; init; } = "png";
    public int PdfToImageDpi { get; init; } = 150;
    public bool PdfToImageStitch { get; init; }

    public string MarkdownTheme { get; init; } = "default";
    public string MarkdownTemplatePath { get; init; } = "";
    public string MarkdownPaper { get; init; } = "a4";
    public string MarkdownTextSize { get; init; } = "standard";
    public string MarkdownCodeTheme { get; init; } = "dark";

    public string TranslationTargetLanguage { get; init; } = "zh-TW";
    public string TranslateEngine { get; init; } = "google";
    public string TranslateAiEndpoint { get; init; } = "";
    public string TranslateAiApiKey { get; init; } = "";
    public string TranslateAiModel { get; init; } = "";

    public string PrintPrinter { get; init; } = "";
    public int PrintCopies { get; init; } = 1;
    public string PrintDuplex { get; init; } = "Simplex";
    public string PrintOrientation { get; init; } = "Auto";
    public string PrintPaper { get; init; } = "";
    public bool PrintFitToPage { get; init; }
    public string PrintScale { get; init; } = "fit";
    public int PrintScalePercent { get; init; } = 100;
    public int PrintPagesPerSheet { get; init; } = 1;
    public string PrintPageOrder { get; init; } = "Z";
    public bool PrintPageBorder { get; init; }
    public bool PrintGrayscale { get; init; }
    public bool PrintCollate { get; init; }
    public bool PrintDarkenText { get; init; }
}
