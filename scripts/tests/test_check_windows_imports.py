from __future__ import annotations

import struct
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import check_windows_imports as imports

SECTION_ADDRESS = 0x1000
SECTION_OFFSET = 0x200


def make_library(*names: str, is_64_bit: bool = True) -> bytes:
    """Builds the smallest file that has the given names in its import table."""
    table_size = 20 * (len(names) + 1)
    table = b""
    texts = b""
    for name in names:
        table += struct.pack("<5I", 0, 0, 0, SECTION_ADDRESS + table_size + len(texts), 0)
        texts += name.encode("ascii") + b"\0"
    section = table.ljust(table_size, b"\0") + texts

    directories = struct.pack("<4I", 0, 0, SECTION_ADDRESS if names else 0, len(table)).ljust(128, b"\0")
    optional = struct.pack("<H", 0x20B if is_64_bit else 0x10B).ljust(112 if is_64_bit else 96, b"\0") + directories
    header = b"MZ".ljust(0x3C, b"\0") + struct.pack("<I", 0x40) + b"PE\0\0"
    header += struct.pack("<HH12xHH", 0x8664, 1, len(optional), 0) + optional
    header += b".rdata\0\0" + struct.pack("<4I16x", len(section), SECTION_ADDRESS, len(section), SECTION_OFFSET)
    return header.ljust(SECTION_OFFSET, b"\0") + section


class WindowsImportsTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name) / "app"
        self.system = Path(temp.name) / "System32"
        self.folder.mkdir()
        self.system.mkdir()
        # A computer that builds Clickra has the runtime in System32, a clean Windows does not.
        for name in ("KERNEL32.dll", "VCRUNTIME140.dll"):
            (self.system / name).touch()

    def add(self, name: str, *needed: str) -> None:
        (self.folder / name).write_bytes(make_library(*needed))

    def test_reads_the_import_table(self) -> None:
        for is_64_bit in (True, False):
            with self.subTest(is_64_bit=is_64_bit):
                data = make_library("KERNEL32.dll", "VCRUNTIME140.dll", is_64_bit=is_64_bit)
                self.assertEqual(imports.read_imports(data), ["KERNEL32.dll", "VCRUNTIME140.dll"])
        self.assertEqual(imports.read_imports(make_library()), [])

    def test_rejects_other_files(self) -> None:
        data = b"not a library".ljust(0x100, b"\0")
        with self.assertRaises(ValueError):
            imports.read_imports(data)

    def test_missing_runtime_is_reported_even_when_this_computer_has_it(self) -> None:
        self.add("libwebp.dll", "KERNEL32.dll", "VCRUNTIME140.dll")
        for system in (self.system, None):
            with self.subTest(system=system):
                checked, missing = imports.find_missing(self.folder, system)
                self.assertEqual(checked, 1)
                self.assertEqual(len(missing), 1)
                self.assertIn("libwebp.dll needs VCRUNTIME140.dll", missing[0])

    def test_bundled_runtime_is_enough(self) -> None:
        self.add("libwebp.dll", "KERNEL32.dll", "VCRUNTIME140.dll", "api-ms-win-crt-heap-l1-1-0.dll")
        self.add("vcruntime140.dll", "KERNEL32.dll")
        self.assertEqual(imports.find_missing(self.folder, self.system), (2, []))

    def test_unknown_library_is_reported(self) -> None:
        self.add("Clickra.exe", "other.dll")
        _, missing = imports.find_missing(self.folder, self.system)
        self.assertEqual(len(missing), 1)
        self.assertIn("Clickra.exe needs other.dll", missing[0])


if __name__ == "__main__":
    unittest.main()
