using System;
using System.Collections.Generic;
using System.Linq;

namespace Clickra.Core.Modules.Doc.MarkdownPdf.Processing;

public sealed partial class MarkdownToPdfProcessor
{
    /// <summary>Line breaking for justified and centered text.</summary>
    private sealed partial class Renderer
    {
        private const string NoLineStart = "，。、；：？！）」』】》〉〕…—～％,.;:!?)]}%";
        private const string NoLineEnd = "（「『【《〈〔([{";
        private const int MaxPiecesMovedDown = 4;

        /// <summary>One line of text. The last line of a paragraph and a line before a hard break are not stretched.</summary>
        private sealed record TextLine(List<InlineDrawPiece> Pieces, bool EndsParagraph);

        /// <summary>
        /// Breaks measured text into lines. A closing mark does not start a line, an opening mark does not end one,
        /// and spaces at the end of a line do not count, so stretched lines reach the right edge.
        /// </summary>
        private List<TextLine> BreakLines(List<InlineDrawPiece?> pieces, double firstWidth, double otherWidth)
        {
            var lines = new List<TextLine>();
            var line = new List<InlineDrawPiece>();
            foreach (InlineDrawPiece? piece in pieces)
            {
                if (piece is null)
                {
                    lines.Add(FinishLine(line, endsParagraph: true));
                    line = new List<InlineDrawPiece>();
                    continue;
                }

                double available = lines.Count == 0 ? firstWidth : otherWidth;
                if (line.Count > 0 && line.Sum(item => item.Width) + TrimEnd(piece).Width > available)
                {
                    List<InlineDrawPiece> moved = TakePiecesForNextLine(line, piece, otherWidth);
                    lines.Add(FinishLine(line, endsParagraph: false));
                    line = moved;
                    if (line.Count == 0 && string.IsNullOrWhiteSpace(piece.Text)) continue;
                }
                line.Add(piece);
            }
            if (line.Count > 0 || lines.Count == 0) lines.Add(FinishLine(line, endsParagraph: true));
            return lines;
        }

        private TextLine FinishLine(List<InlineDrawPiece> line, bool endsParagraph)
        {
            if (line.Count > 0) line[^1] = TrimEnd(line[^1]);
            return new TextLine(line, endsParagraph);
        }

        private InlineDrawPiece TrimEnd(InlineDrawPiece piece)
        {
            string text = piece.Text.TrimEnd();
            return text.Length == piece.Text.Length || text.Length == 0
                ? piece
                : piece with { Text = text, Width = _graphics!.MeasureString(text, piece.Font).Width };
        }

        /// <summary>Takes back the pieces that must stay with the next one, as long as they fit the next line together.</summary>
        private List<InlineDrawPiece> TakePiecesForNextLine(List<InlineDrawPiece> line, InlineDrawPiece next, double width)
        {
            var moved = new List<InlineDrawPiece>();
            double movedWidth = TrimEnd(next).Width;
            string nextText = next.Text;
            while (line.Count > 1 && moved.Count < MaxPiecesMovedDown && MustStayTogether(line[^1].Text, nextText)
                && movedWidth + line[^1].Width <= width)
            {
                moved.Insert(0, line[^1]);
                movedWidth += line[^1].Width;
                nextText = line[^1].Text;
                line.RemoveAt(line.Count - 1);
            }
            return moved;
        }

        private static bool MustStayTogether(string left, string right)
        {
            if (left.Length == 0 || right.Length == 0) return false;
            char end = left[^1];
            char start = right[0];
            if (char.IsWhiteSpace(end) || char.IsWhiteSpace(start)) return false;
            if (NoLineStart.Contains(start) || NoLineEnd.Contains(end)) return true;
            return end != '-' && !IsCjkTypographyChar(end) && !IsCjkTypographyChar(start);
        }

        /// <summary>Lets a line end after a hyphen inside a word, which narrow columns need.</summary>
        private void AddBreakablePieces(List<InlineDrawPiece?> pieces, InlineDrawPiece piece)
        {
            int start = 0;
            for (int i = 1; i < piece.Text.Length - 1; i++)
            {
                if (piece.Text[i] != '-' || !char.IsLetter(piece.Text[i - 1]) || !char.IsLetter(piece.Text[i + 1])) continue;
                pieces.Add(CutPiece(piece, start, i + 1));
                start = i + 1;
            }
            pieces.Add(start == 0 ? piece : CutPiece(piece, start, piece.Text.Length));
        }

        private InlineDrawPiece CutPiece(InlineDrawPiece piece, int start, int end)
        {
            string text = piece.Text[start..end];
            return piece with { Text = text, Width = _graphics!.MeasureString(text, piece.Font).Width };
        }

        /// <summary>In columns, the first two and the last two lines of a paragraph stay together.</summary>
        private int CountLinesToKeep(int index, int count)
        {
            if (_template.Layout.Columns is null || count < 2) return 1;
            return index == 0 || index == count - 2 ? 2 : 1;
        }
    }
}
