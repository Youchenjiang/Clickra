"""Guarded publication must not bypass approval or Git hooks."""
import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import pr_publication


class PublicationTests(unittest.TestCase):
    def test_preview_rejects_pr_sequence_branch(self):
        with TemporaryDirectory() as folder, \
             patch.object(pr_publication, "invoke", return_value=SimpleNamespace(
                 stdout="feature/dashboard-pr3", returncode=0)):
            body = Path(folder) / "pr.md"
            body.write_text("draft", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "PR sequence"):
                pr_publication.push(str(body), None)

    def test_preview_does_not_write_and_exact_authorization_required(self):
        with TemporaryDirectory() as folder:
            body = Path(folder) / "body.md"
            body.write_text("draft", encoding="utf-8")

            def read(argv):
                value = {("branch", "--show-current"): "feature/valid-workflow",
                         ("rev-parse", "HEAD"): "a" * 40,
                         ("status", "--porcelain"): "",
                         ("remote", "get-url", "origin"): "https://github.com/a/b.git"}[tuple(argv[1:])]
                return SimpleNamespace(stdout=value, returncode=0)

            with patch.object(pr_publication, "invoke", side_effect=read), \
                 patch.object(pr_publication, "executable", return_value="/bin/git"), \
                 patch.object(pr_publication.subprocess, "run") as runner:
                self.assertEqual({"preview": "feature/valid-workflow:" + "a" * 40},
                                 pr_publication.push(str(body), None))
                with self.assertRaisesRegex(ValueError, "exact"):
                    pr_publication.push(str(body), "wrong", execute=True)
                runner.assert_not_called()

    def test_remote_head_requires_exact_ref(self):
        with self.assertRaisesRegex(RuntimeError, "verified"), \
             patch.object(pr_publication, "executable", return_value="/bin/git"), \
             patch.object(pr_publication.subprocess, "run",
                          return_value=SimpleNamespace(returncode=0,
                                                       stdout="a" * 40 + "\trefs/heads/other\n")):
            pr_publication.remote_head("feature/valid-workflow")

    def test_successful_push_runs_hook_without_force_and_verifies_remote(self):
        with TemporaryDirectory() as folder:
            body = Path(folder) / "body.md"
            body.write_text("draft", encoding="utf-8")
            sha = "a" * 40
            lookup = {("branch", "--show-current"): "feature/valid-workflow",
                      ("rev-parse", "HEAD"): sha, ("status", "--porcelain"): "",
                      ("remote", "get-url", "origin"): "https://github.com/a/b.git"}
            with patch.object(pr_publication, "invoke",
                              side_effect=lambda argv: SimpleNamespace(stdout=lookup[tuple(argv[1:])],
                                                                       returncode=0)), \
                 patch.object(pr_publication, "executable", return_value="/bin/git"), \
                 patch.object(pr_publication, "remote_head", return_value=sha), \
                 patch.object(pr_publication.subprocess, "run",
                              return_value=SimpleNamespace(returncode=0)) as runner:
                self.assertEqual({"pushed": f"feature/valid-workflow:{sha}"},
                                 pr_publication.push(str(body), f"feature/valid-workflow:{sha}", execute=True,
                                                     runner=runner))
            argv = runner.call_args.args[0]
            self.assertEqual(["/bin/git", "-c", "core.hooksPath=scripts/hooks", "push", "origin",
                              "refs/heads/feature/valid-workflow:refs/heads/feature/valid-workflow"], argv)
            self.assertFalse(runner.call_args.kwargs["shell"])
            self.assertNotIn("--no-verify", argv)
            self.assertEqual(str(body.resolve()), runner.call_args.kwargs["env"]["CLICKRA_PR_BODY_FILE"])

    def test_protected_branch_denied_even_in_preview(self):
        with TemporaryDirectory() as folder:
            body = Path(folder) / "body.md"
            body.write_text("draft", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "protected"), \
                 patch.object(pr_publication, "invoke", side_effect=[
                    SimpleNamespace(stdout="main", returncode=0),
                    SimpleNamespace(stdout="a" * 40, returncode=0)]):
                pr_publication.push(str(body), None)

    def test_sync_main_fast_forwards_and_supports_prune(self):
        before = "a" * 40
        after = "b" * 40
        calls = []

        def fake_invoke(argv):
            key = tuple(argv[1:])
            if key == ("remote", "get-url", "origin"):
                return SimpleNamespace(stdout="https://github.com/Youchenjiang/Clickra.git", returncode=0)
            if key == ("branch", "--show-current"):
                return SimpleNamespace(stdout="main", returncode=0)
            if key == ("status", "--porcelain", "--untracked-files=no"):
                return SimpleNamespace(stdout="", returncode=0)
            if key == ("rev-parse", "origin/main"):
                return SimpleNamespace(stdout=after, returncode=0)
            if key == ("rev-parse", "HEAD"):
                sha = after if any("merge" in c for c in calls) else before
                return SimpleNamespace(stdout=sha, returncode=0)
            if key == ("merge-base", "--is-ancestor", "HEAD", "origin/main"):
                return SimpleNamespace(stdout="", returncode=0)
            raise AssertionError(f"Unexpected invoke: {argv}")

        def fake_runner(argv, **kwargs):
            calls.append(argv)
            self.assertFalse(kwargs["shell"])
            return SimpleNamespace(returncode=0, stdout="", stderr="")

        with patch.object(pr_publication, "invoke", side_effect=fake_invoke), \
             patch.object(pr_publication, "executable", return_value="/bin/git"):
            result = pr_publication.sync_main(prune=True, runner=fake_runner)

        self.assertEqual(
            {"branch": "main", "before": before, "after": after,
             "updated": True, "synced_main": True, "pruned": True},
            result,
        )
        self.assertEqual(["/bin/git", "fetch", "--prune", "origin"], calls[0])
        self.assertEqual(["/bin/git", "merge", "--ff-only", "origin/main"], calls[1])

    def test_sync_main_rejects_dirty_tracked_or_diverged_worktree(self):
        def make_fake_invoke(mapping):
            def fake_invoke(argv):
                key = tuple(argv[1:])
                if key == ("remote", "get-url", "origin"):
                    return SimpleNamespace(stdout="https://github.com/Youchenjiang/Clickra.git", returncode=0)
                if key == ("branch", "--show-current"):
                    return SimpleNamespace(stdout="main", returncode=0)
                return mapping[key]
            return fake_invoke

        for scenario, extra in (
            ("dirty", {("status", "--porcelain", "--untracked-files=no"): SimpleNamespace(stdout=" M a.txt\n", returncode=0)}),
            ("diverged", {
                ("status", "--porcelain", "--untracked-files=no"): SimpleNamespace(stdout="", returncode=0),
                ("rev-parse", "origin/main"): SimpleNamespace(stdout="b" * 40, returncode=0),
                ("rev-parse", "HEAD"): SimpleNamespace(stdout="a" * 40, returncode=0),
                ("merge-base", "--is-ancestor", "HEAD", "origin/main"): SimpleNamespace(stdout="", returncode=1),
            }),
        ):
            with self.subTest(scenario=scenario), \
                 patch.object(pr_publication, "invoke", side_effect=make_fake_invoke(extra)), \
                 patch.object(pr_publication, "executable", return_value="/bin/git"), \
                 self.assertRaises(RuntimeError):
                pr_publication.sync_main(runner=lambda *a, **k: SimpleNamespace(returncode=0, stdout="", stderr=""))

    def test_sync_main_off_main_updates_remote_tracking_ref_only(self):
        calls = []

        def fake_invoke(argv):
            key = tuple(argv[1:])
            if key == ("remote", "get-url", "origin"):
                return SimpleNamespace(stdout="https://github.com/Youchenjiang/Clickra.git", returncode=0)
            if key == ("branch", "--show-current"):
                return SimpleNamespace(stdout="feat/test-branch", returncode=0)
            if key == ("rev-parse", "origin/main"):
                return SimpleNamespace(stdout="c" * 40, returncode=0)
            raise AssertionError(f"Unexpected invoke: {argv}")

        def fake_runner(argv, **kwargs):
            calls.append(argv)
            return SimpleNamespace(returncode=0, stdout="", stderr="")

        with patch.object(pr_publication, "invoke", side_effect=fake_invoke), \
             patch.object(pr_publication, "executable", return_value="/bin/git"):
            result = pr_publication.sync_main(runner=fake_runner)

        self.assertFalse(result["synced_main"])
        self.assertTrue(result["fetched"])
        self.assertEqual("feat/test-branch", result["branch"])
        self.assertEqual([["/bin/git", "fetch", "origin"]], calls)
