using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Rendering;
using UglyToad.PdfPig.Content;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Turns PDF pictures into PNG or JPEG. JPEG data is kept as it is where possible.</summary>
internal static class PictureEncoder
{
    private const int PhotoQuality = 92;

    /// <summary>Returns null for picture formats that cannot be read here, such as JPEG 2000.</summary>
    public static EncodedPicture? Encode(PictureItem picture)
    {
        IPdfImage image = picture.Image;
        try
        {
            if (image.IsImageMask)
                return EncodeStencil(image, picture.StencilColor);

            byte[]? jpeg = picture.Jpeg;
            bool inverted = jpeg is not null && image.Decode is [> 0.5, < 0.5, ..];
            if (image.MaskImage is null && jpeg is not null && !inverted)
                return new EncodedPicture(KeepOrConvert(jpeg), true);
            if (jpeg is null && image.TryGetPng(out byte[]? png) && HasMatchingMask(picture))
                return new EncodedPicture(png, false);
            return Compose(picture, inverted);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException)) // skipcq: CS-R1008
        {
            // A damaged picture is reported to the user as skipped.
            return null;
        }
    }

    /// <summary>Encodes pixels with 4 bytes each (red, green, blue, opacity).</summary>
    public static EncodedPicture EncodeRgba(int width, int height, byte[] rgba) =>
        new(SavePng(width, height, rgba), false);

    /// <summary>Encodes pixels with 3 bytes each as JPEG, which keeps a photo of a whole page small.</summary>
    public static EncodedPicture EncodePhoto(int width, int height, byte[] rgb)
    {
        using IBitmapImage bitmap = BitmapServiceProvider.Current.LoadFromRawPixels(width, height, 3, rgb);
        return new EncodedPicture(BitmapServiceProvider.Current.EncodeJpeg(bitmap, 3, PhotoQuality), true);
    }

    private static bool HasMatchingMask(PictureItem picture) =>
        picture.Image.MaskImage is not { } mask ||
        mask.WidthInSamples == picture.Image.WidthInSamples && mask.HeightInSamples == picture.Image.HeightInSamples &&
        picture.MaskJpeg is null;

    private static EncodedPicture? Compose(PictureItem picture, bool inverted)
    {
        if (ReadPixels(picture.Image, picture.Jpeg, 3) is not { } color)
            return null;
        (int Width, int Height, byte[] Bytes)? mask =
            picture.Image.MaskImage is { } maskImage ? ReadPixels(maskImage, picture.MaskJpeg, 1) : null;
        var rgba = new byte[color.Width * color.Height * 4];
        for (int y = 0; y < color.Height; y++)
        {
            for (int x = 0; x < color.Width; x++)
            {
                int from = (y * color.Width + x) * 3, to = (y * color.Width + x) * 4;
                for (int channel = 0; channel < 3; channel++)
                    rgba[to + channel] = inverted ? (byte)(255 - color.Bytes[from + channel]) : color.Bytes[from + channel];
                rgba[to + 3] = mask is { } m ? SampleMask(m, x, y, color.Width, color.Height) : (byte)255;
            }
        }
        return EncodeRgba(color.Width, color.Height, rgba);
    }

    private static byte SampleMask((int Width, int Height, byte[] Bytes) mask, int x, int y, int width, int height)
    {
        int column = Math.Min((int)((x + 0.5) * mask.Width / width), mask.Width - 1);
        int row = Math.Min((int)((y + 0.5) * mask.Height / height), mask.Height - 1);
        return mask.Bytes[row * mask.Width + column];
    }

    /// <summary>A stencil paints one colour wherever its samples are dark.</summary>
    private static EncodedPicture? EncodeStencil(IPdfImage image, InkColor color)
    {
        int width = image.WidthInSamples, height = image.HeightInSamples, stride = (width + 7) / 8;
        if (!image.TryGetBytesAsMemory(out Memory<byte> memory) || memory.Length < stride * height)
            return null;
        bool paintsOnes = image.Decode is [> 0.5, ..];
        ReadOnlySpan<byte> bits = memory.Span;
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool isOne = (bits[y * stride + x / 8] >> (7 - x % 8) & 1) == 1;
                int to = (y * width + x) * 4;
                (rgba[to], rgba[to + 1], rgba[to + 2]) = (color.R, color.G, color.B);
                rgba[to + 3] = isOne == paintsOnes ? (byte)255 : (byte)0;
            }
        }
        return EncodeRgba(width, height, rgba);
    }

    private static (int Width, int Height, byte[] Bytes)? ReadPixels(IPdfImage image, byte[]? encoded, int channels)
    {
        if (encoded is null && !image.TryGetPng(out encoded))
            return null;
        using IBitmapImage bitmap = BitmapServiceProvider.Current.LoadFromBytes(encoded);
        return (bitmap.Width, bitmap.Height, BitmapServiceProvider.Current.EncodeRawPixels(bitmap, channels));
    }

    /// <summary>PowerPoint shows print colours (CMYK) differently from viewer to viewer, so those become RGB.</summary>
    private static byte[] KeepOrConvert(byte[] jpeg)
    {
        if (CountComponents(jpeg) != 4)
            return jpeg;
        using IBitmapImage bitmap = BitmapServiceProvider.Current.LoadFromBytes(jpeg);
        return BitmapServiceProvider.Current.EncodeJpeg(bitmap, 3, PhotoQuality);
    }

    private static int CountComponents(byte[] jpeg)
    {
        int at = 2;
        while (at + 9 < jpeg.Length && jpeg[at] == 0xFF)
        {
            byte marker = jpeg[at + 1];
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
                return jpeg[at + 9];
            at += 2 + (jpeg[at + 2] << 8 | jpeg[at + 3]);
        }
        return 3;
    }

    private static byte[] SavePng(int width, int height, byte[] rgba)
    {
        using IBitmapImage bitmap = BitmapServiceProvider.Current.LoadFromRawPixels(width, height, 4, rgba);
        using var output = new MemoryStream();
        BitmapServiceProvider.Current.SaveToStream(bitmap, output, ClickraImageFormat.Png);
        return output.ToArray();
    }
}
