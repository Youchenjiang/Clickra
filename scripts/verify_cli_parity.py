#!/usr/bin/env python3
"""Cross-platform CLI parity verification for compress-pdf, md2word, word2md, pdf2pptx, pdf2md, Chinese, rotation, and image actions."""
import argparse
import os
import random
import re
import struct
import subprocess
import sys
import zipfile
import zlib
from pathlib import Path

WORD_TEXT_PART = "word/document.xml"


def require(condition: bool, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def _build_png_row(
    y: int,
    width: int,
    height: int,
    *,
    rgba: bool,
    noisy: bool,
    rng: random.Random,
) -> bytes:
    bpp = 4 if rgba else 3
    row = bytearray(1 + width * bpp)
    row[0] = 0
    w_denom = max(1, width)
    h_denom = max(1, height)
    for x in range(width):
        idx = 1 + x * bpp
        if noisy:
            row[idx] = max(0, min(255, x * 255 // w_denom + rng.randint(-8, 8)))
            row[idx + 1] = max(0, min(255, y * 255 // h_denom + rng.randint(-8, 8)))
            row[idx + 2] = max(0, min(255, (x + y) * 127 // w_denom + rng.randint(-8, 8)))
        else:
            row[idx] = (x * 255 // w_denom) & 0xFF
            row[idx + 1] = (y * 255 // h_denom) & 0xFF
            row[idx + 2] = 160
        if rgba:
            row[idx + 3] = 0 if y < height // 2 else 255
    return bytes(row)


def write_png(path: Path, width: int, height: int, *, rgba: bool = False, noisy: bool = False) -> None:
    rng = random.Random(42)
    raw = b"".join(
        _build_png_row(y, width, height, rgba=rgba, noisy=noisy, rng=rng)
        for y in range(height)
    )

    def chunk(tag: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6 if rgba else 2, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def parse_png_info(path: Path) -> tuple[int, int, int]:
    data = path.read_bytes()
    if not data.startswith(b"\x89PNG\r\n\x1a\n") or data[12:16] != b"IHDR":
        raise AssertionError(f"Invalid PNG: {path}")
    w, h, _bit_depth, color_type = struct.unpack(">IIBB", data[16:26])
    return w, h, color_type


def parse_jpeg_size(path: Path) -> tuple[int, int]:
    data = path.read_bytes()
    if not data.startswith(b"\xff\xd8"):
        raise AssertionError(f"Invalid JPEG: {path}")
    i = 2
    while i < len(data) - 1:
        if data[i] != 0xFF:
            i += 1
            continue
        marker = data[i + 1]
        if marker in (0xC0, 0xC1, 0xC2):
            h, w = struct.unpack(">HH", data[i + 5:i + 9])
            return w, h
        if marker in (0xD8, 0xD9, 0x00):
            i += 2
            continue
        seg_len = struct.unpack(">H", data[i + 2:i + 4])[0]
        i += 2 + seg_len
    raise AssertionError(f"No SOF marker in JPEG: {path}")


def parse_webp_info(path: Path) -> tuple[int, int, bool]:
    data = path.read_bytes()
    if data[:4] != b"RIFF" or data[8:12] != b"WEBP":
        raise AssertionError(f"Invalid WebP: {path}")
    chunk_id = data[12:16]
    if chunk_id == b"VP8X":
        flags = data[20]
        has_alpha = bool(flags & 0x10)
        w = 1 + int.from_bytes(data[24:27], "little")
        h = 1 + int.from_bytes(data[27:30], "little")
        return w, h, has_alpha
    if chunk_id == b"VP8L":
        b0, b1, b2, b3 = data[21], data[22], data[23], data[24]
        bits = b0 | (b1 << 8) | (b2 << 16) | (b3 << 24)
        w = (bits & 0x3FFF) + 1
        h = ((bits >> 14) & 0x3FFF) + 1
        has_alpha = bool((bits >> 28) & 1)
        return w, h, has_alpha
    if chunk_id == b"VP8 ":
        w, h = struct.unpack("<HH", data[26:30])
        return w & 0x3FFF, h & 0x3FFF, False
    raise AssertionError(f"Unknown WebP chunk {chunk_id!r}: {path}")


def count_pdf_pages(path: Path) -> int:
    data = path.read_bytes()
    if not data.startswith(b"%PDF"):
        raise AssertionError(f"Invalid PDF: {path}")
    return len(re.findall(rb"/Type\s*/Page(?:\s|/|>>)", data))


def run_cli(cli: Path, args: list[str], env: dict[str, str]) -> subprocess.CompletedProcess[str]:
    proc = subprocess.run(
        [str(cli), *args],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        env=env,
        check=False,
    )
    print(f"$ Clickra {' '.join(args)} -> exit={proc.returncode}")
    if proc.stdout and proc.stdout.strip():
        print(proc.stdout.strip())
    if proc.stderr and proc.stderr.strip():
        print(proc.stderr.strip())
    return proc


def write_text_pdf(path: Path, content: bytes) -> None:
    """Writes a one-page PDF (400 x 300 points) with Helvetica as F1."""
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 300] /Contents 5 0 R /Resources << /Font << /F1 4 0 R >> >> >>",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        b"<< /Length %d >>\nstream\n%s\nendstream" % (len(content), content),
    ]
    data = b"%PDF-1.7\n"
    offsets = []
    for number, body in enumerate(objects, 1):
        offsets.append(len(data))
        data += b"%d 0 obj\n%s\nendobj\n" % (number, body)
    table = len(data)
    data += b"xref\n0 %d\n0000000000 65535 f \n" % (len(objects) + 1)
    data += b"".join(b"%010d 00000 n \n" % offset for offset in offsets)
    data += b"trailer\n<< /Size %d /Root 1 0 R >>\nstartxref\n%d\n%%%%EOF\n" % (len(objects) + 1, table)
    path.write_bytes(data)


def read_slide(path: Path) -> tuple[str, str]:
    """Returns the XML of the first slide and all of its text."""
    with zipfile.ZipFile(path) as archive:
        slide = archive.read("ppt/slides/slide1.xml").decode("utf-8")
    return slide, " ".join(re.findall(r"<a:t[^>]*>([^<]*)</a:t>", slide))


def verify_pdf_to_pptx(cli: Path, work: Path, env: dict[str, str]) -> None:
    """Converts a page with its own text, then the same page as a picture, which needs the recognition model."""
    folder = work / "pdf2pptx"
    folder.mkdir(exist_ok=True)
    title = "Harbor walk 2026"
    source = folder / "page.pdf"
    write_text_pdf(source, b"0.1 0.4 0.6 rg 40 60 200 80 re f BT 0 g /F1 28 Tf 40 220 Td (" + title.encode() + b") Tj ET")
    require(run_cli(cli, ["pdf2pptx", str(source)], env).returncode == 0, "pdf2pptx failed")
    slide, text = read_slide(folder / "page.pptx")
    require(text == title, f"pdf2pptx lost the text: {text!r}")
    require('prst="rect"' in slide and "<p:pic>" not in slide, "pdf2pptx must keep the box as a shape")

    require(run_cli(cli, ["pdf2img", str(source)], env).returncode == 0, "pdf2img for the scan failed")
    pictures = list(folder.glob("*.png"))
    require(len(pictures) == 1, f"pdf2img must write one picture, not {len(pictures)}")
    picture = pictures[0].rename(folder / "scan.png")
    require(run_cli(cli, ["img2pdf", str(picture)], env).returncode == 0, "img2pdf for the scan failed")
    require(run_cli(cli, ["pdf2pptx", str(folder / "scan.pdf")], env).returncode == 0, "pdf2pptx of the scan failed")
    slide, text = read_slide(folder / "scan.pptx")
    require(text.replace(" ", "") == title.replace(" ", ""), f"Text recognition did not work: {text!r}")
    require('prst="rect"' in slide and "<p:pic>" not in slide, "The box in the scan must become a shape")
    print("pdf2pptx: page and scan are editable")


def verify_pdf_to_markdown(cli: Path, work: Path, env: dict[str, str]) -> None:
    """Converts a page with a paragraph over two lines and a drawing with a caption."""
    folder = work / "pdf2md"
    folder.mkdir(exist_ok=True)
    source = folder / "paper.pdf"
    write_text_pdf(source, b"BT /F1 10 Tf 40 260 Td (The harbor of the old town was measured for one) Tj 0 -12 Td (year with a new sen-) Tj 0 -12 Td (sor.) Tj ET "
                           b"0.1 0.4 0.6 rg 80 90 60 100 re f 180 90 60 60 re f BT 0 g /F1 9 Tf 80 70 Td (Figure 1: Two bars.) Tj ET")
    require(run_cli(cli, ["pdf2md", str(source)], env).returncode == 0, "pdf2md failed")
    text = (folder / "paper.md").read_text(encoding="utf-8")
    require("measured for one year with a new sensor." in text, f"pdf2md must join the lines of a paragraph: {text!r}")
    require("](paper_images/figure-1.png)" in text and "Figure 1: Two bars." in text, f"pdf2md lost the figure: {text!r}")
    width, height, _color = parse_png_info(folder / "paper_images" / "figure-1.png")
    require(width > 400 and height > 250, f"The figure is too small: {width} x {height}")
    print("pdf2md: the paragraph is joined and the figure is a picture")


def verify_chinese(cli: Path, work: Path, env: dict[str, str]) -> None:
    """Converts subtitles stored in GBK and Big5, then a Word document whose text is split by its format."""
    folder = work / "chinese"
    folder.mkdir(exist_ok=True)
    subtitles = folder / "gbk.srt"
    subtitles.write_bytes("1\r\n头发很干净，软件在后面\r\n".encode("gbk"))
    require(run_cli(cli, ["to-traditional", str(subtitles)], env).returncode == 0, "to-traditional of the subtitles failed")
    text = (folder / "gbk_繁體.srt").read_bytes().decode("utf-8-sig")
    require(text == "1\r\n頭髮很乾淨，軟體在後面\r\n", f"Wrong Traditional Chinese: {text!r}")

    big5 = folder / "big5.txt"
    big5.write_bytes("這個軟體很乾淨\n".encode("big5"))
    require(run_cli(cli, ["to-simplified", "--keep-words", str(big5)], env).returncode == 0, "to-simplified failed")
    text = (folder / "big5_简体.txt").read_bytes().decode("utf-8-sig")
    require(text == "这个软体很干净\n", f"Wrong Simplified Chinese: {text!r}")

    report = folder / "report.md"
    report.write_text("# 报告\n\n头**发很干**净\n", encoding="utf-8")
    require(run_cli(cli, ["md2word", str(report)], env).returncode == 0, "md2word for the report failed")
    require(run_cli(cli, ["to-traditional", str(folder / "report.docx")], env).returncode == 0, "to-traditional of the report failed")
    with zipfile.ZipFile(folder / "report_繁體.docx") as archive:
        body = archive.read(WORD_TEXT_PART).decode("utf-8")
    text = " ".join("".join(re.findall(r"<w:t[^>]*>([^<]*)</w:t>", paragraph)) for paragraph in body.split("</w:p>"))
    require("報告" in text and "頭髮很乾淨" in text, f"Wrong text in the Word document: {text!r}")
    print("Chinese: GBK and Big5 text and a Word document are converted")


def verify_word_to_markdown(cli: Path, work: Path, env: dict[str, str]) -> None:
    """Turns Markdown into a Word document and back, which must give the same Markdown."""
    folder = work / "word2md"
    folder.mkdir(exist_ok=True)
    source = (
        "# 報告 Report\n\n第一段有 **粗體** 和 [連結](https://example.com)。[^1]\n\n- 項目\n  1. 編號\n\n"
        "```python\nprint(1)\n```\n\n| 名稱 | 數量 |\n| :--- | ---: |\n| 蘋果 | 3 |\n\n[^1]: 註腳\n"
    )
    original = folder / "report.md"
    original.write_bytes(source.encode("utf-8"))
    require(run_cli(cli, ["md2word", str(original)], env).returncode == 0, "md2word for word2md failed")
    output = folder / "output"
    require(run_cli(cli, ["word2md", str(folder / "report.docx"), "-o", str(output)], env).returncode == 0, "word2md failed")
    text = (output / original.name).read_bytes().decode("utf-8")
    require(text == source, f"The Markdown changed on its way through Word: {text!r}")
    print("word2md: Markdown comes back from a Word document unchanged")


def add_photo_details(path: Path, orientation: int, taken: bytes) -> None:
    """Puts an EXIF block with a direction and a date in front of the picture data, as a camera does."""
    count = 2
    date_at = 8 + 2 + count * 12 + 4
    tiff = b"II*\x00" + struct.pack("<IH", 8, count)
    tiff += struct.pack("<HHIHH", 0x0112, 3, 1, orientation, 0)
    tiff += struct.pack("<HHII", 0x0132, 2, len(taken) + 1, date_at)
    tiff += struct.pack("<I", 0) + taken + b"\x00"
    exif = b"Exif\x00\x00" + tiff
    data = path.read_bytes()
    path.write_bytes(data[:2] + b"\xff\xe1" + struct.pack(">H", len(exif) + 2) + exif + data[2:])


def verify_rotate_and_crop(cli: Path, work: Path, env: dict[str, str]) -> None:
    """Rotates a PDF together with a photo taken sideways, then mirrors and crops pictures of several formats."""
    folder = work / "rotate"
    folder.mkdir(exist_ok=True)
    source = folder / "source.png"
    write_png(source, 60, 40, noisy=True)
    for command in ("img-to-jpg", "img-to-webp"):
        require(run_cli(cli, [command, str(source)], env).returncode == 0, f"{command} for the rotation failed")
    photo = folder / "source.jpg"
    taken = b"2026:12:31 23:59:58"
    add_photo_details(photo, 6, taken)  # shown 40 x 60
    page = folder / "page.pdf"
    write_text_pdf(page, b"BT /F1 28 Tf 40 220 Td (Turn me) Tj ET")

    require(run_cli(cli, ["rotate-right", str(page), str(photo)], env).returncode == 0, "rotate-right failed")
    require(re.search(rb"/Rotate\s+90\b", (folder / "page_rotated.pdf").read_bytes()) is not None, "The page is not rotated")
    turned = folder / "source_rotated.jpg"
    require(parse_jpeg_size(turned) == (60, 40), f"Wrong size of the rotated photo: {parse_jpeg_size(turned)}")
    require(taken in turned.read_bytes(), "The rotated photo lost its date")

    webp = folder / "source.webp"
    require(run_cli(cli, ["rotate-180", str(webp)], env).returncode == 0, "rotate-180 failed")
    require(parse_webp_info(folder / "source_rotated.webp")[:2] == (60, 40), "rotate-180 must keep the size")
    require(run_cli(cli, ["flip-horizontal", str(source)], env).returncode == 0, "flip-horizontal failed")
    require(parse_png_info(folder / "source_flipped.png")[:2] == (60, 40), "flip-horizontal must keep the size")
    require(run_cli(cli, ["img-crop", "--area", "25%,10,50%,20", str(source), str(webp)], env).returncode == 0, "img-crop failed")
    require(parse_png_info(folder / "source_cropped.png")[:2] == (30, 20), "Wrong size of the cropped PNG")
    require(parse_webp_info(folder / "source_cropped.webp")[:2] == (30, 20), "Wrong size of the cropped WebP")
    require(run_cli(cli, ["img-crop", str(source)], env).returncode != 0, "img-crop without an area must fail")
    print("rotate, flip and crop: PDF, JPEG, PNG and WebP are turned and cut")


def verify_mistakes(cli: Path, work: Path, env: dict[str, str]) -> None:
    """A script must see that nothing was converted, and a missing file needs one sentence, not a stack trace."""
    folder = work / "mistakes"
    folder.mkdir(exist_ok=True)
    text = folder / "text.txt"
    text.write_text("text", encoding="utf-8")
    for args in (["pdf2markdown", str(text)], ["pdf2markdown"]):
        proc = run_cli(cli, args, env)
        require(proc.returncode == 1 and "pdf2markdown" in proc.stdout, "An unknown command must be named and fail")
    require(run_cli(cli, ["to-traditional"], env).returncode == 1, "A command without files must fail")
    require(run_cli(cli, [str(text)], env).returncode == 1, "A file without a command must fail")
    require(run_cli(cli, ["--help"], env).returncode == 0, "--help must not fail")

    missing_pdf = str(folder / "gone.pdf")
    endings = set()
    for command, missing in (("to-traditional", str(folder / "gone.txt")), ("pdf2md", missing_pdf), ("decrypt-pdf", missing_pdf)):
        proc = run_cli(cli, [command, missing], env)
        require(proc.returncode == 1, f"{command} of a missing file must fail")
        require("   at " not in proc.stdout and not proc.stderr.strip(), f"{command} must not print a stack trace")
        endings.add(proc.stdout.strip().splitlines()[-1])
    require(len(endings) == 1 and endings.pop().startswith("Error: "), "A missing file must be explained the same way, and nothing may follow")
    require(run_cli(cli, ["translate-pdf", missing_pdf], env).returncode == 1, "translate-pdf of a missing file must fail")
    print("mistakes: unknown commands, missing files and missing arguments fail with a plain message")


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser()
    parser.add_argument("--cli", required=True)
    parser.add_argument("--workdir", required=True)
    args = parser.parse_args()

    cli = Path(args.cli).resolve()
    work = Path(args.workdir).resolve()
    work.mkdir(parents=True, exist_ok=True)

    env = os.environ.copy()
    data_dir = work / "data"
    data_dir.mkdir(exist_ok=True)
    env["CLICKRA_DATA_DIR"] = str(data_dir)

    # 1. compress-pdf (2000x2000 noisy gradient photo)
    photo_large = work / "photo_large.png"
    write_png(photo_large, 2000, 2000, noisy=True)
    (work / "photo_large.md").write_text("# Photo\n\n![Photo](photo_large.png)\n", encoding="utf-8")
    require(run_cli(cli, ["md2pdf", str(work / "photo_large.md")], env).returncode == 0, "md2pdf failed")
    before_bytes = (work / "photo_large.pdf").stat().st_size
    require(run_cli(cli, ["compress-pdf", str(work / "photo_large.pdf")], env).returncode == 0, "compress-pdf failed")
    compressed_pdf = work / "photo_large_compressed.pdf"
    after_bytes = compressed_pdf.stat().st_size
    reduction = (1.0 - after_bytes / before_bytes) * 100.0
    print(f"compress-pdf ({sys.platform}): {before_bytes} -> {after_bytes} ({reduction:.2f}%)")
    require(count_pdf_pages(compressed_pdf) == 1, "compressed PDF page count != 1")
    min_reduction = 85.0 if sys.platform != "win32" else 90.0
    require(reduction >= min_reduction, f"Expected >= {min_reduction:.0f}% reduction on {sys.platform}, got {reduction:.2f}%")

    # 2. md2word (with 200x120 image)
    small_png = work / "small.png"
    write_png(small_png, 200, 120, noisy=True)
    (work / "doc.md").write_text("# Word Probe\n\n![Small](small.png)\n", encoding="utf-8")
    require(run_cli(cli, ["md2word", str(work / "doc.md")], env).returncode == 0, "md2word failed")
    docx = work / "doc.docx"
    with zipfile.ZipFile(docx) as z:
        names = z.namelist()
        require(WORD_TEXT_PART in names, f"Missing {WORD_TEXT_PART}")
        require(any(n.startswith("word/media/") for n in names), "Missing word/media/*")
        doc_xml = z.read(WORD_TEXT_PART)
        match = re.search(rb'wp:extent[^>]*\bcx="(\d+)"[^>]*\bcy="(\d+)"', doc_xml)
        require(match is not None, f"Missing wp:extent in {WORD_TEXT_PART}")
        cx = int(match.group(1))
        cy = int(match.group(2))
        require(cx > 0 and cy > 0, "wp:extent dimensions must be positive")
        ratio = cx / cy
        require(abs(ratio - (200.0 / 120.0)) < 0.02, f"Unexpected docx image aspect ratio {ratio}")
    print(f"md2word: cx={cx}, cy={cy}, ratio={ratio:.3f}")

    # 3. img2pdf + img-merge
    alpha_png = work / "alpha.png"
    write_png(alpha_png, 100, 80, rgba=True, noisy=True)
    require(run_cli(cli, ["img2pdf", str(small_png)], env).returncode == 0, "img2pdf failed")
    require(count_pdf_pages(work / "small.pdf") == 1, "img2pdf page count != 1")
    require(run_cli(cli, ["img-merge", str(small_png), str(alpha_png)], env).returncode == 0, "img-merge failed")
    require(count_pdf_pages(work / "Merged_Images.pdf") == 2, "img-merge page count != 2")

    # 4. img-stitch (200x120 + 100x80 => 200x200)
    require(run_cli(cli, ["img-stitch", str(small_png), str(alpha_png)], env).returncode == 0, "img-stitch failed")
    stitched_w, stitched_h, _ = parse_png_info(work / "Stitched_Image.png")
    require((stitched_w, stitched_h) == (200, 200), f"Expected 200x200 stitched PNG, got {stitched_w}x{stitched_h}")

    # 5. img-to-jpg, img-to-png, img-to-webp (including alpha preservation)
    small_jpg_name = "small.jpg"
    small_jpg = work / small_jpg_name
    require(run_cli(cli, ["img-to-jpg", str(small_png)], env).returncode == 0, "img-to-jpg failed")
    require(parse_jpeg_size(small_jpg) == (200, 120), f"{small_jpg_name} dimensions mismatch")

    require(run_cli(cli, ["img-to-png", str(small_jpg)], env).returncode == 0, "img-to-png failed")
    require(parse_png_info(work / "small.png")[:2] == (200, 120), "small.png dimensions mismatch")

    require(run_cli(cli, ["img-to-webp", str(alpha_png)], env).returncode == 0, "img-to-webp failed")
    webp_w, webp_h, webp_alpha = parse_webp_info(work / "alpha.webp")
    require((webp_w, webp_h) == (100, 80) and webp_alpha, f"Expected 100x80 RGBA WebP, got {(webp_w, webp_h, webp_alpha)}")

    # 6. img-compress (600x400 noisy JPEG -> smaller output)
    compress_src = work / "compress_src.png"
    write_png(compress_src, 600, 400, noisy=True)
    require(run_cli(cli, ["img-to-jpg", str(compress_src)], env).returncode == 0, "img-to-jpg for compress_src failed")
    jpg_src = work / "compress_src.jpg"
    jpg_before = jpg_src.stat().st_size
    require(run_cli(cli, ["img-compress", str(jpg_src)], env).returncode == 0, "img-compress failed")
    jpg_out = work / "compress_src_compressed.jpg"
    jpg_after = jpg_out.stat().st_size
    require(parse_jpeg_size(jpg_out) == (600, 400), "compressed JPEG dimensions mismatch")
    require(jpg_after < jpg_before, f"Expected img-compress to shrink JPEG: {jpg_before} -> {jpg_after}")
    print(f"img-compress: {jpg_before} -> {jpg_after}")

    # 7. pdf2pptx (own text, then a scan)
    verify_pdf_to_pptx(cli, work, env)

    # 8. pdf2md
    verify_pdf_to_markdown(cli, work, env)

    # 9. to-traditional and to-simplified
    verify_chinese(cli, work, env)

    # 10. word2md
    verify_word_to_markdown(cli, work, env)

    # 11. rotate, flip and crop
    verify_rotate_and_crop(cli, work, env)
    verify_mistakes(cli, work, env)

    # 12. Decode probe across input formats (JPEG, PNG, WebP, GIF, BMP, TIFF, HEIC)
    probe_dir = work / "decode_probe"
    probe_dir.mkdir(exist_ok=True)
    (probe_dir / "in_gif.gif").write_bytes(
        b"GIF89a\x01\x00\x01\x00\x80\x00\x00\xff\x00\x00\x00\x00\x00!\xf9\x04\x01\x00\x00\x00\x00,\x00\x00\x00\x00\x01\x00\x01\x00\x00\x02\x02D\x01\x00;"
    )
    (probe_dir / "in_bmp.bmp").write_bytes(
        b"BM\x3a\x00\x00\x00\x00\x00\x00\x00\x36\x00\x00\x00\x28\x00\x00\x00\x01\x00\x00\x00\x01\x00\x00\x00\x01\x00\x18\x00\x00\x00\x00\x00\x04\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\xff\x00\x00\x00"
    )
    tiff_entries = (
        (256, 4, 1, 1),
        (257, 4, 1, 1),
        (258, 3, 3, 122),
        (259, 3, 1, 1),
        (262, 3, 1, 2),
        (273, 4, 1, 128),
        (277, 3, 1, 3),
        (278, 4, 1, 1),
        (279, 4, 1, 3),
    )
    tiff_ifd = struct.pack("<H", len(tiff_entries)) + b"".join(
        struct.pack("<HHII", *entry) for entry in tiff_entries
    ) + struct.pack("<I", 0)
    tiff_bytes = b"II*\x00" + struct.pack("<I", 8) + tiff_ifd + struct.pack("<HHH", 8, 8, 8) + b"\x10\x80\xe0"
    (probe_dir / "in_tiff.tiff").write_bytes(tiff_bytes)
    (probe_dir / "in_heic.heic").write_bytes(b"\x00\x00\x00\x18ftypheic\x00\x00\x00\x00mif1heic")

    decode_targets = [
        ("JPEG", small_jpg, "img-to-png", ".png"),
        ("PNG", alpha_png, "img-to-jpg", ".jpg"),
        ("WebP", work / "alpha.webp", "img-to-png", ".png"),
        ("GIF", probe_dir / "in_gif.gif", "img-to-png", ".png"),
        ("BMP", probe_dir / "in_bmp.bmp", "img-to-png", ".png"),
        ("TIFF", probe_dir / "in_tiff.tiff", "img-to-png", ".png"),
        ("HEIC", probe_dir / "in_heic.heic", "img-to-png", ".png"),
    ]
    print("=== Input Format Decode Probe ===")
    for label, src, cmd, out_ext in decode_targets:
        copy_src = probe_dir / f"in_{label.lower()}{src.suffix}"
        if src != copy_src:
            copy_src.write_bytes(src.read_bytes())
        expected_out = copy_src.with_suffix(out_ext)
        if expected_out.exists():
            expected_out.unlink()
        proc = run_cli(cli, [cmd, str(copy_src)], env)
        ok = proc.returncode == 0 and expected_out.is_file() and expected_out.stat().st_size > 0
        print(f"decode_probe {label}: ok={ok} exit={proc.returncode}")

    if sys.platform == "darwin":
        # The generic HEIC probe above is intentionally malformed. Exercise a
        # real independent ImageIO fixture plus Clickra's own encoder/decoder.
        source = probe_dir / "mac_source.png"
        write_png(source, 256, 128)
        native_heic = probe_dir / "native_fixture.heic"
        subprocess.run(["/usr/bin/sips", "-s", "format", "heic", str(source), "--out", str(native_heic)], check=True)
        require(run_cli(cli, ["img-to-png", str(native_heic)], env).returncode == 0, "macOS HEIC decode failed")
        require(parse_png_info(native_heic.with_suffix(".png"))[:2] == (256, 128), "macOS HEIC dimensions mismatch")
        require(run_cli(cli, ["img-to-heic", str(source)], env).returncode == 0, "macOS HEIC encode failed")
        encoded = source.with_suffix(".heic")
        require(encoded.is_file() and b"ftyp" in encoded.read_bytes()[:32], "macOS HEIC output invalid")
        source.unlink()  # Only the generated probe input, preventing output-name collisions.
        require(run_cli(cli, ["img-to-png", str(encoded)], env).returncode == 0, "macOS HEIC roundtrip failed")
        require(parse_png_info(source)[:2] == (256, 128), "macOS HEIC roundtrip dimensions mismatch")
        tiff = probe_dir / "native_fixture.tiff"
        subprocess.run(["/usr/bin/sips", "-s", "format", "tiff", str(source), "--out", str(tiff)], check=True)
        # Use a distinct directory to avoid the PNG output of the HEIC fixture.
        tiff_dir = probe_dir / "tiff"
        tiff_dir.mkdir(exist_ok=True)
        tiff_input = tiff_dir / tiff.name
        tiff_input.write_bytes(tiff.read_bytes())
        require(run_cli(cli, ["img-to-png", str(tiff_input)], env).returncode == 0, "macOS TIFF decode failed")
        require(parse_png_info(tiff_input.with_suffix(".png"))[:2] == (256, 128), "macOS TIFF dimensions mismatch")
        print("macOS HEIC encode/decode and TIFF decode passed")

    print("ALL 12 PARITY CHECKS PASSED")
    return 0


if __name__ == "__main__":
    sys.exit(main())
