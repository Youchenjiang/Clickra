using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Img.Crop.Application;

/// <summary>A picture as it is shown while choosing an area, with the size of the original.</summary>
public sealed record ImagePreview(byte[] Png, int Width, int Height);

/// <summary>Reads pictures of every supported format for the screen on which an area is chosen.</summary>
public static class ImagePreviewQuery
{
    /// <summary>Whether the picture is an animation or has several pages, which cannot be cropped.</summary>
    public static bool HasSeveralPictures(string path) =>
        ImageFormats.HasSeveralPictures(path, ImageFormats.FromExtension(Path.GetExtension(path)));

    /// <summary>Loads the picture the way it is shown elsewhere, no longer than <paramref name="longestSide"/> pixels.</summary>
    public static ImagePreview Load(string path, int longestSide)
    {
        IBitmapService service = BitmapServiceProvider.Current;
        using IBitmapImage image = service.LoadFromFile(path);
        double scale = Math.Min(1, (double)longestSide / Math.Max(image.Width, image.Height));
        using IBitmapImage? smaller = scale < 1
            ? service.ResizeHighQuality(image, Shrink(image.Width), Shrink(image.Height))
            : null;
        using var png = new MemoryStream();
        service.SaveToStream(smaller ?? image, png, ClickraImageFormat.Png);
        return new ImagePreview(png.ToArray(), image.Width, image.Height);

        int Shrink(int side) => Math.Max(1, (int)Math.Round(side * scale));
    }

    /// <summary>
    /// Whether all pictures are shown in one size, so that one area means the same in each. Pictures of one size that
    /// are stored turned in different ways count as different.
    /// </summary>
    public static bool HaveSameSize(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        (int, int, int)? first = null;
        foreach (string path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int, int, int) size = Measure(path);
            first ??= size;
            if (size != first)
                return false;
        }
        return true;
    }

    private static (int Width, int Height, int Orientation) Measure(string path)
    {
        int orientation = ImageFormats.FromExtension(Path.GetExtension(path)) == ClickraImageFormat.Jpeg
            ? JpegMetadata.ReadOrientation(System.IO.File.ReadAllBytes(path))
            : 1;
        try
        {
            BitmapMetadata size = BitmapServiceProvider.Current.GetMetadata(path);
            return (size.Width, size.Height, orientation);
        }
        catch (Exception ex) when (ex is not IOException)
        {
            // Formats whose size cannot be read on its own, such as HEIC on Windows, are opened as a whole.
            using IBitmapImage image = BitmapServiceProvider.Current.LoadFromFile(path);
            return (image.Width, image.Height, orientation);
        }
    }
}
