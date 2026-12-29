#!/usr/bin/env python3
"""Fails when a Windows program or library in a folder needs a DLL that a clean Windows does not have.

Every DLL in the import table must be in the folder itself or be part of Windows. The Visual C++ runtime
is not part of Windows, although most computers have it from another program; without it libwebp does not load.
"""

from __future__ import annotations

import argparse
import os
import re
import struct
import sys
from pathlib import Path

BINARY_SUFFIXES = {".exe", ".dll"}
API_SET = re.compile(r"(api|ext)-ms-win-", re.IGNORECASE)
VISUAL_CPP_RUNTIME = re.compile(r"(vcruntime|msvcp|vccorlib|concrt|vcomp|mfc|atl)\d+", re.IGNORECASE)

PE32_PLUS = 0x20B
IMPORT_DIRECTORY = 1
IMPORT_DESCRIPTOR_SIZE = 20


def read_imports(data: bytes) -> list[str]:
    """Returns the DLL names in the import table of a PE file."""
    pe_header = struct.unpack_from("<I", data, 0x3C)[0]
    if data[:2] != b"MZ" or data[pe_header : pe_header + 4] != b"PE\0\0":
        raise ValueError("not a Windows program or library")
    section_count, optional_size = struct.unpack_from("<H12xH", data, pe_header + 6)
    optional = pe_header + 24
    directories = optional + (112 if struct.unpack_from("<H", data, optional)[0] == PE32_PLUS else 96)
    import_address = struct.unpack_from("<I", data, directories + 8 * IMPORT_DIRECTORY)[0]
    if import_address == 0:
        return []

    sections = [struct.unpack_from("<4I", data, optional + optional_size + 40 * i + 8) for i in range(section_count)]

    def offset(address: int) -> int:
        for virtual_size, start, raw_size, raw_offset in sections:
            if start <= address < start + max(virtual_size, raw_size):
                return raw_offset + address - start
        raise ValueError(f"address {address:#x} is outside every section")

    names = []
    descriptor = offset(import_address)
    while (name_address := struct.unpack_from("<I", data, descriptor + 12)[0]) != 0:
        name = offset(name_address)
        names.append(data[name : data.index(b"\0", name)].decode("ascii"))
        descriptor += IMPORT_DESCRIPTOR_SIZE
    return names


def find_missing(folder: Path, system_folder: Path | None) -> tuple[int, list[str]]:
    """Returns how many files were checked and one line for each DLL that a clean Windows would not find."""
    binaries = sorted(path for path in folder.iterdir() if path.suffix.lower() in BINARY_SUFFIXES)
    bundled = {path.name.lower() for path in binaries}
    system = {path.name.lower() for path in system_folder.iterdir()} if system_folder else None

    def is_available(name: str) -> bool:
        if name.lower() in bundled:
            return True
        if VISUAL_CPP_RUNTIME.match(name):
            return False
        return API_SET.match(name) is not None or system is None or name.lower() in system

    missing = [
        f"{path.name} needs {name}, which is neither in the folder nor part of Windows"
        for path in binaries
        for name in read_imports(path.read_bytes())
        if not is_available(name)
    ]
    return len(binaries), missing


def windows_system_folder() -> Path | None:
    root = os.environ.get("SystemRoot")
    return Path(root) / "System32" if root else None


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("folder", type=Path)
    folder = parser.parse_args().folder

    checked, missing = find_missing(folder, windows_system_folder())
    if checked == 0:
        missing = [f"No Windows programs or libraries found in {folder}"]
    for line in missing:
        print(f"ERROR: {line}", file=sys.stderr)
    if not missing:
        print(f"Checked {checked} files in {folder}: everything they need is there or part of Windows.")
    return 1 if missing else 0


if __name__ == "__main__":
    sys.exit(main())
