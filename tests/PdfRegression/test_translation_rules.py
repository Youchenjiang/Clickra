"""Integration tests for Clickra translation rules.

Verifies that translated PDFs comply with translation_rules.md §2 bypass rules.
Run: python tests/PdfRegression/test_translation_rules.py
"""
import fitz
import re
import sys
from pdf_test_common import CheckResults, SOURCE_DIR, SOURCE_MAP, TRANSLATED_DIR, TRANSLATED_MAP

CJK_RE = re.compile(r"[\u4e00-\u9fff]")
ENG_RE = re.compile(r"[A-Za-z]{3,}")
MONO_FONTS = ("Courier", "Console", "Inconsolata", "Typewriter", "NimbusMon", "MonL", "cmtt", "ectt", "sftt", "Teletype", "Mono", "Code")
CJK_FONT_NAMES = ("DFKai", "JhengHei", "YaHei", "SimSun", "MingLiU", "PMingLiU")

REF_HEADING_RE = re.compile(
    r"^(\d{1,2})\.\s*(?:REFERENCES?|BIBLIOGRAPHY)\s*\.?\s*$|"
    r"^(?:REFERENCES?|BIBLIOGRAPHY)$|^參考文獻$",
    re.IGNORECASE
)
REF_TERMINATORS = re.compile(
    r"^APPENDIX|^Appendix\s+[A-Z]|^[A-Z]\.\s+|^WORK\s+DIVISION|^ACKNOWLEDGMENT|^ACKNOWLEDGEMENT|"
    r"^\d+\.\s+(?!REFERENCE)",
    re.IGNORECASE
)

results = CheckResults()


def get_diagram_regions(page):
    regions = []
    page_w = page.rect.width
    page_h = page.rect.height
    for d in page.get_drawings():
        r = fitz.Rect(d["rect"])
        if r.width > page_w * 0.85 or r.height > page_h * 0.85:
            continue
        if r.width < 30 or r.height < 20:
            continue
        if (r.width > 80 and r.height > 30) or (r.width > 30 and r.height > 60):
            regions.append(r)
    return regions


def is_mono_font(font_name):
    return any(m in font_name for m in MONO_FONTS)


def text_blocks(page):
    return [b for b in page.get_text("dict")["blocks"] if b.get("type") == 0]


def text_of(line):
    return "".join(s.get("text", "") for s in line["spans"]).strip()


def rect_of(line):
    boxes = [s["bbox"] for s in line["spans"]]
    return fitz.Rect(min(b[0] for b in boxes), min(b[1] for b in boxes),
                     max(b[2] for b in boxes), max(b[3] for b in boxes))


def text_lines(page):
    """Each line that has text, with that text."""
    for block in text_blocks(page):
        for line in block.get("lines", []):
            if text := text_of(line):
                yield line, text


def open_pair(pdf_key, fixture_name):
    """The source and the translated document, or None after a failed check when one is missing."""
    src_path = SOURCE_DIR / SOURCE_MAP[pdf_key]
    trans_path = TRANSLATED_DIR / TRANSLATED_MAP[pdf_key]
    if not src_path.exists() or not trans_path.exists():
        results.check(f"{pdf_key}: {fixture_name} fixtures exist", False, f"{src_path} / {trans_path}")
        return None
    return fitz.open(str(src_path)), fitz.open(str(trans_path))


def reference_lines(doc):
    """The page number, line and text of every line inside a references section."""
    in_refs = False
    for page_no, page in enumerate(doc):
        for line, text in text_lines(page):
            if REF_HEADING_RE.match(text):
                in_refs = True
            elif in_refs and REF_TERMINATORS.match(text):
                in_refs = False
            elif in_refs:
                yield page_no, line, text


def first_text(page):
    blocks = page.get_text("dict")["blocks"]
    return "".join(s.get("text", "") for s in blocks[0]["lines"][0]["spans"][:1]) if blocks else ""


def is_short_right_text(line, text):
    return len(text) < 60 and ENG_RE.search(text) and min(s["bbox"][0] for s in line["spans"]) > 200


# ============================================================
# Test: §2.F References section bypass
# ============================================================
def test_references_bypass(pdf_key):
    print(f"\n--- §2.F References bypass: {pdf_key} ---")
    docs = open_pair(pdf_key, "references")
    if docs is None:
        return

    src_doc, trans_doc = docs
    violations = [
        f"p{page_no + 1}: '{text[:40]}'"
        for page_no, line, text in reference_lines(src_doc)
        if is_short_right_text(line, text) and CJK_RE.search(first_text(trans_doc[page_no]))
    ]

    results.check(f"{pdf_key}: references not translated", len(violations) == 0,
                  f"{len(violations)} violations" if violations else "")

    src_doc.close()
    trans_doc.close()


# ============================================================
# Test: §2.D Author block bypass
# ============================================================
def test_author_block(pdf_key):
    print(f"\n--- §2.D Author block: {pdf_key} ---")
    trans_path = TRANSLATED_DIR / TRANSLATED_MAP[pdf_key]
    if not trans_path.exists():
        results.check(f"{pdf_key}: author fixture exists", False, str(trans_path))
        return

    trans_doc = fitz.open(str(trans_path))
    page = trans_doc[0]
    text = page.get_text()
    lines = text.split("\n")

    author_violations = []
    for line in lines[:15]:
        stripped = line.strip()
        if not stripped:
            continue
        is_author_line = re.match(r"^[A-Z][a-z]+\s[A-Z]", stripped) or "@" in stripped
        if is_author_line and CJK_RE.search(stripped) and ENG_RE.search(stripped):
            author_violations.append(stripped)

    results.check(f"{pdf_key}: author names not translated", len(author_violations) == 0,
                  f"found: {author_violations[:3]}" if author_violations else "")

    trans_doc.close()


def is_diagram_label(text):
    return (len(text) <= 20 and ENG_RE.search(text)
            and not re.match(r"^\d|^\(|^Fig|^Table|^Note|^http", text))


def center_distance(a, b):
    dx = (a.x0 + a.x1) / 2 - (b.x0 + b.x1) / 2
    dy = (a.y0 + a.y1) / 2 - (b.y0 + b.y1) / 2
    return (dx ** 2 + dy ** 2) ** 0.5


def has_translation_near(label, block):
    around = fitz.Rect(label.x0 - 15, label.y0 - 15, label.x1 + 15, label.y1 + 15)
    translated = (rect_of(line) for line in block.get("lines", []) if CJK_RE.search(text_of(line)))
    return any(around.intersects(rect) and center_distance(rect, label) < 40 for rect in translated)


def count_translated_labels(src_page, trans_page):
    labels = [rect_of(line) for line, text in text_lines(src_page) if is_diagram_label(text)]
    blocks = text_blocks(trans_page)
    return sum(has_translation_near(label, block) for label in labels for block in blocks)


# ============================================================
# Test: §2.A Diagram labels not translated
# ============================================================
def test_diagram_labels(pdf_key):
    print(f"\n--- §2.A Diagram labels: {pdf_key} ---")
    docs = open_pair(pdf_key, "diagram")
    if docs is None:
        return

    src_doc, trans_doc = docs
    total_violations = sum(count_translated_labels(src, trans) for src, trans in zip(src_doc, trans_doc))

    results.check(f"{pdf_key}: diagram labels not translated", total_violations == 0,
                  f"{total_violations} labels translated" if total_violations else "")

    src_doc.close()
    trans_doc.close()


# ============================================================
# Test: §3.B Simplified chars (PostProcessTranslation)
# ============================================================
def test_simplified_chars(pdf_key):
    print(f"\n--- §3.B Simplified chars: {pdf_key} ---")
    trans_path = TRANSLATED_DIR / TRANSLATED_MAP[pdf_key]
    if not trans_path.exists():
        results.check(f"{pdf_key}: simplified-char fixture exists", False, str(trans_path))
        return

    from opencc import OpenCC
    cc = OpenCC("s2tw")

    trans_doc = fitz.open(str(trans_path))
    total_simp = 0
    simp_details = []

    for p, page in enumerate(trans_doc):
        text = page.get_text()
        for c in text:
            if CJK_RE.match(c) and cc.convert(c) != c:
                total_simp += 1
                if len(simp_details) < 10:
                    simp_details.append(f"p{p+1}: {c} (U+{ord(c):04X})")

    results.check(f"{pdf_key}: simplified chars < 10", total_simp < 10,
                  f"found {total_simp}: {simp_details[:5]}" if total_simp else "")

    trans_doc.close()


# ============================================================
# Test: Tofu (missing glyphs)
# ============================================================
def test_tofu(pdf_key):
    print(f"\n--- Tofu: {pdf_key} ---")
    trans_path = TRANSLATED_DIR / TRANSLATED_MAP[pdf_key]
    if not trans_path.exists():
        results.check(f"{pdf_key}: tofu fixture exists", False, str(trans_path))
        return

    trans_doc = fitz.open(str(trans_path))
    total_tofu = 0
    tofu_details = []

    for p, page in enumerate(trans_doc):
        text = page.get_text()
        tofu_count = text.count("\ufffd") + text.count("\x00")
        if tofu_count > 0:
            total_tofu += tofu_count
            tofu_details.append(f"p{p+1}: {tofu_count}")

    results.check(f"{pdf_key}: no tofu", total_tofu == 0,
                  f"found {total_tofu} on {tofu_details}" if total_tofu else "")

    trans_doc.close()


# ============================================================
# Test: Basic integrity (page count, no crashes)
# ============================================================
def test_integrity(pdf_key):
    print(f"\n--- Integrity: {pdf_key} ---")
    src_path = SOURCE_DIR / SOURCE_MAP[pdf_key]
    trans_path = TRANSLATED_DIR / TRANSLATED_MAP[pdf_key]
    if not src_path.exists() or not trans_path.exists():
        results.check(f"{pdf_key}: integrity fixtures exist", False, f"{src_path} / {trans_path}")
        return

    src_doc = fitz.open(str(src_path))
    trans_doc = fitz.open(str(trans_path))

    results.check(f"{pdf_key}: translation exists", trans_path.exists())
    results.check(f"{pdf_key}: page count matches", len(src_doc) == len(trans_doc),
                  f"src={len(src_doc)} trans={len(trans_doc)}")

    src_doc.close()
    trans_doc.close()


# ============================================================
# Main
# ============================================================
if __name__ == "__main__":
    print("=" * 60)
    print("Clickra Translation Rules Integration Tests")
    print("=" * 60)

    for key in SOURCE_MAP:
        test_integrity(key)
        test_references_bypass(key)
        test_author_block(key)
        test_diagram_labels(key)
        test_simplified_chars(key)
        test_tofu(key)

    sys.exit(results.finish())

