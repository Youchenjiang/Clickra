using Clickra.Core.Modules.File.BatchRename.Application;
using Clickra.Core.Modules.Sys.HistoryTasks.Application;
using Clickra.Core.Modules.Img.Compression.Application;
using Clickra.Core.Modules.Img.Crop.Application;
using Clickra.Core.Modules.Img.FormatConvert.Application;
using Clickra.Core.Modules.Img.Merge.Application;
using Clickra.Core.Modules.Img.Stitch.Application;
using Clickra.Core.Modules.Img.ToPdf.Application;
using Clickra.Core.Modules.Img.Turn.Application;
using Clickra.Core.Modules.Doc.ChineseText.Application;
using Clickra.Core.Modules.Doc.MarkdownPdf.Application;
using Clickra.Core.Modules.Doc.MarkdownWord.Application;
using Clickra.Core.Modules.Doc.WordMarkdown.Application;
using Clickra.Core.Modules.Doc.Excel.Application;
using Clickra.Core.Modules.Doc.Ppt.Application;
using Clickra.Core.Modules.Doc.Word.Application;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.Merge.Application;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Core.Modules.Pdf.Rotate.Application;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Core.Modules.Pdf.ToImage.Application;
using Clickra.Core.Modules.Pdf.ToMarkdown.Application;
using Clickra.Core.Modules.Pdf.ToPptx.Application;
using Clickra.Core.Modules.Pdf.Translation.Application;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Application;

/// <summary>Product-wide catalog of application conversion use cases.</summary>
public static class ConversionUseCases
{
    // The one place that decides where use cases read saved settings from.
    private static readonly IConversionSettings Settings = SavedConversionSettings.Instance;

    private static readonly ConversionUseCaseRegistry Registry = new(
        new IConversionUseCase[]
        {
            new BatchRenameUseCase(Settings),
            new ChineseConversionUseCase(ChineseConversionUseCase.TraditionalCommand, Settings),
            new ChineseConversionUseCase(ChineseConversionUseCase.SimplifiedCommand, Settings),
            new CompressPdfUseCase(Settings),
            new DecryptPdfUseCase(Settings),
            new ExcelToPdfUseCase(Settings),
            new ImgCompressUseCase(Settings),
            new ImageCropUseCase(Settings),
            new ImageFlipUseCase(ImageFlipUseCase.HorizontalCommand, Settings),
            new ImageFlipUseCase(ImageFlipUseCase.VerticalCommand, Settings),
            new ImageFormatConvertUseCase(ImageFormatConvertUseCase.PngCommand, Settings),
            new ImageFormatConvertUseCase(ImageFormatConvertUseCase.JpgCommand, Settings),
            new ImageFormatConvertUseCase(ImageFormatConvertUseCase.WebpCommand, Settings),
            new ImageFormatConvertUseCase(ImageFormatConvertUseCase.GifCommand, Settings),
            new ImageFormatConvertUseCase(ImageFormatConvertUseCase.HeicCommand, Settings),
            new ImgMergeUseCase(),
            new Img2PdfUseCase(),
            new ImgStitchUseCase(),
            new MergePdfUseCase(),
            new MarkdownToPdfUseCase(Settings),
            new MarkdownToWordUseCase(Settings),
            new PptToPdfUseCase(Settings),
            new PrintPdfUseCase(settings: Settings),
            new RotateUseCase(RotateUseCase.RightCommand, Settings),
            new RotateUseCase(RotateUseCase.LeftCommand, Settings),
            new RotateUseCase(RotateUseCase.HalfCommand, Settings),
            new SplitPdfUseCase(),
            new PdfToImageUseCase(Settings),
            new PdfToPptxUseCase(),
            new PdfToMarkdownUseCase(),
            new TranslatePdfUseCase(Settings),
            new WordToMarkdownUseCase(Settings),
            new WordToPdfUseCase(Settings)
        });

    public static IReadOnlyCollection<string> Commands => Registry.Commands;

    public static bool TryGet(string command, out IConversionUseCase? useCase) =>
        Registry.TryGet(command, out useCase);

    public static IConversionUseCase GetRequired(string command) =>
        Registry.GetRequired(command);
}

/// <summary>
/// Unified application execution service that plans and runs conversion workflows.
/// Consolidates execution orchestration across headless CLI, Native adapters, and presentation controllers.
/// </summary>
public static class ConversionExecutionService
{
    public static ConversionPlan Plan(
        string command,
        IReadOnlyList<string> files,
        IReadOnlyDictionary<string, object>? options = null,
        string? outputOverride = null,
        bool TrackTaskLifecycle = true,
        ExecutionPlanOptions? planOptions = null)
    {
        planOptions ??= new ExecutionPlanOptions();
        IConversionUseCase useCase = ConversionUseCases.GetRequired(command);
        ConversionPlan plan = useCase.Plan(new ConversionRequest(
            command,
            files,
            options,
            OutputOverride: outputOverride,
            TrackTaskLifecycle: TrackTaskLifecycle,
            ExistingTaskId: planOptions.ExistingTaskId,
            BestEffortTaskPersistence: planOptions.BestEffortTaskPersistence,
            TaskLifecycleRepository: planOptions.TaskLifecycleRepository));

        if (planOptions.TaskLifecycleRepository is not null && plan.TaskLifecycleRepository is null)
            plan = plan with { TaskLifecycleRepository = planOptions.TaskLifecycleRepository };

        if (planOptions.ResumeStartIndex > 0)
            plan = plan with { ResumeStartIndex = planOptions.ResumeStartIndex };

        return plan;
    }

    public static async Task<ConversionResult> ExecuteAsync(
        ConversionPlan plan,
        IConversionInteraction? interaction = null,
        IProgress<ConversionProgress>? progress = null,
        IConversionExecutionObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        IConversionUseCase useCase = ConversionUseCases.GetRequired(plan.Command);
        interaction ??= new DelegateConversionInteraction(
            (_, _, _, _) => Task.FromResult<string?>(null),
            (_, _, _) => Task.FromResult<string?>(null),
            (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));

        return await useCase.ExecuteAsync(
            plan,
            interaction,
            progress,
            observer,
            cancellationToken).ConfigureAwait(false);
    }

    public static ConversionResult Execute(
        ConversionPlan plan,
        IConversionInteraction? interaction = null,
        IProgress<ConversionProgress>? progress = null,
        IConversionExecutionObserver? observer = null,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(plan, interaction, progress, observer, cancellationToken)
            .GetAwaiter()
            .GetResult();
}

/// <summary>Secondary planning options for task persistence and resume state.</summary>
public sealed record ExecutionPlanOptions(
    string? ExistingTaskId = null,
    bool BestEffortTaskPersistence = false,
    int ResumeStartIndex = 0,
    ITaskLifecycleRepository? TaskLifecycleRepository = null)
{
    /// <summary>Backwards-compatible constructor for existing compiled binaries.</summary>
    public ExecutionPlanOptions(
        string? existingTaskId,
        bool bestEffortTaskPersistence,
        int resumeStartIndex)
        : this(existingTaskId, bestEffortTaskPersistence, resumeStartIndex, null)
    {
    }
}
