using System;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Doc.Shared.Application;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>Has Word convert the text of an open document between Simplified and Traditional Chinese.</summary>
internal static class WordChineseRewriter
{
    private const string LogArea = "OfficeInterop";
    private const int SimplifiedToTraditional = 0;
    private const int TraditionalToSimplified = 1;
    private const int MainText = 1;

    /// <summary>The number of Word's last kind of text; 2 to 17 are notes, comments, text boxes, headers and footers.</summary>
    private const int LastKind = 17;

    /// <param name="throwIfStopped">Runs between two parts of the document, which can take long.</param>
    public static void Rewrite(IOfficeObject document, ChineseRewrite rewrite, Action throwIfStopped)
    {
        // Otherwise Word would record the whole conversion as a change to accept or reject.
        int tracksChanges = document.GetInt32("TrackRevisions");
        document.Set("TrackRevisions", false);

        using (IOfficeObject texts = document.GetObject("StoryRanges"))
        {
            ConvertAll(texts.GetItem(MainText), rewrite, throwIfStopped);
            for (int kind = MainText + 1; kind <= LastKind; kind++)
                ConvertKind(texts, kind, rewrite, throwIfStopped);
        }

        document.Set("TrackRevisions", tracksChanges != 0);
    }

    /// <summary>A document has only some kinds of text, and Word refuses the others.</summary>
    private static void ConvertKind(IOfficeObject texts, int kind, ChineseRewrite rewrite, Action throwIfStopped)
    {
        try
        {
            ConvertAll(texts.GetItem(kind), rewrite, throwIfStopped);
        }
        catch (ComCallException ex)
        {
            // What Word leaves out here is converted afterwards with Clickra's own words.
            ClickraLog.Info(LogArea, $"No conversion by Word for text kind {kind}: 0x{ex.HResult:X8}");
        }
    }

    /// <summary>Converts a text and those linked to it, such as the headers of the other sections.</summary>
    private static void ConvertAll(IOfficeObject first, ChineseRewrite rewrite, Action throwIfStopped)
    {
        for (IOfficeObject? range = first; range is not null;)
        {
            IOfficeObject? next;
            using (range)
            {
                throwIfStopped();
                bool toTraditional = rewrite.Target == ChineseScript.Traditional;
                // Direction, whether whole words change, and whether to use the character forms of Taiwan.
                range.Call(
                    "TCSCConverter",
                    toTraditional ? SimplifiedToTraditional : TraditionalToSimplified,
                    rewrite.WithWording,
                    toTraditional);
                next = range.GetOptionalObject("NextStoryRange");
            }
            range = next;
        }
    }
}
