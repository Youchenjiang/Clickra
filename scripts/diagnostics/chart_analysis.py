"""Analyze or compare chart-region text. Merged from analyze_chart_text/verify_chart_text."""
import argparse
import fitz
from _pdf_utils import SOURCES, text_lines


def chart_regions(page):
    pw, ph = page.rect.width, page.rect.height
    regs = []
    for d in page.get_drawings():
        r = fitz.Rect(d["rect"])
        if r.width > pw * 0.9 or r.height > ph * 0.9:
            continue
        if (r.width > 80 and r.height > 30) or (r.width > 30 and r.height > 60):
            regs.append(r)
    return regs


def overlap_area(a, b):
    x0, y0 = max(a.x0, b.x0), max(a.y0, b.y0)
    x1, y1 = min(a.x1, b.x1), min(a.y1, b.y1)
    return max(0, x1 - x0) * max(0, y1 - y0)


def visible_spans(page):
    """Text and box of every span that holds more than spaces."""
    for line in text_lines(page):
        for span in line.get("spans", []):
            text = span.get("text", "").strip()
            if text:
                yield text, fitz.Rect(span["bbox"])


def spans_in_regions(page):
    regs = chart_regions(page)
    out = []
    for text, box in visible_spans(page):
        center = fitz.Point((box.x0 + box.x1) / 2, (box.y0 + box.y1) / 2)
        ri = next((i for i, reg in enumerate(regs) if reg.contains(center)), None)
        if ri is not None:
            out.append((text, tuple(round(v, 1) for v in box), ri))
    return out


def analyze_overlap(pdf_path, pages):
    doc = fitz.open(str(pdf_path))
    for pn in pages:
        page = doc[pn - 1]
        regs = chart_regions(page)
        print(f"\n=== {pdf_path} p{pn} paths={len(regs)} ===")
        for text, box in visible_spans(page):
            areas = [overlap_area(box, reg) for reg in regs]
            best_area = max(areas, default=0)
            if best_area > 1:
                print(f"  SPAN [{box.x0:.0f},{box.y0:.0f},{box.x1:.0f},{box.y1:.0f}] "
                      f"path#{areas.index(best_area)} overlap={best_area:.0f} text={text[:60]!r}")
    doc.close()


def _text_at(spans, bbox):
    """Text of the first span whose top left corner is within 3 points of bbox."""
    for text, box, _ri in spans:
        if abs(box[0] - bbox[0]) < 3 and abs(box[1] - bbox[1]) < 3:
            return text
    return None


def compare_regions(src_pdf, trn_pdf, pages):
    sdoc = fitz.open(str(src_pdf))
    tdoc = fitz.open(str(trn_pdf))
    for pn in pages:
        ss = spans_in_regions(sdoc[pn - 1])
        ts = spans_in_regions(tdoc[pn - 1])
        print(f"\n=== p{pn} src={len(ss)} trn={len(ts)} ===")
        for text, bbox, _ri in ss[:25]:
            trn_text = _text_at(ts, bbox)
            if trn_text is None:
                print(f"  [MISS] src={text!r} trn='-' @ {bbox}")
            elif trn_text != text:
                print(f"  [POS] src={text!r} trn={trn_text!r} @ {bbox}")
    sdoc.close()
    tdoc.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Chart region text analysis")
    parser.add_argument("pdf", help="PDF path or source key")
    parser.add_argument("pages", nargs="+", type=int, help="Page numbers (1-based)")
    parser.add_argument("--compare", "-c", help="Translated PDF for comparison")
    args = parser.parse_args()
    pdf = SOURCES.get(args.pdf, args.pdf)
    if args.compare:
        trn = SOURCES.get(args.compare, args.compare)
        compare_regions(pdf, trn, args.pages)
    else:
        analyze_overlap(pdf, args.pages)
