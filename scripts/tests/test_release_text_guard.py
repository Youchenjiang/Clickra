"""Unit tests for release_text_guard (N1-N6)."""

import sys
from pathlib import Path
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from release_text_guard import evaluate_release_text_rules, extract_changelog_current_section, _section_signature


def _store_texts(bullet_count=2, extra=""):
    bullets = "\n".join(f"- Item {i}" for i in range(bullet_count))
    body = f"## What's new in this version\n\n{bullets}{extra}\n"
    return {loc: body for loc in ("EN", "ZH", "JA", "KO", "ZH-CN")}


class ReleaseTextGuardTests(unittest.TestCase):
    def test_docs_or_scripts_only_is_not_applicable(self):
        commits = [{"sha": "1", "subject": "docs: update readme", "files": ["README.md", "scripts/pr_tool.py"]}]
        res = evaluate_release_text_rules(commits, "", {})
        self.assertFalse(res["applicable"])
        self.assertTrue(res["passed"])

    def test_n1_n2_n3_n5_n6_failures_and_pass(self):
        commits = [
            {"sha": "1", "subject": "chore: bump", "files": ["CHANGELOG.md", "docs/store/StoreListing_EN.md", "docs/store/StoreListing_ZH.md", "docs/store/StoreListing_JA.md", "docs/store/StoreListing_KO.md", "docs/store/StoreListing_ZH-CN.md"]},
            {"sha": "2", "subject": "fix(core): fix pdf2img dpi", "files": ["src/Clickra.Core/Foo.cs"]},
        ]
        for commit in commits:
            commit["release_sections"] = [path for path in commit["files"] if path == "CHANGELOG.md" or path.startswith("docs/store/")]
        cl = "## [v4.2.0.0] - 2026-12-12\n- All other Windows features remain unchanged."
        stores = _store_texts(2, "\n- Windows 維持不變")
        res = evaluate_release_text_rules(
            commits, cl, stores,
            pr_updated_at="2026-12-12T00:00:00Z",
            last_product_commit_at="2026-12-15T00:00:00Z",
        )
        self.assertTrue(res["applicable"])
        self.assertFalse(res["passed"])
        joined = "\n".join(res["errors"])
        self.assertIn("N1:", joined)
        self.assertIn("N2 (EN):", joined)
        self.assertIn("N3:", joined)
        self.assertIn("N5 (CHANGELOG.md):", joined)
        self.assertIn("fix(core): fix pdf2img dpi", joined)

    def test_n4_and_n6_and_full_pass(self):
        commits = [
            {"sha": "1", "subject": "fix(core): fix pdf2img dpi", "files": ["src/Clickra.Core/Foo.cs"]},
            {"sha": "2", "subject": "docs: finalize release text", "files": ["CHANGELOG.md", "docs/store/StoreListing_EN.md", "docs/store/StoreListing_ZH.md", "docs/store/StoreListing_JA.md", "docs/store/StoreListing_KO.md", "docs/store/StoreListing_ZH-CN.md"]},
        ]
        for commit in commits:
            commit["release_sections"] = [path for path in commit["files"] if path == "CHANGELOG.md" or path.startswith("docs/store/")]
        cl = "## [v4.2.0.0] - 2026-12-17\n- Fixed PDF to image DPI."
        stores = _store_texts(2)
        stores["JA"] = "## What's new in this version\n\n- Only one\n"
        res_n4 = evaluate_release_text_rules(commits, cl, stores)
        self.assertFalse(res_n4["passed"])
        self.assertIn("N4:", "\n".join(res_n4["errors"]))

        stores_ok = _store_texts(2)
        res_ok = evaluate_release_text_rules(
            commits, cl, stores_ok,
            pr_updated_at="2026-12-17T01:00:00Z",
            last_product_commit_at="2026-12-15T00:00:00Z",
        )
        self.assertTrue(res_ok["passed"], res_ok["errors"])

    def test_version_headings_and_historical_scope(self):
        for heading in ("## [v4.2.1.0]", "## [4.2.1.0]", "## v4.2.1.0", "## 4.2.1"):
            text = heading + "\n- Current\n## [v4.2.0.0]\n- unchanged"
            self.assertEqual(extract_changelog_current_section(text), "- Current")
            self.assertEqual(_section_signature(text, "CHANGELOG.md"),
                             _section_signature(text.replace("- unchanged", "- historical correction"), "CHANGELOG.md"))

    def test_historical_seven_omissions_and_unrelated_file_edits(self):
        paths = ["CHANGELOG.md"] + [f"docs/store/StoreListing_{loc}.md" for loc in _store_texts()]
        titles = [
            "feat(core): add compact options window for right-click pdf2img",
            "feat(core): update pdf2img clarity options and 5-locale strings",
            "fix(core): restore split double-click zoom in main and compact windows",
            "fix(core): position CompactProgressWindow before Show on target screen",
            "fix(core): show fallback text and disable actions for empty history rows",
            "test(core): verify PrintOptionsView NumericUpDown height and centering",
            "fix(core): serialize pdf compression progress updates",
        ]
        commits = [{"subject": "docs: initial release text", "files": paths, "release_sections": paths}]
        commits += [{"subject": title, "files": ["src/Clickra.Core/Foo.cs"],
                     "committed_at": "2026-12-15T00:00:00Z"} for title in titles]
        commits.append({"subject": "docs: edit unrelated sections", "files": paths, "release_sections": []})
        stale = evaluate_release_text_rules(commits, "## [v4.2.0.0]\n- Windows unchanged", _store_texts(),
            pr_updated_at="2026-12-12T00:00:00Z", last_product_commit_at="2026-12-15T00:00:00Z")
        joined = "\n".join(stale["errors"])
        for rule in ("N1:", "N2 (EN):", "N3:", "N5 (CHANGELOG.md):"):
            self.assertIn(rule, joined)
        for title in titles:
            self.assertIn(title, joined)
        commits.append({"subject": "docs: update one locale", "files": [paths[1]], "release_sections": [paths[1]]})
        result = evaluate_release_text_rules(commits, "## [v4.2.0.0]\n- Corrected", _store_texts())
        self.assertIn("N4:", "\n".join(result["errors"]))
        commits.append({"subject": "docs: finalize all release sections", "files": paths, "release_sections": paths})
        fixed = evaluate_release_text_rules(commits, "## [v4.2.0.0]\n- Corrected", _store_texts(),
            pr_updated_at="2026-12-16T00:00:00Z", last_product_commit_at="2026-12-15T00:00:00Z")
        self.assertTrue(fixed["passed"], fixed["errors"])

    def test_n3_fails_when_only_pushes_or_comments_occur_without_body_edit(self):
        commits = [
            {"sha": "1", "subject": "fix(core): fix pdf2img dpi", "files": ["src/Clickra.Core/Foo.cs"]},
            {"sha": "2", "subject": "docs: finalize release text", "files": ["CHANGELOG.md", "docs/store/StoreListing_EN.md", "docs/store/StoreListing_ZH.md", "docs/store/StoreListing_JA.md", "docs/store/StoreListing_KO.md", "docs/store/StoreListing_ZH-CN.md"]},
        ]
        for commit in commits:
            commit["release_sections"] = [path for path in commit["files"] if path == "CHANGELOG.md" or path.startswith("docs/store/")]
        cl = "## [v4.2.0.0] - 2026-12-17\n- Fixed PDF to image DPI."
        stores = _store_texts(2)
        # Body was created at 2026-12-12, never edited (lastEditedAt=null -> createdAt),
        # while product commit arrived at 2026-12-15 (pushes/comments update updatedAt, not lastEditedAt).
        res = evaluate_release_text_rules(
            commits, cl, stores,
            pr_updated_at="2026-12-12T00:00:00Z",
            last_product_commit_at="2026-12-15T00:00:00Z",
        )
        self.assertFalse(res["passed"])
        self.assertIn("N3:", "\n".join(res["errors"]))


if __name__ == "__main__":
    unittest.main()
