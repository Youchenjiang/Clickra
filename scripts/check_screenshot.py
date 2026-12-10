#!/usr/bin/env python3
"""Verify that a captured PNG screenshot is non-empty, valid, and not solid-color/blank."""

import os
import struct
import sys
import zlib


def _parse_png_chunks(data: bytes) -> tuple[int, int, list[bytes]]:
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise RuntimeError("Invalid PNG signature")

    pos = 8
    width = height = 0
    idat_chunks: list[bytes] = []
    while pos + 8 <= len(data):
        length, chunk_type = struct.unpack(">I4s", data[pos : pos + 8])
        pos += 8
        chunk_data = data[pos : pos + length]
        pos += length + 4
        if chunk_type == b"IHDR" and len(chunk_data) >= 8:
            width, height = struct.unpack(">II", chunk_data[:8])
        elif chunk_type == b"IDAT":
            idat_chunks.append(chunk_data)
        elif chunk_type == b"IEND":
            break
    return width, height, idat_chunks


def _count_distinct_samples(raw: bytes, height: int) -> int:
    stride = len(raw) // height
    if stride <= 1:
        raise RuntimeError(f"Unexpected PNG scanline stride={stride}")

    step = max(1, height // 64)
    samples: set[bytes] = set()
    for y in range(0, height, step):
        row = raw[y * stride + 1 : (y + 1) * stride]
        if len(row) < 32:
            continue
        col_step = max(4, len(row) // 16)
        for x in range(0, len(row) - 4, col_step):
            samples.add(row[x : x + 4])
    return len(samples)


def check_png(path: str, min_bytes: int = 8000) -> None:
    if not os.path.isfile(path):
        raise RuntimeError(f"Screenshot missing: {path}")
    size = os.path.getsize(path)
    if size < min_bytes:
        raise RuntimeError(f"Screenshot too small ({size} < {min_bytes} bytes): {path}")

    with open(path, "rb") as f:
        width, height, idat_chunks = _parse_png_chunks(f.read())

    if width < 100 or height < 100 or not idat_chunks:
        raise RuntimeError(f"Invalid PNG dimensions ({width}x{height}) or missing IDAT: {path}")

    raw = zlib.decompress(b"".join(idat_chunks))
    distinct = _count_distinct_samples(raw, height)
    if distinct < 8:
        raise RuntimeError(f"Screenshot appears blank or solid-color ({distinct} distinct samples): {path}")

    print(f"Screenshot OK: {path} ({width}x{height}, {size} bytes, {distinct} sample patterns)")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print("Usage: check_screenshot.py <png_path>", file=sys.stderr)
        sys.exit(2)
    try:
        check_png(sys.argv[1])
    except Exception as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        sys.exit(1)
