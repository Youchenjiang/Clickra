using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Shared.Application;
using Clickra.Core.Modules.Img.Turn.Processing;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Img.Turn.Application;

/// <summary>Application workflow that mirrors pictures from left to right or from top to bottom.</summary>
public sealed class ImageFlipUseCase : ImageEditUseCaseBase
{
    public const string HorizontalCommand = "flip-horizontal";
    public const string VerticalCommand = "flip-vertical";

    private readonly ImageTurn _turn;

    public ImageFlipUseCase(string command, IConversionSettings? settings = null) : base(settings) =>
        (Command, _turn) = command switch
        {
            HorizontalCommand => (HorizontalCommand, ImageTurn.MirrorHorizontal),
            VerticalCommand => (VerticalCommand, ImageTurn.MirrorVertical),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown flip command.")
        };

    public override string Command { get; }
    protected override string NameSuffix => "_flipped";

    protected override IFileProcessor CreateProcessor(int index, ConversionPlan plan) => new ImageTurnProcessor(_turn);
}
