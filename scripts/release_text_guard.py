"""Shared release-text governance checks (N1-N6) for pr_tool, pre-push, and CI policy."""

import argparse
from datetime import datetime
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

CHANGELOG_FILE = "CHANGELOG.md"
STORE_LOCALES = ("EN", "ZH", "JA", "KO", "ZH-CN")
STORE_WHAT_IS_NEW_LIMIT = 1500
FORBIDDEN_UNCHANGED_PHRASES = (
    "remain unchanged",
    "unchanged",
    "not affected",
    "維持不變",
    "不受影響",
    "保持不變",
    "変更なし",
    "影響を受けません",
    "변경되지 않음",
    "영향을 받지 않음",
    "保持不变",
    "不受影响",
)


def _git_lines(args, cwd=None):
    git_exe = shutil.which("git") or "git"
    out = subprocess.check_output([git_exe, *args], cwd=cwd, text=True, encoding="utf-8", errors="replace")
    return [line.strip() for line in out.splitlines() if line.strip()]


def _extract_section(text, heading_pattern):
    lines = text.splitlines()
    start = None
    for idx, line in enumerate(lines):
        if re.match(heading_pattern, line.strip(), re.IGNORECASE):
            start = idx + 1
            break
    if start is None:
        return ""
    collected = []
    for line in lines[start:]:
        if re.match(r"^#{1,3}\s+", line.strip()):
            break
        collected.append(line)
    return "\n".join(collected).strip()


def extract_changelog_current_section(changelog_text):
    """Extract the top-most version section from CHANGELOG.md."""
    return _extract_section(changelog_text, r"^##\s+\[?\d+\.\d+\.\d+")


def extract_store_whats_new(store_text):
    """Extract the 'What's new in this version' section from a StoreListing_*.md file."""
    return _extract_section(store_text, r"^##+\s+What's new in this version\b")


def count_bullets(section_text):
    """Count markdown bullet items in a release-notes section."""
    return sum(1 for line in section_text.splitlines() if re.match(r"^\s*[-*]\s+\S+", line))


def find_forbidden_phrases(section_text):
    """Return any forbidden unchanged-scope phrases found in section_text."""
    hits = []
    for line in section_text.splitlines():
        lowered = line.lower()
        for phrase in FORBIDDEN_UNCHANGED_PHRASES:
            if phrase.lower() in lowered:
                hits.append(line.strip())
                break
    return hits


def _commit_touches_product(files):
    return any(f.startswith(("src/", "packaging/")) for f in files)


def _feat_fix_titles_after(commits, after_idx):
    titles = []
    start = 0 if after_idx is None else after_idx + 1
    for c in commits[start:]:
        subject = c["subject"]
        if re.match(r"^(feat|fix)(\([^)]+\))?:", subject):
            titles.append(subject)
    return titles


def _last_index_touching(commits, rel_path):
    found = None
    for idx, c in enumerate(commits):
        if rel_path in c["files"]:
            found = idx
    return found


def _check_n1(commits, last_product_idx):
    idx = _last_index_touching(commits, CHANGELOG_FILE)
    if idx is None or idx < last_product_idx:
        missed = _feat_fix_titles_after(commits, idx)
        return [f"N1: {CHANGELOG_FILE} is older than the last product commit. Missing feat/fix commits: {missed}"]
    return []


def _check_n2(commits, last_product_idx):
    errors = []
    store_indices = {}
    for loc in STORE_LOCALES:
        rel = f"docs/store/StoreListing_{loc}.md"
        idx = _last_index_touching(commits, rel)
        store_indices[loc] = idx
        if idx is None or idx < last_product_idx:
            missed = _feat_fix_titles_after(commits, idx)
            errors.append(f"N2 ({loc}): {rel} is older than the last product commit. Missing feat/fix commits: {missed}")
    return errors, store_indices


def _check_n3(pr_updated_at, last_product_commit_at):
    if not pr_updated_at or not last_product_commit_at:
        return []
    pr_dt = datetime.fromisoformat(pr_updated_at.replace("Z", "+00:00"))
    prod_dt = datetime.fromisoformat(last_product_commit_at.replace("Z", "+00:00"))
    if pr_dt < prod_dt:
        return [f"N3: PR body was last updated ({pr_updated_at}) before the last product commit ({last_product_commit_at})."]
    return []


def _check_n4(store_texts, store_indices):
    counts = {loc: count_bullets(extract_store_whats_new(store_texts.get(loc, ""))) for loc in STORE_LOCALES}
    unique_counts = set(counts.values())
    if len(unique_counts) != 1 or 0 in unique_counts:
        return [f"N4: StoreListing What's new bullet counts must match and be > 0: {counts}, commits={store_indices}"]
    return []


def _check_n5(changelog_text, store_texts):
    errors = []
    cl_hits = find_forbidden_phrases(extract_changelog_current_section(changelog_text))
    if cl_hits:
        errors.append(f"N5 ({CHANGELOG_FILE}): forbidden unchanged-scope phrase(s): {cl_hits}")
    for loc in STORE_LOCALES:
        hits = find_forbidden_phrases(extract_store_whats_new(store_texts.get(loc, "")))
        if hits:
            errors.append(f"N5 (StoreListing_{loc}.md): forbidden unchanged-scope phrase(s): {hits}")
    return errors


def _check_n6(store_texts):
    errors = []
    for loc in STORE_LOCALES:
        sec = extract_store_whats_new(store_texts.get(loc, ""))
        if len(sec) > STORE_WHAT_IS_NEW_LIMIT:
            errors.append(f"N6 (StoreListing_{loc}.md): What's new length {len(sec)} exceeds {STORE_WHAT_IS_NEW_LIMIT} chars.")
    return errors


def evaluate_release_text_rules(
    commits,
    changelog_text,
    store_texts,
    pr_updated_at=None,
    last_product_commit_at=None,
):
    """Evaluate N1-N6 release-text rules on structured commit and file inputs."""
    last_product_idx = None
    for idx, c in enumerate(commits):
        if _commit_touches_product(c["files"]):
            last_product_idx = idx

    if last_product_idx is None:
        return {"applicable": False, "passed": True, "errors": []}

    n2_errors, store_indices = _check_n2(commits, last_product_idx)
    errors = (
        _check_n1(commits, last_product_idx)
        + n2_errors
        + _check_n3(pr_updated_at, last_product_commit_at)
        + _check_n4(store_texts, store_indices)
        + _check_n5(changelog_text, store_texts)
        + _check_n6(store_texts)
    )
    return {"applicable": True, "passed": len(errors) == 0, "errors": errors}


def collect_commits(base_ref, head_ref="HEAD", cwd=None):
    """Collect commit metadata and touched files in base_ref..head_ref (oldest first)."""
    shas = _git_lines(["rev-list", "--reverse", f"{base_ref}..{head_ref}"], cwd=cwd)
    commits = []
    for sha in shas:
        subject = _git_lines(["show", "-s", "--format=%s", sha], cwd=cwd)[0]
        files = _git_lines(["diff-tree", "--no-commit-id", "--name-only", "-r", sha], cwd=cwd)
        commits.append({"sha": sha, "subject": subject, "files": files})
    return commits


def run_repo_check(base_ref, head_ref="HEAD", repo_root=None, pr_updated_at=None):
    """Run N1-N6 against a git repository."""
    root = Path(repo_root or ".")
    commits = collect_commits(base_ref, head_ref, cwd=root)
    last_prod_at = None
    for c in reversed(commits):
        if _commit_touches_product(c["files"]):
            last_prod_at = _git_lines(["show", "-s", "--format=%cI", c["sha"]], cwd=root)[0]
            break
    changelog_path = root / CHANGELOG_FILE
    changelog_text = changelog_path.read_text(encoding="utf-8", errors="replace") if changelog_path.exists() else ""
    store_texts = {}
    for loc in STORE_LOCALES:
        p = root / "docs" / "store" / f"StoreListing_{loc}.md"
        store_texts[loc] = p.read_text(encoding="utf-8", errors="replace") if p.exists() else ""
    return evaluate_release_text_rules(
        commits,
        changelog_text,
        store_texts,
        pr_updated_at=pr_updated_at,
        last_product_commit_at=last_prod_at,
    )


def main(argv=None):
    parser = argparse.ArgumentParser(description="Check N1-N6 release text governance rules.")
    parser.add_argument("--base", default="origin/main")
    parser.add_argument("--head", default="HEAD")
    parser.add_argument("--pr-updated-at", default=None)
    parser.add_argument("--json", action="store_true")
    args = parser.parse_args(argv)
    result = run_repo_check(args.base, args.head, pr_updated_at=args.pr_updated_at)
    if args.json:
        print(json.dumps(result, indent=2, ensure_ascii=False))
    else:
        for err in result["errors"]:
            print(err, file=sys.stderr)
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
