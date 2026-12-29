"""Verify TOGLL fix: p1 title, p7/p8 findings, p8 RQ4, regression PNGs."""
import fitz
import re
from pathlib import Path
from _pdf_utils import out_dir, SOURCES, text_lines

OUT = out_dir("togll")
SRC = SOURCES["togll"]



def translated_path(key: str) -> Path:
    source = SOURCES[key]
    return source.with_name(source.stem + "_translated.pdf")


TRN = translated_path("togll")

REGRESSION = [
    ("2407_p1", translated_path("2407"), 1),
    ("2407_p13", translated_path("2407"), 13),
    ("final_p14", translated_path("final"), 14),
]


def render(pdf: Path, page_num: int, name: str) -> str:
    doc = fitz.open(str(pdf))
    pix = doc[page_num - 1].get_pixmap(matrix=fitz.Matrix(2, 2), alpha=False)
    out = OUT / f"TOGLL_fix_{name}_p{page_num}.png"
    pix.save(str(out))
    doc.close()
    return str(out)


def zone_text(page, y0, y1, x0=0, x1=None):
    if x1 is None:
        x1 = page.rect.width
    parts = []
    for sp in (sp for line in text_lines(page) for sp in line["spans"]):
        t = sp["text"].strip()
        left, top, right, bottom = sp["bbox"]
        if t and y0 <= (top + bottom) / 2 <= y1 and x0 <= (left + right) / 2 <= x1:
            parts.append(t)
    return " ".join(parts)


def has_cjk(s: str) -> bool:
    return bool(re.search(r"[\u4e00-\u9fff]", s))


def eng_ghost_ratio(s: str) -> float:
    words = re.findall(r"[A-Za-z]{4,}", s)
    cjk = re.findall(r"[\u4e00-\u9fff]", s)
    if not cjk:
        return 1.0 if words else 0.0
    return len(words) / (len(words) + len(cjk))


def main():
    doc = fitz.open(str(TRN))
    # p1 title zone (top ~120pt in fitz coords)
    p1_text = zone_text(doc[0], 40, 130)
    p1_ok = has_cjk(p1_text) and "with LLMs" not in p1_text and "LLM" in p1_text

    # p7 findings box (left column, mid page) - fitz y ~350-450 for RQ2 area
    p7_left = zone_text(doc[6], 280, 380, 40, 300)
    p7_ok = has_cjk(p7_left) and "Findings" not in p7_left and ("RQ2" in p7_left or "TOGLL" in p7_left)

    # p8 RQ3 finding + RQ4 intro
    p8_find = zone_text(doc[7], 300, 400, 40, 300)
    p8_rq4 = zone_text(doc[7], 130, 200, 40, 300)
    p8_rq4_right = zone_text(doc[7], 130, 200, 300, 580)
    p8_find_ok = has_cjk(p8_find) and "Finding" not in p8_find
    p8_rq4_ok = has_cjk(p8_rq4) and eng_ghost_ratio(p8_rq4 + " " + p8_rq4_right) < 0.35

    pngs = {
        "p1": render(TRN, 1, "trans"),
        "p7": render(TRN, 7, "trans"),
        "p8": render(TRN, 8, "trans"),
        "p1_src": render(SRC, 1, "src"),
        "p7_src": render(SRC, 7, "src"),
        "p8_src": render(SRC, 8, "src"),
    }

    reg_status = {}
    for name, path, pnum in REGRESSION:
        if not path.exists():
            reg_status[name] = "MISSING"
            continue
        out = render(path, pnum, f"reg_{name}")
        reg_status[name] = f"OK -> {out}"

    doc.close()

    print("=== TOGLL Fix Verification ===")
    print(f"p1_title_ok={p1_ok} text_sample={p1_text[:120]!r}")
    print(f"p7_findings_ok={p7_ok} text_sample={p7_left[:120]!r}")
    print(f"p8_rq3_finding_ok={p8_find_ok} text_sample={p8_find[:120]!r}")
    print(f"p8_rq4_ok={p8_rq4_ok} left={p8_rq4[:80]!r} right={p8_rq4_right[:80]!r}")
    print("pngs:", pngs)
    print("regression:", reg_status)


if __name__ == "__main__":
    main()
