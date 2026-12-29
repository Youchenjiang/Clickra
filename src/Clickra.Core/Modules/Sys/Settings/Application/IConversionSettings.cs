namespace Clickra.Core.Modules.Sys.Settings.Application;

/// <summary>
/// The saved user settings that conversion use cases read for whatever the caller leaves out.
/// A use case receives this instead of reaching for <see cref="SettingsController"/>, so its caller decides
/// where the values come from.
/// </summary>
public interface IConversionSettings
{
    string Language { get; }

    string OfficeEngineValue { get; }
    string LibreOfficePath { get; }
    bool LibreOfficeRemovalPendingRestart { get; }

    int PdfCompressionImageLevel { get; }
    int ImageCompressionLevel { get; }
    int ImageCompressionMaxDimension { get; }

    string PdfToImageFormat { get; }
    int PdfToImageDpi { get; }
    bool PdfToImageStitch { get; }

    string MarkdownTheme { get; }
    string MarkdownTemplatePath { get; }
    string MarkdownPaper { get; }
    string MarkdownTextSize { get; }
    string MarkdownCodeTheme { get; }

    string TranslationTargetLanguage { get; }
    string TranslateEngine { get; }
    string TranslateAiEndpoint { get; }
    string TranslateAiApiKey { get; }
    string TranslateAiModel { get; }

    string PrintPrinter { get; }
    int PrintCopies { get; }
    string PrintDuplex { get; }
    string PrintOrientation { get; }
    string PrintPaper { get; }
    bool PrintFitToPage { get; }
    string PrintScale { get; }
    int PrintScalePercent { get; }
    int PrintPagesPerSheet { get; }
    string PrintPageOrder { get; }
    bool PrintPageBorder { get; }
    bool PrintGrayscale { get; }
    bool PrintCollate { get; }
    bool PrintDarkenText { get; }
}

/// <summary>Reads each value from the settings the user saved, at the moment it is asked for.</summary>
public sealed class SavedConversionSettings : IConversionSettings
{
    public static SavedConversionSettings Instance { get; } = new();

    private SavedConversionSettings()
    {
    }

    public string Language => SettingsController.Language;

    public string OfficeEngineValue => SettingsController.OfficeEngineValue;
    public string LibreOfficePath => SettingsController.LibreOfficePath;
    public bool LibreOfficeRemovalPendingRestart => SettingsController.LibreOfficeRemovalPendingRestart;

    public int PdfCompressionImageLevel => SettingsController.PdfCompressionImageLevel;
    public int ImageCompressionLevel => SettingsController.ImageCompressionLevel;
    public int ImageCompressionMaxDimension => SettingsController.ImageCompressionMaxDimension;

    public string PdfToImageFormat => SettingsController.PdfToImageFormat;
    public int PdfToImageDpi => SettingsController.PdfToImageDpi;
    public bool PdfToImageStitch => SettingsController.PdfToImageStitch;

    public string MarkdownTheme => SettingsController.MarkdownTheme;
    public string MarkdownTemplatePath => SettingsController.MarkdownTemplatePath;
    public string MarkdownPaper => SettingsController.MarkdownPaper;
    public string MarkdownTextSize => SettingsController.MarkdownTextSize;
    public string MarkdownCodeTheme => SettingsController.MarkdownCodeTheme;

    public string TranslationTargetLanguage => SettingsController.TranslationTargetLanguage;
    public string TranslateEngine => SettingsController.TranslateEngine;
    public string TranslateAiEndpoint => SettingsController.TranslateAiEndpoint;
    public string TranslateAiApiKey => SettingsController.TranslateAiApiKey;
    public string TranslateAiModel => SettingsController.TranslateAiModel;

    public string PrintPrinter => SettingsController.PrintPrinter;
    public int PrintCopies => SettingsController.PrintCopies;
    public string PrintDuplex => SettingsController.PrintDuplex;
    public string PrintOrientation => SettingsController.PrintOrientation;
    public string PrintPaper => SettingsController.PrintPaper;
    public bool PrintFitToPage => SettingsController.PrintFitToPage;
    public string PrintScale => SettingsController.PrintScale;
    public int PrintScalePercent => SettingsController.PrintScalePercent;
    public int PrintPagesPerSheet => SettingsController.PrintPagesPerSheet;
    public string PrintPageOrder => SettingsController.PrintPageOrder;
    public bool PrintPageBorder => SettingsController.PrintPageBorder;
    public bool PrintGrayscale => SettingsController.PrintGrayscale;
    public bool PrintCollate => SettingsController.PrintCollate;
    public bool PrintDarkenText => SettingsController.PrintDarkenText;
}
