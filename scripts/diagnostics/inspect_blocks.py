"""Inspect PDF page blocks/spans/drawings. Merged from 15+ inspect_*.py scripts."""
import argparse
from _pdf_utils import open_pdf, get_spans, raw_span_text, SOURCES


def _print_rawdict(page):
    for s in get_spans(page, "rawdict"):
        bbox = s.get("bbox")
        print(f"[{bbox[0]:.1f}, {bbox[1]:.1f}, {bbox[2]:.1f}, {bbox[3]:.1f}] Font: {s.get('font')} | Size: {s.get('size', 0):.1f} | Text: '{raw_span_text(s)}'")


def _print_blocks(page):
    for i, b in enumerate(page.get_text("blocks")):
        x0, y0, x1, y1, text, _block_no, _block_type = b
        print(f"Block {i} [{x0:.1f}, {y0:.1f}, {x1:.1f}, {y1:.1f}]:")
        print(repr(text))
        print("-" * 40)


def _print_dict(page):
    for span in get_spans(page, "dict"):
        print(f"[{span['bbox'][0]:.1f}, {span['bbox'][1]:.1f}] Font: {span.get('font')} | Text: '{span['text']}'")


def _print_drawings(page):
    for d in page.get_drawings():
        print(d)


def _print_links(page):
    for i, link in enumerate(page.get_links()):
        print(f"Link {i}: from={link.get('from')} uri={link.get('uri', '')}")


PRINTERS = {
    "rawdict": _print_rawdict,
    "blocks": _print_blocks,
    "dict": _print_dict,
    "drawings": _print_drawings,
    "links": _print_links,
}


def inspect_blocks(pdf_path, page_idx, mode="rawdict"):
    doc = open_pdf(pdf_path)
    print(f"=== Page {page_idx + 1} ({mode}) ===")
    PRINTERS[mode](doc[page_idx])
    doc.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Inspect PDF page content")
    parser.add_argument("pdf", help="PDF path or source key")
    parser.add_argument("page", type=int, help="Page number (1-based)")
    parser.add_argument("--mode", "-m", default="rawdict", choices=list(PRINTERS))
    args = parser.parse_args()
    pdf = SOURCES.get(args.pdf, args.pdf)
    inspect_blocks(pdf, args.page - 1, args.mode)
