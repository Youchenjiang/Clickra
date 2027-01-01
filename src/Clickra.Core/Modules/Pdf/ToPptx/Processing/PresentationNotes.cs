using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing;

/// <summary>What the user should know about the finished presentation, by page number.</summary>
internal sealed class PresentationNotes
{
    /// <summary>Pages whose text was recognized from a picture and can hold mistakes.</summary>
    public List<int> Recognized { get; } = [];

    /// <summary>Scanned pages that stayed pictures.</summary>
    public List<int> KeptAsPicture { get; } = [];

    /// <summary>Pages with a picture in a format that cannot be read.</summary>
    public List<int> MissingPictures { get; } = [];

    /// <summary>Set when text recognition did not start.</summary>
    public RecognitionProblem? Problem { get; set; }
}
