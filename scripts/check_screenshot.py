#!/usr/bin/env python3
"""Verify that a captured PNG screenshot is non-empty, valid, and not solid-color/blank."""

import os
import struct
import sys
import zlib


def check_png(path: str, min_bytes: int = 8000) -> None:
    if not os.path.isfile(path):
        raise RuntimeError(f"Screenshot missing: {path}")
    size = os.path.getsize(path)
    if size < min_bytes:
        raise RuntimeError(f"Screenshot too small ({size} < {min_bytes} bytes): {path}")

    with open(path, "rb") as f:
        data = f.read()

    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise RuntimeError(f"Invalid PNG signature: {path}")

    pos = 8
    width = height = 0
    idat_chunks = []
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

    if width < 100 or height < 100 or not idat_chunks:
        raise RuntimeError(f"Invalid PNG dimensions ({width}x{height}) or missing IDAT: {path}")

    raw = zlib.decompress(b"".join(idat_chunks))
    stride = len(raw) // height
    if stride <= 1:
        raise RuntimeError(f"Unexpected PNG scanline stride={stride}: {path}")

    # Sample up to 64 evenly spaced rows; count distinct filtered byte tuples to detect solid frames.
    step = max(1, height // 64)
    samples = set()
    for y in range(0, height, step):
        row = raw[y * stride + 1 : (y + 1) * stride]
        if len(row) >= 32:
            for x in range(0, len(row) - 4, max(4, len(row) // 16)):
                samples.add(row[x : x + 4])

    if len(samples) < 8:
        raise RuntimeError(f"Screenshot appears blank or solid-color ({len(samples)} distinct samples): {path}")

    print(f"Screenshot OK: {path} ({width}x{height}, {size} bytes, {len(samples)} sample patterns)")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print("Usage: check_screenshot.py <png_path>", file=sys.stderr)
        sys.exit(2)
    try:
        check_png(sys.argv[1])
    except Exception as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        sys.exit(1)
