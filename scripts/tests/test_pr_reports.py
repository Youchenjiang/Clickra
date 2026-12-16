import io
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from pr_reports import fetch_report, parse_deepsource_graphql_response


class Response(io.BytesIO):
    headers = {"Content-Type": "text/html; charset=utf-8"}

    def __init__(self, data, url):
        super().__init__(data)
        self.url = url

    def geturl(self):
        return self.url


class ReportTests(unittest.TestCase):
    def test_rejects_untrusted_url_without_network(self):
        for url in ("http://app.deepsource.com/", "https://evil.example.com/", "file:///etc/passwd"):
            with self.assertRaises(ValueError):
                fetch_report(url, lambda *_args, **_kwargs: self.fail("should not fetch"))

    def test_reads_page_text_and_embedded_issue_marker(self):
        url = "https://app.deepsource.com/gh/owner/repo/run/id/csharp/"
        html = b"<html><body><h1>Analysis failed</h1><script>allIssuesNodes:[{foo:bar}]</script></body></html>"
        report = fetch_report(url, lambda *_args, **_kwargs: Response(html, url))
        self.assertTrue(report["has_ssr_issues"])
        self.assertIn("Analysis failed", report["text"])
        self.assertNotIn("allIssuesNodes", report["text"])

    def test_rejects_untrusted_redirect(self):
        with self.assertRaisesRegex(ValueError, "redirected"):
            fetch_report("https://sonarcloud.io/project", lambda *_args, **_kwargs:
                         Response(b"<html></html>", "https://untrusted.example/"))

    def test_does_not_truncate_long_report_text(self):
        url = "https://app.deepsource.com/gh/owner/repo/run/id/csharp/"
        payload = "x" * 7500
        html = f"<html><body><p>{payload}</p></body></html>".encode("utf-8")
        report = fetch_report(url, lambda *_args, **_kwargs: Response(html, url))
        self.assertEqual(len(report["text"]), 7500)

    def test_parse_deepsource_graphql_response_single_page(self):
        sample = {
            "data": {
                "check": {
                    "id": "Q2hlY2s6cHl0aG9u",
                    "allIssues": {
                        "totalCount": 2,
                        "pageInfo": {"hasNextPage": False, "endCursor": None},
                        "edges": [
                            {
                                "node": {
                                    "shortcode": "PY-R1000",
                                    "severity": "MINOR",
                                    "category": "ANTI_PATTERN",
                                    "path": "scripts/pr_reports.py",
                                    "beginLine": 96,
                                    "text": "fetch_deepsource_issues has a cyclomatic complexity of 21",
                                }
                            },
                            {
                                "node": {
                                    "shortcode": "PY-R1000",
                                    "severity": "MINOR",
                                    "category": "ANTI_PATTERN",
                                    "path": "scripts/pr_tool.py",
                                    "beginLine": 280,
                                    "text": "diagnose has a cyclomatic complexity of 18",
                                }
                            },
                        ],
                    },
                }
            }
        }
        parsed = parse_deepsource_graphql_response(sample)
        self.assertEqual(parsed["total_count"], 2)
        self.assertFalse(parsed["has_next_page"])
        self.assertEqual(len(parsed["issues"]), 2)
        self.assertEqual(parsed["issues"][0]["rule"], "PY-R1000")

    def test_parse_deepsource_graphql_response_paginated(self):
        sample = {
            "data": {
                "check": {
                    "id": "Q2hlY2s6bGx4cWVkamU=",
                    "allIssues": {
                        "totalCount": 27,
                        "pageInfo": {"hasNextPage": True, "endCursor": "YXJyYXljb25uZWN0aW9uOjE0"},
                        "edges": [
                            {
                                "node": {
                                    "shortcode": "CS-W1059",
                                    "severity": "MAJOR",
                                    "category": "BUG_RISK",
                                    "path": "src/Clickra.Core/Rendering/PdfiumPdfPageRenderer.cs",
                                    "beginLine": 800,
                                    "text": "Externally declared unmanaged entity is exposed",
                                }
                            }
                        ],
                    },
                }
            }
        }
        parsed = parse_deepsource_graphql_response(sample)
        self.assertEqual(parsed["total_count"], 27)
        self.assertTrue(parsed["has_next_page"])
        self.assertEqual(len(parsed["issues"]), 1)
        self.assertEqual(parsed["issues"][0]["rule"], "CS-W1059")
        self.assertEqual(parsed["issues"][0]["line"], 800)


if __name__ == "__main__":
    unittest.main()
