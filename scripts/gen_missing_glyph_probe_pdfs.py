#!/usr/bin/env python3
"""Generate non-embedded CJK and multi-page PDF fixtures for Unix PDF rendering & missing-glyph CI probes."""

import argparse
from pathlib import Path


def write_minimal_pdf(path: Path, objects: dict[int, bytes]) -> None:
    chunks: list[bytes] = [b"%PDF-1.4\n%\xe2\xe3\xcf\xd3\n"]
    offsets: dict[int, int] = {}
    max_id = max(objects)
    cursor = len(chunks[0])
    for obj_id in range(1, max_id + 1):
        offsets[obj_id] = cursor
        body = objects[obj_id]
        part = f"{obj_id} 0 obj\n".encode("ascii") + body + b"\nendobj\n"
        chunks.append(part)
        cursor += len(part)

    xref_pos = cursor
    xref = [f"xref\n0 {max_id + 1}\n0000000000 65535 f \n".encode("ascii")]
    for obj_id in range(1, max_id + 1):
        xref.append(f"{offsets[obj_id]:010d} 00000 n \n".encode("ascii"))
    trailer = (
        f"trailer\n<< /Size {max_id + 1} /Root 1 0 R >>\nstartxref\n{xref_pos}\n%%EOF\n"
    ).encode("ascii")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(b"".join(chunks + xref + [trailer]))


def create_tc_jp_nonembedded(path: Path) -> None:
    content = (
        b"BT\n"
        b"/F2 26 Tf 60 760 Td <7E419AD44E2D65876E2C8A66> Tj\n"
        b"ET\n"
        b"BT /F1 14 Tf 60 710 Td (Traditional Chinese + Japanese Fallback Probe) Tj ET\n"
        b"BT /F3 22 Tf 60 660 Td <65E5672C8A9E30C630B930C867714EAC> Tj ET\n"
    )
    write_minimal_pdf(
        path,
        {
            1: b"<< /Type /Catalog /Pages 2 0 R >>",
            2: b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            3: b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R /F3 7 0 R >> >> /Contents 9 0 R >>",
            4: b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            5: b"<< /Type /Font /Subtype /Type0 /BaseFont /MSung-Light /Encoding /UniCNS-UTF16-H /DescendantFonts [6 0 R] >>",
            6: b"<< /Type /Font /Subtype /CIDFontType0 /BaseFont /MSung-Light /CIDSystemInfo << /Registry (Adobe) /Ordering (CNS1) /Supplement 0 >> >>",
            7: b"<< /Type /Font /Subtype /Type0 /BaseFont /HeiseiMin-W3 /Encoding /UniJIS-UTF16-H /DescendantFonts [8 0 R] >>",
            8: b"<< /Type /Font /Subtype /CIDFontType0 /BaseFont /HeiseiMin-W3 /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 0 >> >>",
            9: f"<< /Length {len(content)} >>\nstream\n".encode("ascii") + content + b"endstream",
        },
    )


def create_ko_sc_nonembedded(path: Path) -> None:
    content = (
        b"BT\n"
        b"/F2 26 Tf 60 760 Td <D55CAD6DC5B4D14CC2A4D2B8> Tj\n"
        b"ET\n"
        b"BT /F1 14 Tf 60 710 Td (Korean + Simplified Chinese Missing-Glyph Probe) Tj ET\n"
        b"BT /F3 24 Tf 60 660 Td <7B804F534E2D65876C495B57> Tj ET\n"
    )
    write_minimal_pdf(
        path,
        {
            1: b"<< /Type /Catalog /Pages 2 0 R >>",
            2: b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            3: b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R /F3 7 0 R >> >> /Contents 9 0 R >>",
            4: b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            5: b"<< /Type /Font /Subtype /Type0 /BaseFont /HYGoThic-Medium /Encoding /UniKS-UTF16-H /DescendantFonts [6 0 R] >>",
            6: b"<< /Type /Font /Subtype /CIDFontType0 /BaseFont /HYGoThic-Medium /CIDSystemInfo << /Registry (Adobe) /Ordering (Korea1) /Supplement 0 >> >>",
            7: b"<< /Type /Font /Subtype /Type0 /BaseFont /STSong-Light /Encoding /UniGB-UTF16-H /DescendantFonts [8 0 R] >>",
            8: b"<< /Type /Font /Subtype /CIDFontType0 /BaseFont /STSong-Light /CIDSystemInfo << /Registry (Adobe) /Ordering (GB1) /Supplement 0 >> >>",
            9: f"<< /Length {len(content)} >>\nstream\n".encode("ascii") + content + b"endstream",
        },
    )


def create_multipage_desktop_sample(path: Path) -> None:
    p1 = b"q 0.15 0.45 0.85 rg 60 640 475 120 re f Q BT /F1 24 Tf 75 695 Td (Clickra Page 1 - Vector & Text) Tj ET\n"
    p2 = b"q 0.90 0.35 0.20 rg 60 560 220 200 re f 0.15 0.65 0.40 rg 310 560 225 200 re f Q BT /F1 22 Tf 60 500 Td (Clickra Page 2 - Split & Print) Tj ET\n"
    p3 = b"q 0.45 0.25 0.75 rg 60 600 475 160 re f Q BT /F1 22 Tf 75 670 Td (Clickra Page 3 - Preview Check) Tj ET\n"
    write_minimal_pdf(
        path,
        {
            1: b"<< /Type /Catalog /Pages 2 0 R >>",
            2: b"<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            3: b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 6 0 R >> >> /Contents 7 0 R >>",
            4: b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 6 0 R >> >> /Contents 8 0 R >>",
            5: b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 6 0 R >> >> /Contents 9 0 R >>",
            6: b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            7: f"<< /Length {len(p1)} >>\nstream\n".encode("ascii") + p1 + b"endstream",
            8: f"<< /Length {len(p2)} >>\nstream\n".encode("ascii") + p2 + b"endstream",
            9: f"<< /Length {len(p3)} >>\nstream\n".encode("ascii") + p3 + b"endstream",
        },
    )


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("out_dir", type=Path)
    args = parser.parse_args()
    create_tc_jp_nonembedded(args.out_dir / "tc_jp_nonembedded.pdf")
    create_ko_sc_nonembedded(args.out_dir / "ko_sc_nonembedded.pdf")
    create_multipage_desktop_sample(args.out_dir / "desktop_split_sample.pdf")


if __name__ == "__main__":
    main()
