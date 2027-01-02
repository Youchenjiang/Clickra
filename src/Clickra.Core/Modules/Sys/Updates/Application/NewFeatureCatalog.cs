using Clickra.Shared;

namespace Clickra.Core.Modules.Sys.Updates.Application;

/// <summary>A card of the main window, the version that first had it, and every command that counts as using it.</summary>
/// <param name="Card">The command that the card stands for.</param>
/// <param name="AddedIn">The release that added it, such as <c>4.7.0</c>.</param>
/// <param name="Commands">The commands behind the card; the card's own command when there is only one.</param>
public sealed record NewFeature(string Card, Version AddedIn, IReadOnlyList<string> Commands)
{
    public NewFeature(string card, string addedIn, params string[] commands)
        : this(card, Version.Parse(addedIn), commands.Length == 0 ? [card] : commands)
    {
    }
}

/// <summary>
/// The features that the main window can mark as new. To mark the next one, add a line with the version that
/// releases it; lines may stay, because a mark only shows to people who come from an older version.
/// </summary>
public static class NewFeatureCatalog
{
    public static IReadOnlyList<NewFeature> All { get; } =
    [
        new("pdf2pptx", "4.3.0"),
        new("to-traditional", "4.5.0", [.. ContextMenuVisibility.ChineseCommands]),
        new("word2md", "4.6.0"),
        new("rotate-right", "4.7.0", [.. ContextMenuVisibility.RotateCommands, .. ContextMenuVisibility.FlipCommands]),
        new("img-crop", "4.7.0"),
        new("pdf2md", "4.8.0"),
    ];
}
