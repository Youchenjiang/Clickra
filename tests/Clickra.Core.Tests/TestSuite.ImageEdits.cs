using System.Buffers.Binary;
using System.Text;
using Clickra.Core.Modules.Img.Crop.Application;
using Clickra.Core.Modules.Img.Turn.Application;
using Clickra.Core.Rendering;

namespace Clickra.Core.Tests;

/// <summary>Turning, mirroring and cropping pictures.</summary>
static partial class TestSuite
{
    private const string EditedPng = "picture.png";
    private const string EditedJpg = "picture.jpg";
    private const int ExifHeaderLength = 6;

    public static void RegisterImageEditTests(TestRunner runner)
    {
        runner.Run("Image edits: every turn moves each pixel to its place", TestPixelTurns);
        runner.Run("Image edits: mirroring writes a copy and keeps the picture", TestImageFlipUseCase);
        runner.Run("Image edits: cropping keeps exactly the chosen pixels", TestImageCropPixels);
        runner.Run("Image edits: each picture can have its own crop area", TestImageCropSeveralAreas);
        runner.Run("Image edits: a crop area outside the picture is refused", TestImageCropOutside);
        runner.Run("Image edits: crop areas are read and written the same way", TestCropAreaText);
        runner.Run("Image edits: a photo keeps its date and loses its old direction", TestPhotoMetadata);
        runner.Run("Image edits: old previews do not survive a crop", TestPhotoPreviewRemoved);
        runner.Run("Image edits: JPEG keeps colors, captions and resolution", TestJpegMetadata);
        runner.Run("Image edits: PNG keeps colors, text and resolution", TestPngMetadata);
        runner.Run("Image edits: JPEG quality follows the source", TestJpegQuality);
        runner.Run("Image edits: animations and several pages are refused", TestSeveralPicturesRefused);
        runner.Run("Image edits: a GIF keeps its exact colors", TestGifColors);
        runner.Run("Image edits: previews are shrunk and report the full size", TestImagePreview);
        runner.Run("Image edits: pictures of one size are told from turned ones", TestSameSizeOfPictures);
        runner.Run("Area frame: stays inside the picture while it moves and grows", TestAreaFrameBounds);
        runner.Run("Area frame: keeps its shape while it is resized", TestAreaFrameRatio);
    }

    private static void TestPixelTurns()
    {
        uint[] picture = [1, 2, 3, 4, 5, 6];
        AssertTurn(ImageTurn.Right, [4, 1, 5, 2, 6, 3]);
        AssertTurn(ImageTurn.Left, [3, 6, 2, 5, 1, 4]);
        AssertTurn(ImageTurn.HalfTurn, [6, 5, 4, 3, 2, 1]);
        AssertTurn(ImageTurn.MirrorHorizontal, [3, 2, 1, 6, 5, 4]);
        AssertTurn(ImageTurn.MirrorVertical, [4, 5, 6, 1, 2, 3]);

        void AssertTurn(ImageTurn turn, uint[] expected)
        {
            const int width = 3, height = 2;
            var turned = new uint[picture.Length];
            (int newWidth, int newHeight) = turn.SwapsSides() ? (height, width) : (width, height);
            PixelMover.Turn(
                new PixelMover.Plane(picture, width, height, width),
                new PixelMover.Plane(turned, newWidth, newHeight, newWidth),
                turn);
            Assert.Equal(string.Join(',', expected), string.Join(',', turned));
        }
    }

    private static void TestImageFlipUseCase() => RunWithTempDirectory(directory =>
    {
        string picture = SaveGrayPicture(directory, EditedPng, 3, 10, 20, 30, 40, 50, 60);
        byte[] before = File.ReadAllBytes(picture);

        string flipped = EditPicture(new ImageFlipUseCase(ImageFlipUseCase.HorizontalCommand), directory, picture);

        Assert.Equal("picture_flipped.png", Path.GetFileName(flipped));
        AssertGray(flipped, 3, 30, 20, 10, 60, 50, 40);
        Assert.True(before.SequenceEqual(File.ReadAllBytes(picture)), "The picture itself must not change.");
        string again = EditPicture(new ImageFlipUseCase(ImageFlipUseCase.VerticalCommand), directory, flipped);
        Assert.Equal("picture_flipped (2).png", Path.GetFileName(again));
        AssertGray(again, 3, 60, 50, 40, 30, 20, 10);
        string third = EditPicture(new ImageFlipUseCase(ImageFlipUseCase.VerticalCommand), directory, again);
        Assert.Equal("picture_flipped (3).png", Path.GetFileName(third));
    });

    private static void TestImageCropPixels() => RunWithTempDirectory(directory =>
    {
        string picture = SaveGrayPicture(directory, EditedPng, 4, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12);

        string cropped = EditPicture(new ImageCropUseCase(), directory, picture, CropOptions("1,1,2,2"));

        Assert.Equal("picture_cropped.png", Path.GetFileName(cropped));
        AssertGray(cropped, 2, 6, 7, 10, 11);
        // The same part given as a share, and an area that reaches past the edge.
        AssertGray(EditPicture(new ImageCropUseCase(), directory, picture, CropOptions("25%,33.3%,50%,66.7%")), 2, 6, 7, 10, 11);
        AssertGray(EditPicture(new ImageCropUseCase(), directory, picture, CropOptions("3,2,100,100")), 1, 12);
    });

    private static void TestImageCropSeveralAreas() => RunWithTempDirectory(directory =>
    {
        string first = SaveGrayPicture(directory, "a.png", 2, 1, 2, 3, 4);
        string second = SaveGrayPicture(directory, "b.png", 2, 5, 6, 7, 8);
        var useCase = new ImageCropUseCase();
        CropArea corner = new(new CropLength(0), new CropLength(0), new CropLength(1), new CropLength(1));

        ConversionResult result = RunEdit(
            useCase, directory, ImageCropOptions.Create([corner, CropArea.FromShare(new PixelArea(1, 1, 1, 1), 2, 2)]), first, second);

        AssertGray(result.Outputs[0], 1, 1);
        AssertGray(result.Outputs[1], 1, 8);
        Assert.False(IsValidCrop(null, first), "Cropping needs an area.");
        Assert.False(IsValidCrop(CropOptions("0,0,1"), first), "An area has four numbers.");
        Assert.False(IsValidCrop(CropOptions("0,0,1,1;0,0,1,1"), first), "Two areas need two pictures.");

        bool IsValidCrop(Dictionary<string, object>? options, params string[] files) =>
            useCase.Validate(new ConversionRequest(useCase.Command, files, options)).IsValid;
    });

    private static void TestImageCropOutside() => RunWithTempDirectory(directory =>
    {
        string picture = SaveGrayPicture(directory, EditedPng, 2, 1, 2, 3, 4);

        ConversionResult result = RunEdit(new ImageCropUseCase(), directory, CropOptions("5,0,2,2"), picture);

        Assert.True(result.Status == ConversionResultStatus.Failed, "There is nothing to keep outside the picture.");
        Assert.Equal(1, Directory.GetFiles(directory).Length);
    });

    private static void TestCropAreaText()
    {
        Assert.True(CropArea.TryParse(" 10, 20%,30.5%,40 ", out CropArea? area), "Pixels and shares can be mixed.");
        Assert.Equal("10,20%,30.5%,40", area!.ToString());
        foreach (string wrong in new[] { "", "1,2,3", "1,2,3,4,5", "a,2,3,4", "-1,0,5,5", "0,0,0,5", "0,0,5,0%" })
            Assert.False(CropArea.TryParse(wrong, out _), $"'{wrong}' is no area.");

        // A share has to lead back to the same pixels, however large the picture is.
        var pixels = new PixelArea(12345, 6789, 7654, 3211);
        CropArea share = CropArea.FromShare(pixels, 30000, 20000);
        Assert.True(CropArea.TryParse(share.ToString(), out CropArea? read), "A written area can be read.");
        Assert.Equal(pixels.ToString(), read!.ToPixels(30000, 20000).ToString()!);
    }

    private static void TestPhotoMetadata() => RunWithTempDirectory(directory =>
    {
        // Stored lying on its side: viewers show this 32 x 16 file as 16 x 32, with the dark half on top.
        string photo = SavePhoto(directory, ExifBlock(orientation: 6, width: 32, height: 16));

        string turned = EditPicture(new ImageFlipUseCase(ImageFlipUseCase.VerticalCommand), directory, photo);

        byte[] exif = ReadExif(turned);
        Assert.Equal(1, ReadExifNumber(exif, 0x0112));
        Assert.Equal(16, ReadExifNumber(exif, 0xA002));
        Assert.Equal(32, ReadExifNumber(exif, 0xA003));
        Assert.True(exif.AsSpan().IndexOf("2026:12:31 23:59:59"u8) >= 0, "The date the photo was taken has to stay.");
        using IBitmapImage image = BitmapServiceProvider.Current.LoadFromFile(turned);
        Assert.Equal(16, image.Width);
        Assert.Equal(32, image.Height);
        byte[] gray = BitmapServiceProvider.Current.EncodeRawPixels(image, 1);
        Assert.True(gray[16 * 4 + 8] > 200 && gray[16 * 28 + 8] < 60, "Flipped from top to bottom, the dark half is below.");
    });

    private static void TestPhotoPreviewRemoved()
    {
        byte[] tiff = ExifBlock(orientation: 1, width: 32, height: 16);

        byte[] turned = ExifEditor.Update(tiff, new MetadataChange(16, 32, SwapsSides: true, RemovesPixels: false)) ?? [];
        byte[] cropped = ExifEditor.Update(tiff, new MetadataChange(8, 8, SwapsSides: false, RemovesPixels: true)) ?? [];

        Assert.True(turned.AsSpan().IndexOf("PREVIEW"u8) < 0 && cropped.AsSpan().IndexOf("PREVIEW"u8) < 0, "The preview shows the old picture.");
        Assert.True(turned.AsSpan().IndexOf("MAKERNOTE"u8) >= 0, "Turning shows nothing new, so the camera's notes stay.");
        Assert.True(cropped.AsSpan().IndexOf("MAKERNOTE"u8) < 0, "The camera's notes may hold the whole picture.");
        Assert.True(ExifEditor.Update("II*\0\xFF\xFF\xFF\x7F"u8, default) is null, "A broken block is left out.");
        Assert.True(ExifEditor.Update("no"u8, default) is null, "Something else is left out.");
    }

    private static void TestJpegMetadata()
    {
        byte[] profile = [.. "ICC_PROFILE\0"u8, 1, 1, .. new byte[16], .. "RGB "u8, .. new byte[8]];
        byte[] caption = [.. "Photoshop 3.0\0"u8, .. PhotoshopResource(0x040C, "THUMBNAIL"u8), .. PhotoshopResource(0x0404, "CAPTION"u8)];
        byte[] title = [.. "http://ns.adobe.com/xap/1.0/\0<x tiff:Orientation=\"6\" dc:title=\"TITLE\"/>"u8];
        byte[] source = BuildJpeg(
            (0xE0, [.. "JFIF\0"u8, 1, 2, 1, 0, 72, 1, 44, 0, 0]), (0xE1, title), (0xE2, profile), (0xED, caption), (0xFE, "NOTE"u8.ToArray()));
        byte[] edited = BuildJpeg((0xE0, [.. "JFIF\0"u8, 1, 1, 1, 0, 96, 0, 96, 0, 0]), (0xDB, new byte[65]));

        byte[] result = ImageMetadataCarrier.Carry(
            source, edited, ClickraImageFormat.Jpeg, new MetadataChange(1, 1, SwapsSides: true, RemovesPixels: false));

        string text = Encoding.Latin1.GetString(result);
        Assert.True(text.Contains("JFIF\0\u0001\u0002\u0001\u0001\u002C\0\u0048\0\0", StringComparison.Ordinal), "The two resolutions change places.");
        Assert.False(text.Contains("\0`\0`", StringComparison.Ordinal), "The encoder's own resolution is replaced.");
        foreach (string kept in new[] { "ICC_PROFILE", "CAPTION", "NOTE", "TITLE", "tiff:Orientation=\"1\"" })
            Assert.True(text.Contains(kept, StringComparison.Ordinal), $"{kept} has to stay.");
        Assert.False(text.Contains("THUMBNAIL", StringComparison.Ordinal), "The stored preview is outdated.");
        Assert.True(result.AsSpan().EndsWith(edited.AsSpan(20)), "The edited picture itself stays as it is.");

        byte[] print = BuildJpeg((0xE2, [.. "ICC_PROFILE\0"u8, 1, 1, .. new byte[16], .. "CMYK"u8, .. new byte[8]]));
        byte[] screen = ImageMetadataCarrier.Carry(print, edited, ClickraImageFormat.Jpeg, default);
        Assert.False(Encoding.Latin1.GetString(screen).Contains("ICC_PROFILE", StringComparison.Ordinal), "A print profile does not fit the new picture.");
        byte[] motion = BuildJpeg((0xE1, [.. "http://ns.adobe.com/xap/1.0/\0<x GCamera:MotionPhoto=\"1\"/>"u8]));
        Assert.False(
            Encoding.Latin1.GetString(ImageMetadataCarrier.Carry(motion, edited, ClickraImageFormat.Jpeg, default)).Contains("xap", StringComparison.Ordinal),
            "The video of a motion photo is not carried over, so nothing may point to it.");
    }

    private static void TestPngMetadata()
    {
        byte[] resolution = [0, 0, 0x0B, 0x13, 0, 0, 0x2E, 0x23, 1];
        byte[] source = BuildPng(6, ("iCCP", "PROFILE"u8.ToArray()), ("pHYs", resolution), ("tEXt", "Title\0HELLO"u8.ToArray()),
            ("tEXt", "Raw profile type exif\0OLD"u8.ToArray()), ("gAMA", new byte[4]), ("eXIf", ExifBlock(8, 32, 16)));
        byte[] edited = BuildPng(6, ("gAMA", [1, 1, 1, 1]), ("sRGB", [0]), ("IDAT", "PIXELS"u8.ToArray()));

        byte[] result = ImageMetadataCarrier.Carry(
            source, edited, ClickraImageFormat.Png, new MetadataChange(16, 32, SwapsSides: true, RemovesPixels: false));

        string text = Encoding.Latin1.GetString(result);
        foreach (string kept in new[] { "PROFILE", "HELLO", "2026:12:31", "PIXELS", "IEND" })
            Assert.True(text.Contains(kept, StringComparison.Ordinal), $"{kept} has to stay.");
        foreach (string dropped in new[] { "gAMA", "sRGB", "Raw profile", "PREVIEW" })
            Assert.False(text.Contains(dropped, StringComparison.Ordinal), $"{dropped} does not fit the edited picture.");
        int place = result.AsSpan().IndexOf("pHYs"u8) + 4;
        Assert.True(result.AsSpan(place, 9).SequenceEqual(new byte[] { 0, 0, 0x2E, 0x23, 0, 0, 0x0B, 0x13, 1 }), "The two resolutions change places.");
        Assert.False(PngMetadata.UsesPalette(source), "Color type 6 has no palette.");
        Assert.True(PngMetadata.UsesPalette(BuildPng(3)), "Color type 3 has a palette.");
    }

    private static void TestJpegQuality()
    {
        Assert.Equal(97, JpegMetadata.EstimateQuality(BuildJpeg((0xDB, Table(1)))));
        Assert.Equal(85, JpegMetadata.EstimateQuality(BuildJpeg((0xDB, Table(58)))));
        // 64 entries of 12 are a fifth of the standard table: quality 90.
        Assert.Equal(90, JpegMetadata.EstimateQuality(BuildJpeg((0xDB, [1, .. new byte[64], .. Table(12)]))));
        Assert.Equal(97, JpegMetadata.EstimateQuality([]));

        static byte[] Table(byte value) => [0, .. Enumerable.Repeat(value, 64)];
    }

    private static void TestSeveralPicturesRefused() => RunWithTempDirectory(directory =>
    {
        string animated = Path.Combine(directory, EditedPng);
        File.WriteAllBytes(animated, BuildPng(6, ("acTL", new byte[8]), ("IDAT", [])));
        ConversionResult result = RunEdit(new ImageFlipUseCase(ImageFlipUseCase.HorizontalCommand), directory, null, animated);
        Assert.True(result.Status == ConversionResultStatus.Failed, "Only the first frame would be left.");
        Assert.True(result.Error!.Contains(EditedPng, StringComparison.Ordinal), $"The message names the file: {result.Error}");

        string webp = Path.Combine(directory, "picture.webp");
        File.WriteAllBytes(webp, [.. "RIFF\0\0\0\0WEBPVP8X"u8, 10, 0, 0, 0, 0x02, .. new byte[9]]);
        Assert.True(ImageFormats.HasSeveralPictures(webp, ClickraImageFormat.Webp), "The animation flag is set.");
        Assert.Equal(2, TiffPages.Count(BuildTiff(0, 0)));
        Assert.Equal(1, TiffPages.Count(BuildTiff(0, 1)));
        Assert.Equal(0, TiffPages.Count("not a picture"u8));
    });

    private static void TestGifColors() => RunWithTempDirectory(directory =>
    {
        IBitmapService service = BitmapServiceProvider.Current;
        byte[] levels = Enumerable.Range(0, 200).Select(value => (byte)value).ToArray();
        string picture = Path.Combine(directory, "picture.gif");
        using (IBitmapImage image = service.LoadFromRawPixels(20, 10, 1, levels))
        using (FileStream file = File.Create(picture))
            ManagedGifEncoder.EncodeBgra32(file, levels.SelectMany(value => new byte[] { value, value, value, 255 }).ToArray(), 20, 10, 80);

        string turned = EditPicture(new ImageFlipUseCase(ImageFlipUseCase.HorizontalCommand), directory, picture);

        AssertGray(turned, 20, Enumerable.Range(0, 200).Select(index => (byte)(index / 20 * 20 + 19 - index % 20)).ToArray());
    });

    private static void TestImagePreview() => RunWithTempDirectory(directory =>
    {
        string photo = SavePhoto(directory, ExifBlock(orientation: 6, width: 32, height: 16));

        ImagePreview preview = ImagePreviewQuery.Load(photo, longestSide: 8);

        Assert.Equal("16 x 32", $"{preview.Width} x {preview.Height}");
        using IBitmapImage small = BitmapServiceProvider.Current.LoadFromBytes(preview.Png);
        Assert.Equal("4 x 8", $"{small.Width} x {small.Height}");
    });

    private static void TestSameSizeOfPictures() => RunWithTempDirectory(directory =>
    {
        string Save(string folder, ushort orientation) =>
            SavePhoto(Directory.CreateDirectory(Path.Combine(directory, folder)).FullName, ExifBlock(orientation, width: 32, height: 16));

        string photo = Save("a", 1), another = Save("b", 1), turned = Save("c", 6);

        Assert.True(ImagePreviewQuery.HaveSameSize([photo, another], CancellationToken.None), "Both are 32 x 16.");
        Assert.False(ImagePreviewQuery.HaveSameSize([photo, turned], CancellationToken.None), "The turned one is shown 16 x 32.");
    });

    private static void TestAreaFrameBounds()
    {
        const double width = 100, height = 50;
        var frame = new AreaFrame(10, 10, 40, 30);
        Assert.Equal(new AreaFrame(70, 30, 100, 50).ToString(), frame.Move(500, 500, width, height).ToString());
        Assert.Equal(new AreaFrame(0, 0, 30, 20).ToString(), frame.Move(-500, -500, width, height).ToString());
        Assert.Equal(new AreaFrame(10, 0, 40, 30).ToString(), frame.Resize(AreaEdges.Top, 99, -5, null, width, height).ToString());
        Assert.Equal(new AreaFrame(10, 10, 100, 50).ToString(), frame.Resize(AreaEdges.Right | AreaEdges.Bottom, 500, 500, null, width, height).ToString());
        // Pulling an edge past the other one stops before the frame is empty.
        Assert.Equal(new AreaFrame(39, 10, 40, 30).ToString(), frame.Resize(AreaEdges.Left, 90, 0, null, width, height).ToString());
        Assert.Equal(new AreaFrame(20, 5, 60, 45).ToString(), AreaFrame.Draw(60, 45, 20, 5, null, width, height).ToString());
        Assert.Equal(new PixelArea(0, 0, 1, 1).ToString(), new AreaFrame(0, 0, 0.2, 0.2).ToPixels(100, 50).ToString());
        Assert.Equal(new PixelArea(99, 49, 1, 1).ToString(), new AreaFrame(99.9, 49.9, 100, 50).ToPixels(100, 50).ToString());
    }

    private static void TestAreaFrameRatio()
    {
        const double width = 100, height = 50, square = 1, wide = 2;
        var frame = new AreaFrame(10, 10, 30, 30);
        Assert.Equal(new AreaFrame(10, 10, 45, 45).ToString(), frame.Resize(AreaEdges.Right | AreaEdges.Bottom, 45, 20, square, width, height).ToString());
        Assert.Equal(new AreaFrame(10, 10, 50, 50).ToString(), frame.Resize(AreaEdges.Right | AreaEdges.Bottom, 90, 20, square, width, height).ToString());
        // An edge in the middle grows evenly to both sides and stops at the nearer border.
        Assert.Equal(new AreaFrame(10, 5, 40, 35).ToString(), frame.Resize(AreaEdges.Right, 40, 0, square, width, height).ToString());
        Assert.Equal(new AreaFrame(10, 0, 50, 40).ToString(), frame.Resize(AreaEdges.Right, 90, 0, square, width, height).ToString());
        Assert.Equal(new AreaFrame(0, 0, 100, 50).ToString(), AreaFrame.Whole(width, height).Fit(wide).ToString());
        Assert.Equal(new AreaFrame(25, 0, 75, 50).ToString(), AreaFrame.Whole(width, height).Fit(square).ToString());
        Assert.Equal(new AreaFrame(10, 10, 30, 20).ToString(), AreaFrame.Draw(10, 10, 30, 12, wide, width, height).ToString());
    }

    private static Dictionary<string, object> CropOptions(string area) => new() { [ImageCropOptions.AreaKey] = area };

    private static ConversionResult RunEdit(IConversionUseCase useCase, string directory, Dictionary<string, object>? options, params string[] files)
    {
        ConversionPlan plan = useCase.Plan(new ConversionRequest(useCase.Command, files, options, directory, TrackTaskLifecycle: false));
        return useCase.ExecuteAsync(plan, CreateNoOpConversionInteraction(), null).GetAwaiter().GetResult();
    }

    private static string EditPicture(IConversionUseCase useCase, string directory, string file, Dictionary<string, object>? options = null)
    {
        ConversionResult result = RunEdit(useCase, directory, options, file);
        Assert.True(result.Status == ConversionResultStatus.Succeeded, $"{useCase.Command} failed: {result.Error}");
        Assert.False(Directory.GetFiles(directory).Any(path => path.EndsWith(".tmp", StringComparison.Ordinal)), "No unfinished file may stay behind.");
        return result.Outputs.Single();
    }

    private static string SaveGrayPicture(string directory, string name, int width, params byte[] levels)
    {
        string path = Path.Combine(directory, name);
        IBitmapService service = BitmapServiceProvider.Current;
        using IBitmapImage image = service.LoadFromRawPixels(width, levels.Length / width, 1, levels);
        service.SaveToFile(image, path, ImageFormats.FromExtension(Path.GetExtension(name)));
        return path;
    }

    private static void AssertGray(string path, int width, params byte[] levels)
    {
        using IBitmapImage image = BitmapServiceProvider.Current.LoadFromFile(path);
        Assert.Equal(width, image.Width);
        Assert.Equal(string.Join(',', levels), string.Join(',', BitmapServiceProvider.Current.EncodeRawPixels(image, 1)));
    }

    /// <summary>A 32 x 16 photo, dark on the left and light on the right, with the given EXIF block.</summary>
    private static string SavePhoto(string directory, byte[] exif)
    {
        byte[] levels = Enumerable.Range(0, 32 * 16).Select(index => index % 32 < 16 ? (byte)20 : (byte)240).ToArray();
        string path = SaveGrayPicture(directory, EditedJpg, 32, levels);
        byte[] photo = File.ReadAllBytes(path);
        byte[] segment = JpegSegment(0xE1, [.. "Exif\0\0"u8, .. exif]);
        File.WriteAllBytes(path, [.. photo[..2], .. segment, .. photo[2..]]);
        return path;
    }

    private static byte[] BuildJpeg(params (byte Marker, byte[] Data)[] segments) =>
        [0xFF, 0xD8, .. segments.SelectMany(segment => JpegSegment(segment.Marker, segment.Data)), 0xFF, 0xDA, 0, 2, 0xFF, 0xD9];

    private static byte[] JpegSegment(byte marker, byte[] data) =>
        [0xFF, marker, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data];

    private static byte[] PhotoshopResource(ushort id, ReadOnlySpan<byte> data) =>
        [.. "8BIM"u8, (byte)(id >> 8), (byte)id, 0, 0, 0, 0, 0, (byte)data.Length, .. data, .. new byte[data.Length & 1]];

    private static byte[] BuildPng(byte colorType, params (string Type, byte[] Data)[] chunks)
    {
        byte[] header = [0, 0, 0, 1, 0, 0, 0, 1, 8, colorType, 0, 0, 0];
        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            .. chunks.Prepend(("IHDR", header)).Append(("IEND", []))
                .SelectMany(chunk => ImageDpiMetadataHelper.BuildPngChunk(Encoding.ASCII.GetBytes(chunk.Item1), chunk.Item2)),
        ];
    }

    /// <summary>A TIFF with one directory per kind: 0 is a page and 1 a small preview.</summary>
    private static byte[] BuildTiff(params byte[] kinds)
    {
        const int directorySize = 2 + 12 + 4;
        IEnumerable<byte> Directory(byte kind, int index) =>
        [
            1, 0, 0xFE, 0, 4, 0, 1, 0, 0, 0, kind, 0, 0, 0,
            index == kinds.Length - 1 ? (byte)0 : (byte)(8 + directorySize * (index + 1)), 0, 0, 0,
        ];
        return [.. "II*\0"u8, 8, 0, 0, 0, .. kinds.SelectMany(Directory)];
    }

    /// <summary>
    /// A camera's block: direction and date in the main part, the size and the camera's own notes in the details,
    /// and a preview at the end.
    /// </summary>
    private static byte[] ExifBlock(ushort orientation, ushort width, ushort height)
    {
        const int main = 8, details = main + 2 + 3 * 12 + 4, preview = details + 2 + 3 * 12 + 4, data = preview + 2 + 2 * 12 + 4;
        const int notes = data + 20, picture = notes + 9;
        byte[] block = new byte[picture + 7];
        "MM\0*"u8.CopyTo(block);
        BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(4), main);
        WriteDirectory(main, preview, (0x0112, 3, 1, orientation << 16), (0x0132, 2, 20, data), (0x8769, 4, 1, details));
        WriteDirectory(details, 0, (0x927C, 7, 9, notes), (0xA002, 3, 1, width << 16), (0xA003, 4, 1, height));
        WriteDirectory(preview, 0, (0x0201, 4, 1, picture), (0x0202, 4, 1, 7));
        "2026:12:31 23:59:59\0"u8.CopyTo(block.AsSpan(data));
        "MAKERNOTE"u8.CopyTo(block.AsSpan(notes));
        "PREVIEW"u8.CopyTo(block.AsSpan(picture));
        return block;

        void WriteDirectory(int at, int next, params (ushort Tag, ushort Type, int Count, int Value)[] entries)
        {
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(at), (ushort)entries.Length);
            at += 2;
            foreach ((ushort tag, ushort type, int count, int value) in entries)
            {
                BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(at), tag);
                BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(at + 2), type);
                BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(at + 4), count);
                BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(at + 8), value);
                at += 12;
            }
            BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(at), next);
        }
    }

    private static byte[] ReadExif(string jpeg)
    {
        byte[] file = File.ReadAllBytes(jpeg);
        int at = file.AsSpan().IndexOf("Exif\0\0"u8);
        Assert.True(at > 0, "The photo has to keep its EXIF data.");
        int length = BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at - 2)) - 2;
        return file.AsSpan(at + ExifHeaderLength, length - ExifHeaderLength).ToArray();
    }

    /// <summary>A number from the block <see cref="ExifBlock"/> builds, wherever its entry stands.</summary>
    private static long ReadExifNumber(byte[] exif, ushort tag)
    {
        Span<byte> name = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(name, tag);
        int at = exif.AsSpan().IndexOf(name);
        return BinaryPrimitives.ReadUInt16BigEndian(exif.AsSpan(at + 2)) == 3
            ? BinaryPrimitives.ReadUInt16BigEndian(exif.AsSpan(at + 8))
            : BinaryPrimitives.ReadUInt32BigEndian(exif.AsSpan(at + 8));
    }
}
