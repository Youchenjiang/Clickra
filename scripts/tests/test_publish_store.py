import importlib.util
import pathlib
import struct
import tempfile
import unittest
from unittest import mock


SCRIPT_PATH = pathlib.Path(__file__).resolve().parents[1] / "publish_store.py"
SPEC = importlib.util.spec_from_file_location("publish_store", SCRIPT_PATH)
if SPEC is None or SPEC.loader is None:
    raise RuntimeError(f"Unable to load Store publishing module from {SCRIPT_PATH}")
publish_store = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(publish_store)


class VerifyCommitStatusTests(unittest.TestCase):
    def test_confirms_accepted_status_immediately(self):
        with mock.patch.object(publish_store, "api_request", return_value={"status": "Certification"}), \
             mock.patch.object(publish_store.time, "sleep") as sleep:
            result = publish_store.verify_commit_status("token", "product", "submission")

        self.assertEqual(result, "confirmed")
        sleep.assert_not_called()

    def test_commit_failed_fails_immediately(self):
        response = {"status": "CommitFailed", "statusDetails": {"errors": []}}
        with mock.patch.object(publish_store, "api_request", return_value=response), \
             mock.patch.object(publish_store.time, "sleep") as sleep:
            result = publish_store.verify_commit_status("token", "product", "submission")

        self.assertIsNone(result)
        sleep.assert_not_called()

    def test_commit_started_is_accepted_after_short_poll_window(self):
        with mock.patch.object(publish_store, "api_request", return_value={"status": "CommitStarted"}) as request, \
             mock.patch.object(publish_store.time, "sleep") as sleep:
            result = publish_store.verify_commit_status("token", "product", "submission")

        self.assertEqual(result, "unverified")
        self.assertEqual(request.call_count, publish_store.POST_COMMIT_POLL_ATTEMPTS)
        self.assertEqual(sleep.call_count, publish_store.POST_COMMIT_POLL_ATTEMPTS - 1)
        sleep.assert_called_with(publish_store.POST_COMMIT_POLL_INTERVAL_SECONDS)

    def test_unknown_final_status_fails_closed(self):
        with mock.patch.object(publish_store, "api_request", return_value={"status": "MysteryState"}), \
             mock.patch.object(publish_store.time, "sleep"):
            result = publish_store.verify_commit_status("token", "product", "submission")

        self.assertIsNone(result)

    def test_missing_final_response_fails_closed(self):
        responses = [
            {"status": "CommitStarted"},
            {"status": "CommitStarted"},
            None,
        ]
        with mock.patch.object(publish_store, "api_request", side_effect=responses), \
             mock.patch.object(publish_store.time, "sleep"):
            result = publish_store.verify_commit_status("token", "product", "submission")

        self.assertIsNone(result)


class ParseListingTests(unittest.TestCase):
    def test_bullets_keep_parentheses_and_hints_are_left_out(self):
        parsed = publish_store.parse_listing_lines([
            "## Product Features\n",
            "*(Max 20, displayed as bullet points)*\n",
            "- Rename many files (numbering, find and replace)\n",
            "- 一括変更（連番、検索と置換）\n",
            "\n",
            "## Keywords\n",
            "*(Max 7)*\n",
            "- merge pdf\n",
        ])

        self.assertEqual(parsed["features"], [
            "Rename many files (numbering, find and replace)",
            "一括変更（連番、検索と置換）",
        ])
        self.assertEqual(parsed["keywords"], ["merge pdf"])

    def test_product_name_and_developer_reach_the_listing(self):
        parsed = publish_store.parse_listing_lines([
            "## Product Name\n", "Clickra: File Converter\n",
            "## Developed by\n", "Youchen Jiang\n",
            "## Short title\n", "Clickra\n",
            "## Voice title\n", "Clickra\n",
        ])
        base = {"Title": "Clickra", "description": "Kept"}

        publish_store.update_single_listing(base, parsed)

        self.assertEqual(base, {
            "title": "Clickra: File Converter",
            "devStudio": "Youchen Jiang",
            "description": "Kept",
        })


class ScreenshotTests(unittest.TestCase):
    def setUp(self):
        self.listings = {"en-us": publish_store.parse_listing_lines([
            "## Screenshots\n",
            "*(Max 10, in the order shown)*\n",
            "- en2.png: Merge PDF files: pick the order\n",
            "- en1.png: Right-click a file\n",
        ]), "ja-jp": publish_store.parse_listing_lines(["## Keywords\n", "- pdf\n"])}

    def test_named_screenshots_replace_the_live_ones_in_order(self):
        live = {"fileName": "old.png", "fileStatus": "Uploaded", "id": "1", "imageType": "Screenshot"}
        logo = {"fileName": "logo.png", "fileStatus": "Uploaded", "id": "2", "imageType": "Icon"}
        metadata = {"listings": {"en": {"baseListing": {"images": [dict(live), dict(logo)]}},
                                 "ja-jp": {"baseListing": {"Images": [dict(live)]}}}}

        publish_store.update_listing_image_refs(metadata, self.listings)

        self.assertEqual(metadata["listings"]["en"]["baseListing"]["images"], [
            {**live, "fileStatus": "PendingDelete"},
            logo,
            {"fileName": "en2.png", "description": "Merge PDF files: pick the order",
             "fileStatus": "PendingUpload", "imageType": "Screenshot"},
            {"fileName": "en1.png", "description": "Right-click a file",
             "fileStatus": "PendingUpload", "imageType": "Screenshot"},
        ])
        self.assertEqual(metadata["listings"]["ja-jp"]["baseListing"], {"images": [live]})

    def test_missing_screenshot_stops_before_a_submission_is_created(self):
        with tempfile.TemporaryDirectory() as image_dir:
            (pathlib.Path(image_dir) / "en1.png").touch()
            with self.assertRaises(SystemExit):
                publish_store.find_screenshot_files(image_dir, self.listings)

            (pathlib.Path(image_dir) / "en2.png").touch()
            self.assertEqual(publish_store.find_screenshot_files(image_dir, self.listings), ["en2.png", "en1.png"])


class RepositoryListingTests(unittest.TestCase):
    """The limits Partner Center sets, checked on the listings a release sends."""

    def setUp(self):
        self.root = SCRIPT_PATH.parents[1]
        self.listings = publish_store.parse_all_listings(str(self.root))

    def test_texts_stay_within_the_limits(self):
        for lang, listing in self.listings.items():
            with self.subTest(lang=lang):
                self.assertTrue(listing["title"])
                self.assertEqual(listing["devStudio"], "Youchen Jiang")
                self.assertLessEqual(len(listing["description"]), 10000)
                self.assertLessEqual(len(listing["features"]), 20)
                self.assertLessEqual(max(map(len, listing["features"])), 200)
                self.assertLessEqual(len(listing["keywords"]), 7)
                self.assertLessEqual(max(map(len, listing["keywords"])), 40)
                self.assertLessEqual(sum(len(k.split()) for k in listing["keywords"]), 21)

    def test_screenshots_exist_and_have_captions(self):
        image_dir = self.root / publish_store.IMAGE_DIR_NAME
        publish_store.find_screenshot_files(str(image_dir), self.listings)
        for lang, listing in self.listings.items():
            with self.subTest(lang=lang):
                self.assertTrue(1 <= len(listing["screenshots"]) <= 10)
                for shot in listing["screenshots"]:
                    self.assertTrue(1 <= len(shot["description"]) <= 200, shot)
                    header = (image_dir / shot["fileName"]).read_bytes()[:24]
                    width, height = struct.unpack(">II", header[16:24])
                    self.assertTrue(width >= 1366 and height >= 768, f"{shot['fileName']} is only {width} x {height}")


if __name__ == "__main__":
    unittest.main()
