namespace Clickra.Core.Modules.Img.Crop.Application;

/// <summary>Option key that says which part of each picture to keep.</summary>
public static class ImageCropOptions
{
    /// <summary>One <see cref="CropArea"/> for every picture, or one per picture in the order of the files.</summary>
    public const string AreaKey = "area";

    private const char Separator = ';';

    public static Dictionary<string, object> Create(IEnumerable<CropArea> areas) =>
        new(StringComparer.Ordinal) { [AreaKey] = string.Join(Separator, areas) };

    /// <summary>The areas in the option, or null when it is missing or one of them cannot be read.</summary>
    public static IReadOnlyList<CropArea>? Read(IReadOnlyDictionary<string, object>? options)
    {
        if (options?.GetValueOrDefault(AreaKey) is not string text)
            return null;

        var areas = new List<CropArea>();
        foreach (string part in text.Split(Separator))
        {
            if (!CropArea.TryParse(part, out CropArea? area))
                return null;
            areas.Add(area);
        }
        return areas;
    }
}
