"""Unit tests for scripts/github_https.py and pr_tool TLS fallback dispatch."""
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
    """Minimal urlopen response stub supporting read(), headers, and context manager."""

    def __init__(self, text, headers=None):
        self._data = text.encode("utf-8") if isinstance(text, str) else text
        self.headers = headers or {}

    def read(self):
        return self._data

    def __enter__(self):
        return self

    def __exit__(self, *_args):
        return False


class GithubHttpsTests(unittest.TestCase):
    """Tests for GitHub HTTPS fallback parsing, pagination, and error handling."""

    def test_is_gh_tls_error_only_matches_gh_x509_failures(self):
        """Only gh invocations with x509/TLS errors trigger fallback."""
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
        """GraphQL fallback preserves exact query and coerces -F variables."""
        captured = {}
        query_str = "query($n:Int!){ok}"

        def fake_opener(req, **_kwargs):
            captured["url"] = req.full_url
            captured["method"] = req.get_method()
            captured["auth"] = req.get_header("Authorization")
            captured["body"] = json.loads(req.data.decode("utf-8"))
            return _FakeResponse('{"data":{"ok":true}}')

        out = github_https.gh_https_fallback(
            ["gh", "api", "graphql", "-f", f"query={query_str}", "-f", "owner=Youchenjiang", "-F", "number=263"],
            opener=fake_opener,
            token="tok-123",
        )
        self.assertEqual('{"data":{"ok":true}}', out)
        self.assertEqual("https://api.github.com/graphql", captured["url"])
        self.assertEqual("POST", captured["method"])
        self.assertEqual("Bearer tok-123", captured["auth"])
        self.assertEqual(query_str, captured["body"]["query"])
        self.assertEqual({"owner": "Youchenjiang", "number": 263}, captured["body"]["variables"])

    def test_pr_view_fallback_projects_requested_fields(self):
        """PR view fallback validates GraphQL variables and projects requested fields."""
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
                        "assignees": {"nodes": []},
                        "labels": {"nodes": [{"name": "docs"}]},
                        "milestone": None,
                        "files": {"pageInfo": {"hasNextPage": False, "endCursor": None}, "nodes": [{"path": "docs/ROADMAP.md"}]},
                        "commits": {
                            "nodes": [{
                                "commit": {
                                    "statusCheckRollup": {
                                        "contexts": {
                                            "pageInfo": {"hasNextPage": False, "endCursor": None},
                                            "nodes": [{"__typename": "CheckRun", "name": "SonarCloud", "conclusion": "SUCCESS"}],
                                        }
                                    }
                                }
                            }]
                        },
                    }
                }
            }
        }
        seen_vars = {}

        def fake_opener(req, **_kwargs):
            self.assertEqual("https://api.github.com/graphql", req.full_url)
            seen_vars.update(json.loads(req.data.decode("utf-8"))["variables"])
            return _FakeResponse(json.dumps(graphql_payload))

        out = github_https.gh_https_fallback(
            ["gh", "pr", "view", "263", "--repo", "Youchenjiang/Clickra",
             "--json", "number,state,headRefOid,statusCheckRollup,files"],
            opener=fake_opener,
            token="",
        )
        self.assertEqual("Youchenjiang", seen_vars["owner"])
        self.assertEqual("Clickra", seen_vars["name"])
        self.assertEqual(263, seen_vars["number"])
        parsed = json.loads(out)
        self.assertEqual(263, parsed["number"])
        self.assertEqual("OPEN", parsed["state"])
        self.assertEqual([{"path": "docs/ROADMAP.md"}], parsed["files"])
        self.assertEqual("SonarCloud", parsed["statusCheckRollup"][0]["name"])
        self.assertNotIn("body", parsed)

    def test_pr_view_without_number_resolves_current_branch(self):
        """PR view without explicit number resolves repo and open PR from git/REST."""
        calls = []

        def fake_opener(req, **_kwargs):
            calls.append(req.full_url)
            if "/pulls?" in req.full_url:
                return _FakeResponse('[{"number": 264}]')
            return _FakeResponse(json.dumps({
                "data": {"repository": {"pullRequest": {
                    "number": 264, "labels": {"nodes": [{"name": "ci"}]},
                    "assignees": {"nodes": []}, "milestone": None,
                    "files": {"pageInfo": {"hasNextPage": False, "endCursor": None}, "nodes": []},
                    "commits": {"nodes": []},
                }}}
            }))

        with patch.object(github_https, "_git_repo_and_branch", return_value=("Youchenjiang/Clickra", "chore/pr-tool-tls")):
            out = github_https.gh_https_fallback(
                ["gh", "pr", "view", "--json", "assignees,labels,milestone"],
                opener=fake_opener,
                token="",
            )
        self.assertEqual(
            "https://api.github.com/repos/Youchenjiang/Clickra/pulls?state=open&head=Youchenjiang%3Achore%2Fpr-tool-tls",
            calls[0],
        )
        self.assertEqual({"assignees": [], "labels": [{"name": "ci"}], "milestone": None}, json.loads(out))

    def test_pr_list_and_rest_api_fallback(self):
        """PR list and REST fallback hit exact expected URLs and query parameters."""
        urls = []

        def fake_opener(req, **_kwargs):
            urls.append(req.full_url)
            if req.full_url == "https://api.github.com/repos/Youchenjiang/Clickra/pulls?state=open&head=Youchenjiang%3Adocs%2Fv4-decisions-sync":
                return _FakeResponse('[{"number": 263}]')
            if req.full_url == "https://api.github.com/repos/Youchenjiang/Clickra/commits/abc/check-runs?per_page=100":
                return _FakeResponse('{"check_runs": []}')
            raise AssertionError(f"unexpected URL: {req.full_url}")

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
        self.assertEqual(2, len(urls))

    def test_create_pr_via_rest_reports_partial_creation_on_patch_failure(self):
        """When POST succeeds and PATCH fails, error includes created PR number and URL."""
        def fake_opener(req, **_kwargs):
            if req.get_method() == "POST":
                return _FakeResponse('{"number": 264, "html_url": "https://github.com/Youchenjiang/Clickra/pull/264"}')
            raise RuntimeError("patch failed")

        with self.assertRaisesRegex(RuntimeError, r"PR #264 .* created, but metadata update failed"):
            github_https.create_pr_via_rest(
                "Youchenjiang/Clickra",
                title="chore: test",
                body="body",
                head="chore/pr-tool-tls",
                label="ci",
                opener=fake_opener,
                token="tok",
            )

    def test_create_pr_via_rest_draft_payload(self):
        """create_pr_via_rest includes draft:true only when draft=True."""
        payloads = []

        def fake_opener(req, **_kwargs):
            if req.get_method() == "POST":
                payloads.append(json.loads(req.data.decode("utf-8")))
                return _FakeResponse('{"number": 265, "html_url": "https://github.com/Youchenjiang/Clickra/pull/265"}')
            return _FakeResponse("{}")

        github_https.create_pr_via_rest(
            "Youchenjiang/Clickra",
            title="chore: draft test",
            body="body",
            head="feat/test",
            draft=True,
            opener=fake_opener,
            token="tok",
        )
        github_https.create_pr_via_rest(
            "Youchenjiang/Clickra",
            title="chore: ready test",
            body="body",
            head="feat/test",
            draft=False,
            opener=fake_opener,
            token="tok",
        )
        self.assertIs(True, payloads[0].get("draft"))
        self.assertFalse(payloads[1].get("draft", False))

    def test_pr_tool_command_falls_back_only_on_tls_error(self):
        """pr_tool.command forwards exact argv to fallback only on x509 failures."""
        tls_fail = subprocess.CompletedProcess(
            ["gh", "api", "repos/a/b"], 1, stdout="",
            stderr='Post "https://api.github.com/graphql": tls: failed to verify certificate: x509: certificate signed by unknown authority',
        )
        with patch.object(pr_tool, "invoke", return_value=tls_fail), \
             patch.object(pr_tool, "gh_https_fallback", return_value='{"ok":true}') as fb:
            self.assertEqual('{"ok":true}', pr_tool.command(["gh", "api", "repos/a/b"]))
            fb.assert_called_once_with(["gh", "api", "repos/a/b"])

        other_fail = subprocess.CompletedProcess(["gh", "api", "repos/a/b"], 1, stdout="", stderr="HTTP 404")
        with patch.object(pr_tool, "invoke", return_value=other_fail), \
             self.assertRaisesRegex(RuntimeError, "HTTP 404"):
            pr_tool.command(["gh", "api", "repos/a/b"])


if __name__ == "__main__":
    unittest.main()
