import io
import json
import subprocess
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import github_https
import pr_tool


class _FakeResponse:
    def __init__(self, text):
        self._data = text.encode("utf-8")

    def read(self):
        return self._data

    def __enter__(self):
        return self

    def __exit__(self, *_args):
        return False


class GithubHttpsTests(unittest.TestCase):
    def test_is_gh_tls_error_only_matches_gh_x509_failures(self):
        self.assertTrue(github_https.is_gh_tls_error(
            ["gh", "pr", "view", "263"],
            'Post "https://api.github.com/graphql": tls: failed to verify certificate: x509: certificate signed by unknown authority',
        ))
        self.assertFalse(github_https.is_gh_tls_error(
            ["git", "ls-remote", "origin"],
            "x509: certificate signed by unknown authority",
        ))
        self.assertFalse(github_https.is_gh_tls_error(
            ["gh", "pr", "view", "263"],
            "HTTP 404: Not Found",
        ))

    def test_graphql_fallback_parses_string_and_typed_variables(self):
        captured = {}

        def fake_opener(req, timeout=30):
            captured["url"] = req.full_url
            captured["method"] = req.get_method()
            captured["auth"] = req.get_header("Authorization")
            captured["body"] = json.loads(req.data.decode("utf-8"))
            return _FakeResponse('{"data":{"ok":true}}')

        out = github_https.gh_https_fallback(
            ["gh", "api", "graphql", "-f", "query=query($n:Int!){ok}", "-f", "owner=Youchenjiang", "-F", "number=263"],
            opener=fake_opener,
            token="tok-123",
        )
        self.assertEqual('{"data":{"ok":true}}', out)
        self.assertEqual("https://api.github.com/graphql", captured["url"])
        self.assertEqual("POST", captured["method"])
        self.assertEqual("Bearer tok-123", captured["auth"])
        self.assertEqual({"owner": "Youchenjiang", "number": 263}, captured["body"]["variables"])

    def test_pr_view_fallback_projects_requested_fields(self):
        graphql_payload = {
            "data": {
                "repository": {
                    "pullRequest": {
                        "number": 263,
                        "title": "docs(docs): sync",
                        "state": "OPEN",
                        "isDraft": False,
                        "baseRefName": "main",
                        "headRefName": "docs/v4-decisions-sync",
                        "headRefOid": "a" * 40,
                        "mergeable": "MERGEABLE",
                        "reviewDecision": None,
                        "url": "https://github.com/Youchenjiang/Clickra/pull/263",
                        "body": "Body",
                        "files": {"nodes": [{"path": "docs/ROADMAP.md"}]},
                        "commits": {
                            "nodes": [{
                                "commit": {
                                    "statusCheckRollup": {
                                        "contexts": {
                                            "nodes": [{"__typename": "CheckRun", "name": "SonarCloud", "conclusion": "SUCCESS"}]
                                        }
                                    }
                                }
                            }]
                        },
                    }
                }
            }
        }

        def fake_opener(_req, timeout=30):
            return _FakeResponse(json.dumps(graphql_payload))

        out = github_https.gh_https_fallback(
            ["gh", "pr", "view", "263", "--repo", "Youchenjiang/Clickra",
             "--json", "number,state,headRefOid,statusCheckRollup,files"],
            opener=fake_opener,
            token="",
        )
        parsed = json.loads(out)
        self.assertEqual(263, parsed["number"])
        self.assertEqual("OPEN", parsed["state"])
        self.assertEqual([{"path": "docs/ROADMAP.md"}], parsed["files"])
        self.assertEqual("SonarCloud", parsed["statusCheckRollup"][0]["name"])
        self.assertNotIn("body", parsed)

    def test_pr_list_and_rest_api_fallback(self):
        urls = []

        def fake_opener(req, timeout=30):
            urls.append(req.full_url)
            if "/pulls?" in req.full_url:
                return _FakeResponse('[{"number": 263}]')
            return _FakeResponse('{"check_runs": []}')

        num = github_https.gh_https_fallback(
            ["gh", "pr", "list", "--head", "docs/v4-decisions-sync", "--repo", "Youchenjiang/Clickra",
             "--state", "open", "--json", "number", "--jq", ".[0].number"],
            opener=fake_opener,
            token="",
        )
        self.assertEqual("263", num)
        rest = github_https.gh_https_fallback(
            ["gh", "api", "repos/Youchenjiang/Clickra/commits/abc/check-runs?per_page=100"],
            opener=fake_opener,
            token="",
        )
        self.assertEqual('{"check_runs": []}', rest)
        self.assertTrue(urls[0].startswith("https://api.github.com/repos/Youchenjiang/Clickra/pulls?"))

    def test_pr_tool_command_falls_back_only_on_tls_error(self):
        tls_fail = subprocess.CompletedProcess(
            ["gh", "api", "repos/a/b"], 1, stdout="",
            stderr='Post "https://api.github.com/graphql": tls: failed to verify certificate: x509: certificate signed by unknown authority',
        )
        with patch.object(pr_tool, "invoke", return_value=tls_fail), \
             patch.object(pr_tool, "gh_https_fallback", return_value='{"ok":true}') as fb:
            self.assertEqual('{"ok":true}', pr_tool.command(["gh", "api", "repos/a/b"]))
            fb.assert_called_once()

        other_fail = subprocess.CompletedProcess(["gh", "api", "repos/a/b"], 1, stdout="", stderr="HTTP 404")
        with patch.object(pr_tool, "invoke", return_value=other_fail), \
             self.assertRaisesRegex(RuntimeError, "HTTP 404"):
            pr_tool.command(["gh", "api", "repos/a/b"])


if __name__ == "__main__":
    unittest.main()
