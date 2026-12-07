import io
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import github_https  # noqa: E402
import pr_milestone  # noqa: E402


class _FakeResponse(io.BytesIO):
    def __init__(self, payload):
        super().__init__(json.dumps(payload).encode("utf-8"))
        self.headers = {"Content-Type": "application/json"}

    def __enter__(self):
        return self

    def __exit__(self, *args):
        return False


class PrMilestoneTests(unittest.TestCase):
    def _write_roadmap(self, content):
        tmp = tempfile.NamedTemporaryFile("w", suffix=".md", delete=False, encoding="utf-8")
        tmp.write(content)
        tmp.close()
        self.addCleanup(lambda: Path(tmp.name).unlink(missing_ok=True))
        return tmp.name

    def test_create_preview_does_not_write_and_rejects_bad_auth(self):
        roadmap = self._write_roadmap("- [x] **[F1-18] Queue**: done\n")
        create_calls = []

        preview = pr_milestone.create_milestone(
            "Youchenjiang/Clickra",
            title="[F1-18] Queue",
            closed=True,
            description="desc",
            execute=False,
            roadmap_path=roadmap,
            list_fn=lambda repo: [],
            create_fn=lambda *a, **kw: create_calls.append((a, kw)),
        )
        self.assertIn("preview", preview)
        self.assertEqual([], create_calls)

        with self.assertRaises(ValueError):
            pr_milestone.create_milestone(
                "Youchenjiang/Clickra",
                title="[F1-18] Queue",
                closed=True,
                description="desc",
                execute=True,
                authorization=None,
                roadmap_path=roadmap,
                list_fn=lambda repo: [],
                create_fn=lambda *a, **kw: create_calls.append((a, kw)),
            )
        with self.assertRaises(ValueError):
            pr_milestone.create_milestone(
                "Youchenjiang/Clickra",
                title="[F1-18] Queue",
                closed=True,
                description="desc",
                execute=True,
                authorization="wrong-token",
                roadmap_path=roadmap,
                list_fn=lambda repo: [],
                create_fn=lambda *a, **kw: create_calls.append((a, kw)),
            )
        self.assertEqual([], create_calls)

    def test_create_rejects_missing_roadmap_id_and_uncompleted_closed(self):
        roadmap = self._write_roadmap("- [ ] **[F1-17] Cross-platform**: pending\n")
        with self.assertRaises(ValueError):
            pr_milestone.create_milestone(
                "Youchenjiang/Clickra",
                title="[F1-99] Unknown",
                roadmap_path=roadmap,
                list_fn=lambda repo: [],
            )
        with self.assertRaises(ValueError):
            pr_milestone.create_milestone(
                "Youchenjiang/Clickra",
                title="[F1-17] Cross-platform",
                closed=True,
                roadmap_path=roadmap,
                list_fn=lambda repo: [],
            )

    def test_assign_preview_no_write_and_pr_list_binding(self):
        patches = []
        pr_map = {
            265: {"title": "Queue PR", "milestone": {"title": "[F1-17] Old"}},
            266: {"title": "Test PR", "milestone": {"title": "[F1-17] Old"}},
        }
        preview = pr_milestone.assign_milestone(
            "Youchenjiang/Clickra",
            milestone="[F1-18] Queue",
            prs=[265],
            execute=False,
            list_fn=lambda repo: [{"number": 18, "title": "[F1-18] Queue"}],
            get_pr_fn=lambda repo, n: pr_map[n],
            patch_fn=lambda *a: patches.append(a),
        )
        self.assertIn("preview", preview)
        self.assertEqual([], patches)

        with self.assertRaises(ValueError):
            pr_milestone.assign_milestone(
                "Youchenjiang/Clickra",
                milestone="[F1-18] Queue",
                prs=[265, 266],
                execute=True,
                authorization=preview["preview"],
                list_fn=lambda repo: [{"number": 18, "title": "[F1-18] Queue"}],
                get_pr_fn=lambda repo, n: pr_map[n],
                patch_fn=lambda *a: patches.append(a),
            )
        self.assertEqual([], patches)

    def test_assign_sends_only_milestone_field_via_http(self):
        requests_seen = []

        def fake_opener(req, timeout=30):
            self.assertGreater(timeout, 0)
            body = json.loads(req.data.decode("utf-8")) if req.data else None
            requests_seen.append((req.get_method(), req.full_url, body))
            if req.get_method() == "GET" and "/milestones" in req.full_url:
                return _FakeResponse([{"number": 42, "title": "[F1-18] Queue"}])
            if req.get_method() == "GET" and "/pulls/265" in req.full_url:
                title = "[F1-18] Queue" if any(m == "PATCH" for m, _, _ in requests_seen) else "[F1-17] Old"
                return _FakeResponse({"title": "Queue PR", "milestone": {"title": title}})
            if req.get_method() == "PATCH" and "/issues/265" in req.full_url:
                return _FakeResponse({"number": 265, "milestone": {"number": 42, "title": "[F1-18] Queue"}})
            raise AssertionError(f"Unexpected request: {req.get_method()} {req.full_url}")

        preview = pr_milestone.assign_milestone(
            "Youchenjiang/Clickra",
            milestone="[F1-18] Queue",
            prs=[265],
            execute=False,
            list_fn=lambda r: github_https.list_milestones_via_rest(r, opener=fake_opener, token="tok"),
            get_pr_fn=lambda r, n: github_https.get_pr_via_rest(r, n, opener=fake_opener, token="tok"),
            patch_fn=lambda r, n, m: github_https.assign_pr_milestone_via_rest(r, n, m, opener=fake_opener, token="tok"),
        )
        result = pr_milestone.assign_milestone(
            "Youchenjiang/Clickra",
            milestone="[F1-18] Queue",
            prs=[265],
            execute=True,
            authorization=preview["preview"],
            list_fn=lambda r: github_https.list_milestones_via_rest(r, opener=fake_opener, token="tok"),
            get_pr_fn=lambda r, n: github_https.get_pr_via_rest(r, n, opener=fake_opener, token="tok"),
            patch_fn=lambda r, n, m: github_https.assign_pr_milestone_via_rest(r, n, m, opener=fake_opener, token="tok"),
        )
        self.assertEqual("assigned", result["status"])
        patch_calls = [(m, u, b) for m, u, b in requests_seen if m == "PATCH"]
        self.assertEqual(1, len(patch_calls))
        self.assertEqual({"milestone": 42}, patch_calls[0][2])


if __name__ == "__main__":
    unittest.main()
