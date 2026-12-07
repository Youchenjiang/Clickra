"""Guarded GitHub milestone creation and PR milestone assignment via REST."""
import hashlib
import json
import re
from pathlib import Path

from github_https import (
    assign_pr_milestone_via_rest,
    create_milestone_via_rest,
    get_pr_via_rest,
    list_milestones_via_rest,
)

REPO_ROOT = Path(__file__).resolve().parent.parent
MILESTONE_TITLE_RE = re.compile(r"^\[([FR]\d+-\d+)\]\s+.+")


def _roadmap_item_state(item_id, roadmap_path=None):
    path = Path(roadmap_path) if roadmap_path else (REPO_ROOT / "docs" / "ROADMAP.md")
    if not path.is_file():
        raise RuntimeError("docs/ROADMAP.md is missing; cannot validate milestone ID")
    text = path.read_text(encoding="utf-8")
    pattern = re.compile(rf"^-\s+\[([ x])\]\s+\*\*\[{re.escape(item_id)}\]", re.MULTILINE)
    match = pattern.search(text)
    if not match:
        return None
    return "closed" if match.group(1) == "x" else "open"


def create_milestone(repo, *, title, closed=False, description="",
                     execute=False, authorization=None, roadmap_path=None,
                     list_fn=list_milestones_via_rest,
                     create_fn=create_milestone_via_rest):
    """Preview or create one GitHub milestone bound to docs/ROADMAP.md."""
    match = MILESTONE_TITLE_RE.match(title or "")
    if not match:
        raise ValueError(
            "milestone title must start with '[Fx-y] ' or '[Rx-y] ' matching docs/ROADMAP.md"
        )
    item_id = match.group(1)
    roadmap_state = _roadmap_item_state(item_id, roadmap_path=roadmap_path)
    if roadmap_state is None:
        raise ValueError(f"milestone ID '[{item_id}]' does not exist in docs/ROADMAP.md")
    if closed and roadmap_state != "closed":
        raise ValueError(
            f"--closed is only allowed when '[{item_id}]' is marked '- [x]' in docs/ROADMAP.md"
        )

    existing = list_fn(repo)
    for item in existing:
        if item.get("title") == title:
            return {
                "status": "exists",
                "title": title,
                "number": item.get("number"),
                "state": item.get("state"),
            }

    state = "closed" if closed else "open"
    fingerprint = hashlib.sha256(
        json.dumps([title, state, description or ""], ensure_ascii=False).encode("utf-8")
    ).hexdigest()[:16]
    approval = f"milestone-create:{repo}:{fingerprint}"
    if not execute:
        return {
            "preview": approval,
            "title": title,
            "state": state,
            "description": description or "",
        }
    if authorization != approval:
        raise ValueError("exact milestone creation authorization required; preview first")

    created = create_fn(repo, title=title, state=state, description=description or "")
    return {
        "status": "created",
        "number": created.get("number"),
        "title": created.get("title"),
        "state": created.get("state"),
        "url": created.get("html_url"),
    }


def _unique_pr_numbers(prs):
    """Return deduplicated integer PR numbers preserving input order."""
    ordered = []
    for pr_num in prs:
        num = int(pr_num)
        if num not in ordered:
            ordered.append(num)
    return ordered


def _collect_pr_preview(repo, ordered_prs, milestone, get_pr_fn):
    """Fetch current milestone status for each PR in preview."""
    preview_rows = []
    missing_prs = []
    for num in ordered_prs:
        try:
            pr_data = get_pr_fn(repo, num)
            current_ms = (pr_data.get("milestone") or {}).get("title")
            status = "already_assigned" if current_ms == milestone else "pending"
            preview_rows.append({
                "pr": num,
                "title": pr_data.get("title"),
                "current_milestone": current_ms,
                "target_milestone": milestone,
                "status": status,
            })
        except (OSError, RuntimeError, ValueError) as exc:
            missing_prs.append(num)
            preview_rows.append({
                "pr": num,
                "title": None,
                "current_milestone": None,
                "target_milestone": milestone,
                "status": "missing",
                "error": str(exc),
            })
    return preview_rows, missing_prs


def _execute_milestone_assign(repo, milestone, milestone_num, preview_rows,
                              get_pr_fn, patch_fn):
    """Assign and verify milestone for each PR, failing closed with progress."""
    completed = []
    for idx, row in enumerate(preview_rows):
        num = row["pr"]
        try:
            if row["status"] != "already_assigned":
                patch_fn(repo, num, milestone_num)
            verified = get_pr_fn(repo, num)
            verified_title = (verified.get("milestone") or {}).get("title")
            if verified_title != milestone:
                raise RuntimeError(
                    f"milestone verification mismatch on PR #{num}: got {verified_title!r}"
                )
            completed.append({
                "pr": num,
                "title": verified.get("title"),
                "milestone": verified_title,
            })
        except (OSError, RuntimeError, ValueError) as exc:
            remaining = [r["pr"] for r in preview_rows[idx:]]
            raise RuntimeError(
                f"milestone assign failed on PR #{num}: {exc}; "
                f"completed={[c['pr'] for c in completed]}, remaining={remaining}"
            ) from exc
    return completed


def assign_milestone(repo, *, milestone, prs, execute=False, authorization=None,
                     list_fn=list_milestones_via_rest,
                     get_pr_fn=get_pr_via_rest,
                     patch_fn=assign_pr_milestone_via_rest):
    """Preview or assign one existing milestone to one or more PRs (milestone field only)."""
    if not prs:
        raise ValueError("at least one PR number is required")
    ordered_prs = _unique_pr_numbers(prs)
    milestones = list_fn(repo)
    target = next((m for m in milestones if m.get("title") == milestone), None)
    preview_rows, missing_prs = _collect_pr_preview(repo, ordered_prs, milestone, get_pr_fn)

    fingerprint = hashlib.sha256(
        json.dumps([milestone, ordered_prs], ensure_ascii=False).encode("utf-8")
    ).hexdigest()[:16]
    approval = f"milestone-assign:{repo}:{fingerprint}"

    if not execute:
        return {
            "preview": approval,
            "milestone": milestone,
            "milestone_exists": target is not None,
            "milestone_number": target.get("number") if target else None,
            "prs": preview_rows,
        }

    if authorization != approval:
        raise ValueError("exact milestone assignment authorization required; preview first")
    if target is None:
        raise ValueError(f"GitHub milestone does not exist: {milestone}")
    if missing_prs:
        raise RuntimeError(f"PR(s) not found: {missing_prs}")

    completed = _execute_milestone_assign(
        repo, milestone, target["number"], preview_rows, get_pr_fn, patch_fn
    )
    return {
        "status": "assigned",
        "milestone": milestone,
        "completed": completed,
    }
