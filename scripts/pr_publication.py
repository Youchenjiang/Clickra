"""Explicitly authorized, single-branch Git push; never bypass the versioned hook."""
import os
import re
import subprocess
from pathlib import Path
from process_guard import direct_network_env, executable, invoke
from branch_policy import validate_branch_name

BRANCH = re.compile(r"(?!main\Z|master\Z)[A-Za-z0-9][A-Za-z0-9._/-]*\Z")
SHA = re.compile(r"[0-9a-f]{40}\Z")


def remote_head(branch):
    if not BRANCH.fullmatch(branch) or ".." in branch or "//" in branch:
        raise ValueError("invalid remote branch")
    git_exe = executable("git")
    net_env = direct_network_env()
    result = subprocess.run(
        [git_exe, "ls-remote", "origin", f"refs/heads/{branch}"],
        capture_output=True, text=True, encoding="utf-8", errors="replace", check=False, shell=False, timeout=30, env=net_env)
    if result.returncode and os.environ.get("GIT_SSL_CAINFO") and "sec_e_untrusted_root" in (result.stderr or "").lower():
        # nosemgrep: python.lang.security.audit.dangerous-subprocess-use-audit
        result = subprocess.run(
            [git_exe, "-c", "http.sslBackend=openssl", "ls-remote", "origin", f"refs/heads/{branch}"],
            capture_output=True, text=True, encoding="utf-8", errors="replace", check=False, shell=False, timeout=30, env=net_env)
    fields = result.stdout.split()
    if result.returncode or len(fields) != 2 or fields[1] != f"refs/heads/{branch}" or not SHA.fullmatch(fields[0]):
        raise RuntimeError("remote branch SHA cannot be verified")
    return fields[0]


def _validate_push_branch(branch):
    if (not BRANCH.fullmatch(branch) or branch.endswith(".lock")
            or ".." in branch or "//" in branch or "/." in branch):
        raise ValueError("invalid or protected branch")
    if problems := validate_branch_name(branch):
        raise ValueError("; ".join(problems))


def push(body_file, authorization, *, execute=False, runner=subprocess.run):
    """Run one exact non-forced push after approval; preview makes no writes."""
    body = Path(body_file).resolve()
    if not body.is_file():
        raise ValueError("PR body file missing")
    branch = invoke(["git", "branch", "--show-current"]).stdout.strip()
    sha = invoke(["git", "rev-parse", "HEAD"]).stdout.strip()
    _validate_push_branch(branch)
    if not SHA.fullmatch(sha):
        raise ValueError("invalid current commit")
    status = invoke(["git", "status", "--porcelain"])
    if status.returncode or status.stdout.strip():
        raise RuntimeError("worktree must be clean before publication")
    remote = invoke(["git", "remote", "get-url", "origin"]).stdout.strip()
    if not re.fullmatch(r"(?:https://github\.com/|git@github\.com:)[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+(?:\.git)?", remote):
        raise ValueError("unexpected origin URL")
    expected = f"{branch}:{sha}"
    if not execute:
        return {"preview": expected}
    if authorization != expected:
        raise ValueError("exact branch:SHA approval required; preview first")
    env = direct_network_env(dict(os.environ, CLICKRA_PR_BODY_FILE=str(body)))
    # Force the repository's versioned hook for this push, even if a clone has
    # an unrelated global/user hooksPath configuration.
    result = runner([executable("git"), "-c", "core.hooksPath=scripts/hooks", "push", "origin",
                     f"refs/heads/{branch}:refs/heads/{branch}"],
                    env=env, check=False, shell=False)
    if result.returncode and os.environ.get("GIT_SSL_CAINFO") and invoke(["git", "rev-parse", "HEAD"]).stdout.strip() == sha:
        result = runner([executable("git"), "-c", "core.hooksPath=scripts/hooks",
                         "-c", "http.sslBackend=openssl", "push", "origin",
                         f"refs/heads/{branch}:refs/heads/{branch}"],
                        env=env, check=False, shell=False)
    if result.returncode:
        raise RuntimeError(f"push failed ({result.returncode})")
    # A successful process is not proof that the remote now points at this commit.
    if remote_head(branch) != sha:
        raise RuntimeError("push outcome unconfirmed: remote SHA mismatch")
    return {"pushed": expected}


def sync_main(*, prune=False, runner=subprocess.run):
    """Fetch origin and fast-forward local main without altering git config or stashing."""
    remote = invoke(["git", "remote", "get-url", "origin"]).stdout.strip()
    if not re.fullmatch(r"(?:https://github\.com/|git@github\.com:)[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+(?:\.git)?", remote):
        raise ValueError("unexpected origin URL")

    branch = invoke(["git", "branch", "--show-current"]).stdout.strip()
    if branch == "main":
        status = invoke(["git", "status", "--porcelain", "--untracked-files=no"])
        if status.returncode or status.stdout.strip():
            raise RuntimeError("worktree has uncommitted tracked or staged changes; refusing to stash or reset")

    git_exe = executable("git")
    net_env = direct_network_env()
    fetch_argv = [git_exe, "fetch"]
    if prune:
        fetch_argv.append("--prune")
    fetch_argv.append("origin")
    fetch_res = runner(fetch_argv, capture_output=True, text=True, encoding="utf-8",
                       errors="replace", check=False, shell=False, timeout=60, env=net_env)
    if fetch_res.returncode:
        err = (fetch_res.stderr or fetch_res.stdout or "").strip()
        raise RuntimeError(f"git fetch origin failed ({fetch_res.returncode}): {err}")

    base_ref = "origin/main"
    origin_main = invoke(["git", "rev-parse", base_ref]).stdout.strip()
    if branch != "main":
        current = branch or "DETACHED"
        return {
            "branch": current,
            "fetched": True,
            "synced_main": False,
            "origin_main": origin_main,
            "pruned": bool(prune),
            "note": f"Not on 'main' (currently on '{current}'); updated {base_ref} only without switching branches.",
        }

    before = invoke(["git", "rev-parse", "HEAD"]).stdout.strip()
    ancestor = invoke(["git", "merge-base", "--is-ancestor", "HEAD", base_ref])
    if ancestor.returncode:
        raise RuntimeError(f"local main has diverged from {base_ref} and cannot fast-forward (merge or rebase required; refusing to reset)")

    merge_res = runner([git_exe, "merge", "--ff-only", base_ref], capture_output=True, text=True,
                       encoding="utf-8", errors="replace", check=False, shell=False, timeout=30, env=net_env)
    if merge_res.returncode:
        err = (merge_res.stderr or merge_res.stdout or "").strip()
        raise RuntimeError(f"git merge --ff-only {base_ref} failed ({merge_res.returncode}): {err}")

    after = invoke(["git", "rev-parse", "HEAD"]).stdout.strip()
    return {
        "branch": "main",
        "before": before,
        "after": after,
        "updated": before != after,
        "synced_main": True,
        "pruned": bool(prune),
    }
