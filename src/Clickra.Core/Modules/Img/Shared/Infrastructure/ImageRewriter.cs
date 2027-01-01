using Clickra.Core.Application;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Img.Shared.Infrastructure;

/// <summary>A change to a decoded picture, and what it means for the data stored beside the pixels.</summary>
internal sealed record ImageEdit(
    Func<IBitmapService, IBitmapImage, IBitmapImage> Apply,
    bool SwapsSides = false,
    bool RemovesPixels = false);

/// <summary>Opens a picture, changes it and saves it in its own format, with what the file says about itself.</summary>
internal static class ImageRewriter
{
    private const int HighQuality = 95;
    private const int HeicQuality = 92;

    public static void Rewrite(string input, string output, ImageEdit edit, string language, CancellationToken cancellationToken)
    {
        IBitmapService service = BitmapServiceProvider.Current;
        ClickraImageFormat from = ImageFormats.FromExtension(Path.GetExtension(input));
        ClickraImageFormat to = ImageFormats.FromExtension(Path.GetExtension(output));
        if (from == ClickraImageFormat.Heic && !service.IsHeicDecoderAvailable())
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(language, "error_heic_decoder_missing"));
        if (ImageFormats.HasSeveralPictures(input, from))
        {
            throw new InvalidOperationException(
                ExecutionLocalizationOptions.Text(language, "error_image_several_pictures", ("name", Path.GetFileName(input))));
        }

        using IBitmapImage source = Load(service, input, language);
        cancellationToken.ThrowIfCancellationRequested();
        using IBitmapImage edited = edit.Apply(service, source);
        cancellationToken.ThrowIfCancellationRequested();

        // The finished file appears in one step, so stopping leaves nothing half-written behind.
        string unfinished = $"{output}.{Guid.NewGuid():N}.tmp";
        try
        {
            byte[]? original = from == to && ImageMetadataCarrier.Supports(to) ? System.IO.File.ReadAllBytes(input) : null;
            Save(service, edited, original, unfinished, to, edit, cancellationToken);
            System.IO.File.Move(unfinished, output, overwrite: true);
        }
        finally
        {
            System.IO.File.Delete(unfinished);
        }

        if (from != to)
        {
            ConversionFileNoticeScope.AddMessage(input, ExecutionLocalizationOptions.Text(
                language, "core_image_saved_as", ("from", Describe(from)), ("to", Describe(to))));
        }
    }

    private static IBitmapImage Load(IBitmapService service, string input, string language)
    {
        try
        {
            return service.LoadFromFile(input);
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or OutOfMemoryException))
        {
            throw new InvalidOperationException(
                ExecutionLocalizationOptions.Text(language, "core_image_unreadable", ("name", Path.GetFileName(input))), ex);
        }
    }

    /// <summary>Saves the picture; <paramref name="original"/> is the old file when its data is carried over.</summary>
    private static void Save(
        IBitmapService service,
        IBitmapImage image,
        byte[]? original,
        string path,
        ClickraImageFormat to,
        ImageEdit edit,
        CancellationToken cancellationToken)
    {
        bool usesPalette = to == ClickraImageFormat.Gif || (original is not null && PngMetadata.UsesPalette(original));
        using IBitmapImage? indexed = usesPalette ? service.TryCreateIndexedPngBitmap(image, cancellationToken) : null;
        service.SaveToFile(indexed ?? image, path, to, ChooseQuality(to, original));
        if (original is null)
            return;

        var change = new MetadataChange(image.Width, image.Height, edit.SwapsSides, edit.RemovesPixels);
        System.IO.File.WriteAllBytes(
            path, ImageMetadataCarrier.Carry(original, System.IO.File.ReadAllBytes(path), to, change));
    }

    private static int ChooseQuality(ClickraImageFormat format, byte[]? original) => format switch
    {
        ClickraImageFormat.Jpeg => original is null ? HighQuality : JpegMetadata.EstimateQuality(original),
        ClickraImageFormat.Heic => HeicQuality,
        _ => HighQuality,
    };

    private static string Describe(ClickraImageFormat format) => format switch
    {
        ClickraImageFormat.Jpeg => "JPG",
        ClickraImageFormat.Webp => "WebP",
        _ => format.ToString().ToUpperInvariant(),
    };
}
