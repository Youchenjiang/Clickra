"""Unit tests for verify_release_notes.py."""

import sys
from pathlib import Path
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from verify_release_notes import compare_release_body_and_assets


class VerifyReleaseNotesTests(unittest.TestCase):
    def test_matching_body_and_assets_pass(self):
        res = compare_release_body_and_assets("hello\n", "hello", ["b.zip", "a.zip"], ["a.zip", "b.zip"])
        self.assertTrue(res["passed"])
        self.assertEqual(res["errors"], [])

    def test_mismatched_body_or_assets_fail(self):
        res = compare_release_body_and_assets("old", "new", ["a.zip"], ["a.zip", "b.zip"])
        self.assertFalse(res["passed"])
        self.assertEqual(len(res["errors"]), 2)


if __name__ == "__main__":
    unittest.main()
