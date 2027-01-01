using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Img.Crop.Application;

/// <summary>
/// The part of a picture to keep, written as "left,top,width,height". Each number counts pixels, or is a share of
/// the picture when it ends in %, so one text can describe the same part of pictures of any size.
/// </summary>
public sealed record CropArea(CropLength Left, CropLength Top, CropLength Width, CropLength Height)
{
    private const char Separator = ',';

    /// <summary>The same part of a picture of any size.</summary>
    public static CropArea FromShare(PixelArea area, int width, int height) => new(
        CropLength.Share(area.X, width),
        CropLength.Share(area.Y, height),
        CropLength.Share(area.Width, width),
        CropLength.Share(area.Height, height));

    public static bool TryParse(string? text, [NotNullWhen(true)] out CropArea? area)
    {
        area = null;
        string[] parts = (text ?? "").Split(Separator, StringSplitOptions.TrimEntries);
        if (parts.Length != 4
            || !CropLength.TryParse(parts[0], out CropLength left)
            || !CropLength.TryParse(parts[1], out CropLength top)
            || !CropLength.TryParse(parts[2], out CropLength width)
            || !CropLength.TryParse(parts[3], out CropLength height)
            || width.Value <= 0
            || height.Value <= 0)
        {
            return false;
        }
        area = new CropArea(left, top, width, height);
        return true;
    }

    /// <summary>The part inside a picture of this size, or null when the two do not overlap.</summary>
    public PixelArea? ToPixels(int width, int height)
    {
        double left = Left.In(width), top = Top.In(height);
        if (left >= width || top >= height)
            return null;
        return new AreaFrame(left, top, Math.Min(width, left + Width.In(width)), Math.Min(height, top + Height.In(height)))
            .ToPixels(width, height);
    }

    public override string ToString() => string.Join(Separator, Left, Top, Width, Height);
}

/// <summary>A number of pixels, or a share of a picture's side in percent.</summary>
public readonly record struct CropLength(double Value, bool IsPercent = false)
{
    private const double Hundred = 100;

    public static CropLength Share(double pixels, int side) => new(pixels * Hundred / side, IsPercent: true);

    public static bool TryParse(string text, out CropLength length)
    {
        bool isPercent = text.EndsWith('%');
        bool isNumber = double.TryParse(
            isPercent ? text[..^1] : text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value);
        length = new CropLength(value, isPercent);
        return isNumber;
    }

    public double In(int side) => IsPercent ? Value * side / Hundred : Value;

    /// <summary>Enough digits to find the same pixel again in the largest pictures.</summary>
    public override string ToString() => Value.ToString("0.######", CultureInfo.InvariantCulture) + (IsPercent ? "%" : "");
}
