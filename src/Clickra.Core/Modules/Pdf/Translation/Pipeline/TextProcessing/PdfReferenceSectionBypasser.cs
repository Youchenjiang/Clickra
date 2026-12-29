using System;
using System.Collections.Generic;
using Clickra.Core.Modules.Pdf.Translation.Model;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline.TextProcessing;

    internal static class PdfReferenceSectionBypasser
    {
        /// <summary>
        /// Marks bibliography entries as bypassed from the REFERENCES heading through the next major section.
        /// Heading itself remains translatable (e.g. REFERENCES → 參考文獻).
        /// </summary>
        public static void Apply(
            List<List<PdfParagraph>> allPages,
            double[] pageWidths,
            Func<List<PdfParagraph>, double, List<PdfParagraph>> getPageReadingOrder)
        {
            bool inSection = false;

            for (int p = 0; p < allPages.Count; p++)
            {
                double pageWidth = p < pageWidths.Length ? pageWidths[p] : 595.0;
                foreach (var para in getPageReadingOrder(allPages[p], pageWidth))
                {
                    inSection = ApplyToParagraph(para, p + 1, inSection);
                }
            }
        }

        /// <summary>Handles one paragraph and returns whether the next one is still inside the bibliography.</summary>
        private static bool ApplyToParagraph(PdfParagraph para, int pageNumber, bool inSection)
        {
            if (ReferenceSectionDetector.IsHeading(para))
            {
                ClickraDebug.LogReferenceState(pageNumber, "start", para.TextWithPlaceholders);
                return true;
            }
            if (!inSection) return false;

            if (ReferenceSectionDetector.IsTerminator(para))
            {
                ClickraDebug.LogReferenceState(pageNumber, "stop", para.TextWithPlaceholders);
                return false;
            }

            // Once the bibliography heading is reached, every
            // paragraph belongs to the reference section until an
            // explicit major-section terminator. Continuation lines
            // may start with lowercase words or an author initial and
            // must not be translated merely because they fail the
            // numbered-entry heuristic (e.g. ASTER [25]).
            if (!para.IsTable) para.IsBypassed = true;
            return true;
        }
    }
