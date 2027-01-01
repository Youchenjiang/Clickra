namespace Clickra.Core.Rendering;

/// <summary>The ways a picture or a page can be turned without changing a single pixel.</summary>
public enum ImageTurn
{
    Right,
    Left,
    HalfTurn,
    MirrorHorizontal,
    MirrorVertical,
}

/// <summary>A rectangle in whole pixels, measured from the top left corner.</summary>
public readonly record struct PixelArea(int X, int Y, int Width, int Height);

public static class ImageTurnExtensions
{
    /// <summary>Whether width and height change places.</summary>
    public static bool SwapsSides(this ImageTurn turn) => turn is ImageTurn.Right or ImageTurn.Left;
}
