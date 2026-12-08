"""PR creation is separately authorized and checked against the remote SHA."""
import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import pr_creation


class CreateTests(unittest.TestCase):
    def test_creation_rejects_pr_sequence_branch_before_external_reads(self):
        with patch.object(pr_creation, "_read") as reader:
            with self.assertRaisesRegex(ValueError, "PR sequence"):
                pr_creation.current_branch("user/repo", "refactor/storage-settings-pr2")
            reader.assert_not_called()

    @staticmethod
    def body_file(folder):
        body = Path(folder) / "pr.md"
        body.write_text(
            "## Summary\nA\n## Changes\nB\n## Validation\nC\n## Review Checklist\n"
            "- [x] **Behavior**: reviewed changes\n"
            "- [x] **Regression**: test evidence recorded\n"
            "- [x] **Compatibility**: compatible\n"
            "- [x] **Security**: secure\n"
            "- [x] **Documentation**: docs updated\n"
            "- [x] **External provider**: none\n",
            encoding="utf-8")
        return body

    def test_preview_and_wrong_authorization_never_create_pr(self):
        with TemporaryDirectory() as folder:
            body = self.body_file(folder)
            kwargs = dict(title="feat(agent): integrate PR governance", body_file=str(body),
                          label="agent", milestone="Plan")
            with patch.object(pr_creation, "current_branch", return_value="a" * 40), \
                 patch.object(pr_creation, "validate_metadata"), \
                 patch.object(pr_creation.subprocess, "run") as runner:
                preview = pr_creation.create("user/repo", "feature/workflow", **kwargs)
                self.assertIn("user/repo:feature/workflow:", preview["preview"])
                with self.assertRaisesRegex(ValueError, "authorization"):
                    pr_creation.create("user/repo", "feature/workflow", **kwargs,
                                       execute=True, authorization="incorrect")
                runner.assert_not_called()

    def test_authorized_create_verifies_pr_head_and_does_not_mutate_comments(self):
        with TemporaryDirectory() as folder:
            body = self.body_file(folder)
            kwargs = dict(title="feat(agent): integrate PR governance", body_file=str(body),
                          label="agent", milestone="Plan")
            sha = "a" * 40
            with patch.object(pr_creation, "current_branch", return_value=sha), \
                 patch.object(pr_creation, "validate_metadata"), \
                 patch.object(pr_creation, "_read", return_value=(
                     '{"number":123,"headRefOid":"' + sha + '","baseRefName":"main",'
                     '"url":"https://github.com/user/repo/pull/123"}')), \
                 patch.object(pr_creation, "executable", return_value="/bin/gh"), \
                 patch.object(pr_creation.subprocess, "run") as runner:
                runner.return_value = SimpleNamespace(
                    returncode=0, stdout="https://github.com/user/repo/pull/123\n")
                approval = pr_creation.create("user/repo", "feature/workflow", **kwargs)["preview"]
                result = pr_creation.create("user/repo", "feature/workflow", **kwargs,
                                            execute=True, authorization=approval, runner=runner)
            self.assertEqual(sha, result["head"])
            argv = runner.call_args.args[0]
            self.assertEqual(["/bin/gh", "pr", "create"], argv[:3])
            self.assertNotIn("comment", argv)
            self.assertNotIn("merge", argv)
            self.assertFalse(runner.call_args.kwargs["shell"])

    def test_existing_pr_fails_before_write(self):
        sha = "a" * 40
        values = {
            ("git", "rev-parse", "HEAD"): sha,
            ("git", "branch", "--show-current"): "feature/valid-workflow",
            ("git", "status", "--porcelain"): "",
            ("git", "rev-parse", "origin/main"): "b" * 40,
            ("git", "ls-remote", "--heads", "origin", "main"): "b" * 40 + "\trefs/heads/main",
            ("gh", "pr", "list", "--state", "open", "--head", "feature/valid-workflow",
             "--repo", "user/repo", "--json", "number"): '[{"number":123}]'}
        with self.assertRaisesRegex(RuntimeError, "existing"), \
             patch.object(pr_creation, "_read", side_effect=lambda argv: values[tuple(argv)]), \
             patch.object(pr_creation, "remote_head", return_value=sha):
            pr_creation.current_branch("user/repo", "feature/valid-workflow")

    def test_current_branch_permits_reuse_when_no_open_pr_exists(self):
        sha = "a" * 40
        values = {
            ("git", "rev-parse", "HEAD"): sha,
            ("git", "branch", "--show-current"): "feature/valid-workflow",
            ("git", "status", "--porcelain"): "",
            ("git", "rev-parse", "origin/main"): "b" * 40,
            ("git", "ls-remote", "--heads", "origin", "main"): "b" * 40 + "\trefs/heads/main",
            ("gh", "pr", "list", "--state", "open", "--head", "feature/valid-workflow",
             "--repo", "user/repo", "--json", "number"): '[]'}
        with patch.object(pr_creation, "_read", side_effect=lambda argv: values[tuple(argv)]), \
             patch.object(pr_creation, "remote_head", return_value=sha):
            self.assertEqual(sha, pr_creation.current_branch("user/repo", "feature/valid-workflow"))

    def test_invalid_milestone_fails_during_preview(self):
        with TemporaryDirectory() as folder:
            body = self.body_file(folder)
            with patch.object(pr_creation, "current_branch", return_value="a" * 40), \
                 patch.object(pr_creation, "executable", return_value="/bin/gh"), \
                 patch.object(pr_creation.subprocess, "run") as runner:
                runner.side_effect = [
                    SimpleNamespace(returncode=0, stdout='[[{"name":"agent"}]]'),
                    SimpleNamespace(returncode=0, stdout='[[{"title":"Real Milestone"}]]')]
                with self.assertRaisesRegex(ValueError, "milestone does not exist"):
                    pr_creation.create("user/repo", "feature/workflow",
                                       title="feat(agent): test", body_file=str(body),
                                       label="agent", milestone="Plan")
                self.assertEqual(2, runner.call_count)
                self.assertTrue(all("create" not in call.args[0] for call in runner.call_args_list))

    def test_unknown_create_outcome_is_not_retried(self):
        with TemporaryDirectory() as folder:
            body = self.body_file(folder)
            options = dict(title="feat(agent): test", body_file=str(body), label="agent", milestone="Plan")
            with patch.object(pr_creation, "current_branch", return_value="a" * 40), \
                 patch.object(pr_creation, "validate_metadata"), \
                 patch.object(pr_creation, "executable", return_value="/bin/gh"):
                approval = pr_creation.create("user/repo", "feature/workflow", **options)["preview"]
                runner = unittest.mock.Mock(side_effect=TimeoutError("response lost"))
                with self.assertRaisesRegex(RuntimeError, "outcome unknown"):
                    pr_creation.create("user/repo", "feature/workflow", **options,
                                       execute=True, authorization=approval, runner=runner)
                runner.assert_called_once()

    def test_non_exempt_pr_requires_milestone(self):
        with TemporaryDirectory() as folder:
            body = self.body_file(folder)
            with self.assertRaisesRegex(ValueError, "milestone required"):
                pr_creation.validate_creation_inputs("feat(core): test", str(body), "agent", None, None)
            for exempt in ("release", "hotfix", "deps", "dependencies", "docs", "chore"):
                pr_creation.validate_creation_inputs("docs(docs): update module guide", str(body), exempt, None, None)

    def test_metadata_validates_roadmap_alignment(self):
        with patch.object(pr_creation, "executable", return_value="/bin/gh"), \
             patch.object(pr_creation, "_read", return_value=""), \
             patch.object(pr_creation.subprocess, "run") as runner:
            runner.side_effect = [
                SimpleNamespace(returncode=0, stdout='[[{"name":"agent"}]]'),
                SimpleNamespace(returncode=0, stdout='[[{"title":"[F9-99] Quantum Portal"}]]')]
            with self.assertRaisesRegex(ValueError, "not tracked in docs/ROADMAP.md"):
                pr_creation.validate_metadata("user/repo", "agent", "[F9-99] Quantum Portal", None)

    def test_draft_preview_and_authorization_are_not_interchangeable(self):
        with TemporaryDirectory() as folder:
            body = self.body_file(folder)
            kwargs = dict(title="feat(agent): draft test", body_file=str(body),
                          label="agent", milestone="Plan")
            with patch.object(pr_creation, "current_branch", return_value="a" * 40), \
                 patch.object(pr_creation, "validate_metadata"), \
                 patch.object(pr_creation.subprocess, "run") as runner:
                ready_preview = pr_creation.create("user/repo", "feature/workflow", **kwargs, draft=False)
                draft_preview = pr_creation.create("user/repo", "feature/workflow", **kwargs, draft=True)
                self.assertFalse(ready_preview["draft"])
                self.assertTrue(draft_preview["draft"])
                self.assertNotEqual(ready_preview["preview"], draft_preview["preview"])
                with self.assertRaisesRegex(ValueError, "authorization"):
                    pr_creation.create("user/repo", "feature/workflow", **kwargs,
                                       draft=True, execute=True, authorization=ready_preview["preview"])
                with self.assertRaisesRegex(ValueError, "authorization"):
                    pr_creation.create("user/repo", "feature/workflow", **kwargs,
                                       draft=False, execute=True, authorization=draft_preview["preview"])
                runner.assert_not_called()

    def test_draft_create_passes_draft_to_gh_and_rest_fallback(self):
        with TemporaryDirectory() as folder:
            body = self.body_file(folder)
            kwargs = dict(title="feat(agent): draft test", body_file=str(body),
                          label="agent", milestone="Plan", draft=True)
            sha = "a" * 40
            tls_fail = SimpleNamespace(
                returncode=1, stdout="",
                stderr='Post "https://api.github.com/graphql": x509: certificate signed by unknown authority',
            )
            with patch.object(pr_creation, "current_branch", return_value=sha), \
                 patch.object(pr_creation, "validate_metadata"), \
                 patch.object(pr_creation, "_read", return_value=(
                     '{"number":124,"headRefOid":"' + sha + '","baseRefName":"main",'
                     '"url":"https://github.com/user/repo/pull/124"}')), \
                 patch.object(pr_creation, "_fetch_github_entries", return_value=[{"title": "Plan", "number": 7}]), \
                 patch.object(pr_creation, "executable", return_value="/bin/gh"), \
                 patch.object(pr_creation, "create_pr_via_rest", return_value="https://github.com/user/repo/pull/124") as rest_create:
                approval = pr_creation.create("user/repo", "feature/workflow", **kwargs)["preview"]
                runner = unittest.mock.Mock(return_value=tls_fail)
                result = pr_creation.create("user/repo", "feature/workflow", **kwargs,
                                            execute=True, authorization=approval, runner=runner)
            self.assertEqual(124, result["number"])
            self.assertIn("--draft", runner.call_args.args[0])
            self.assertTrue(rest_create.call_args.kwargs["draft"])


if __name__ == "__main__":
    unittest.main()
