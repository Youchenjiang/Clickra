namespace Clickra.Desktop.ViewModels;

public interface IPrintOptionsHost
{
    ActionOptionsViewModel? Options { get; }
    PrintPreviewViewModel PrintPreview { get; }
}
