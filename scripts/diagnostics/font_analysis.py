"""Analyze font usage per page: detect missing glyphs, CJK font coverage."""
import argparse
import fitz
from collections import Counter
from _pdf_utils import SOURCES, CJK_FONT_NAMES, raw_span_text


def _categorize_char(c):
    o = ord(c)
    if o <= 127:
        return None
    if o < 0x4E00:
        return "latin_ext"
    if o <= 0x9FFF:
        return "cjk"
    if o <= 0x303F:
        return "symbols"
    if o <= 0x30FF:
        return "kana"
    return "other"


def _iter_spans(page):
    for b in page.get_text("rawdict")["blocks"]:
        for line in b.get("lines", []):
            yield from line.get("spans", [])


def _record_span(span, font_counter, font_chars, font_ranges):
    font = span.get("font", "unknown")
    text = raw_span_text(span)
    font_counter[font] += len(text)
    if font not in font_chars:
        font_chars[font] = set()
        font_ranges[font] = set()
    for ch in text:
        font_chars[font].add(ch)
        cat = _categorize_char(ch)
        if cat:
            font_ranges[font].add(cat)


def _collect_page_fonts(page):
    font_counter = Counter()
    font_chars = {}
    font_ranges = {}
    for span in _iter_spans(page):
        _record_span(span, font_counter, font_chars, font_ranges)
    return font_counter, font_chars, font_ranges


def _is_cjk_font(font):
    return any(cjk in font for cjk in CJK_FONT_NAMES)


def _print_latin_in_cjk_fonts(font_chars):
    issues = {}
    for font, chars in font_chars.items():
        latin_chars = [ch for ch in chars if 0x0080 <= ord(ch) <= 0x024F]
        if latin_chars and _is_cjk_font(font):
            issues[font] = latin_chars[:5]
    if not issues:
        return
    print("  ** Potential issues:")
    for font, chars in issues.items():
        print(f"    {font}: CJK font rendering Latin chars: {[repr(ch) for ch in chars]}")


def analyze_fonts(pdf_path, pages=None):
    doc = fitz.open(str(pdf_path))
    pages = pages or list(range(1, len(doc) + 1))

    for p in pages:
        font_counter, font_chars, font_ranges = _collect_page_fonts(doc[p - 1])
        print(f"\n=== Page {p} ===")
        for font, count in font_counter.most_common(10):
            flag = " [CJK]" if _is_cjk_font(font) else ""
            print(f"  {font}: {count} chars, {len(font_chars[font])} unique, ranges={font_ranges[font]}{flag}")
        _print_latin_in_cjk_fonts(font_chars)

    doc.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Analyze PDF font usage")
    parser.add_argument("pdf", help="PDF path or source key")
    parser.add_argument("--pages", nargs="*", type=int, help="Pages to analyze")
    args = parser.parse_args()
    key = args.pdf
    pdf = SOURCES.get(key, key)
    analyze_fonts(pdf, args.pages)
