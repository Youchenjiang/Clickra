"""Strict executable and argv validation for governance subprocesses.

All commands use argv arrays with shell disabled. This protects against shell
metacharacter interpretation; it is not a substitute for per-command authorization.
"""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from urllib.parse import urlparse
import re

MAIN_REF = "origin/main"
DIFF_TARGET_PATTERN = re.compile(rf"^{re.escape(MAIN_REF)}\.\.\.(?:HEAD|[0-9a-fA-F]{{40}})\Z")
GIT_READ_OPERATIONS = {
    ("branch", "--show-current"),
    ("remote", "get-url", "origin"),
    ("rev-parse", "HEAD"),
    ("rev-parse", MAIN_REF),
    ("ls-remote", "--heads", "origin", "main"),
    ("ls-remote", "--tags", "origin"),
    ("merge-base", "--is-ancestor", MAIN_REF, "HEAD"),
    ("merge-base", "--is-ancestor", "HEAD", MAIN_REF),
    ("log", "--format=%B%x00", f"{MAIN_REF}..HEAD"),
    ("diff", "--quiet", MAIN_REF, "HEAD"),
    ("diff", "--name-only", f"{MAIN_REF}...HEAD"),
    ("diff", "-z", "--name-only", "--no-renames", f"{MAIN_REF}...HEAD"),
    ("status", "--porcelain"),
    ("status", "--porcelain", "--untracked-files=no"),
    ("tag", "-l"),
}
GH_READ_VERBS = {("pr", "view"), ("pr", "checks"), ("pr", "list"),
                 ("release", "view"),
    ("run", "view"), ("run", "list"), ("run", "download"), ("workflow", "list")}
REST_READ_PATH = re.compile(r"^repos/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+/(?:"
                            r"commits/[0-9a-fA-F]{40}/check-runs(?:\?per_page=100)?|"
                            r"check-runs/[1-9][0-9]*/annotations(?:\?per_page=100(?:&page=[1-9][0-9]*)?)?|"
                            r"(?:issues|pulls)/[1-9][0-9]*/(?:comments|reviews)\?per_page=100&page=[1-9][0-9]*"
                            r")$")


def executable(name):
    if name not in {"git", "gh"}:
        raise ValueError("unsupported governance executable")
    path = shutil.which(name)
    if not path:
        raise OSError(f"{name} executable not found")
    resolved = Path(path).resolve()
    if not resolved.is_file():
        raise OSError(f"invalid {name} executable")
    return str(resolved)


def _validate_github_args(argv):
    if len(argv) < 3:
        raise ValueError("unauthorized GitHub operation")
    command = tuple(argv[1:3])
    if command in GH_READ_VERBS or command == ("api", "graphql"):
        return
    if argv[1] == "api" and len(argv) == 3 and REST_READ_PATH.fullmatch(argv[2]):
        return
    raise ValueError("unauthorized GitHub operation")


def _validate_argv(argv):
    if not argv or argv[0] not in {"git", "gh"}:
        raise ValueError("only git and gh are allowed")
    if any(not isinstance(a, str) or "\x00" in a or "\n" in a or "\r" in a for a in argv):
        raise ValueError("invalid subprocess argument")
    if argv[0] == "git":
        args = tuple(argv[1:])
        if args in GIT_READ_OPERATIONS:
            return
        if (len(argv) == 6 and argv[1:5] == ["diff", "-z", "--name-only", "--no-renames"]
                and DIFF_TARGET_PATTERN.fullmatch(argv[5])):
            return
        raise ValueError("unauthorized git operation")
    if argv[0] == "gh":
        _validate_github_args(argv)


_PROXY_KEYS = (
    "HTTP_PROXY",
    "HTTPS_PROXY",
    "ALL_PROXY",
    "http_proxy",
    "https_proxy",
    "all_proxy",
)
_CA_KEYS = ("GIT_SSL_CAINFO", "SSL_CERT_FILE", "git_ssl_cainfo", "ssl_cert_file")
PROXY_STATE = {"noticed": False}


def _is_loopback_proxy(value):
    """Return True when proxy URL/host points to a loopback address."""
    if not value or not value.strip():
        return False
    raw = value.strip()
    target = raw if "://" in raw else f"//{raw}"
    host = (urlparse(target).hostname or "").lower()
    return host in ("127.0.0.1", "localhost", "::1")


def _is_temp_proxy_cert(path_str, env):
    """Return True when path points to a temp proxy_cert_*.pem file."""
    if not path_str or not path_str.strip():
        return False
    candidate = Path(path_str.strip())
    if not (
        candidate.name.startswith("proxy_cert_")
        and candidate.name.lower().endswith(".pem")
    ):
        return False
    temp_roots = [
        env.get("TEMP"),
        env.get("TMP"),
        env.get("TMPDIR"),
        tempfile.gettempdir(),
    ]
    cand_norm = os.path.normcase(os.path.abspath(str(candidate)))
    for root in temp_roots:
        if root and root.strip():
            root_norm = os.path.normcase(os.path.abspath(root.strip()))
            if cand_norm.startswith(root_norm + os.sep) or cand_norm == root_norm:
                return True
    return False


def direct_network_env(base_env=None):
    """Return subprocess env with Antigravity loopback proxy and injected CA stripped."""
    env = dict(os.environ if base_env is None else base_env)
    if env.get("CLICKRA_KEEP_PROXY") == "1":
        return env

    has_loopback = any(
        _is_loopback_proxy(env.get(k))
        for k in ("HTTP_PROXY", "http_proxy", "HTTPS_PROXY", "https_proxy")
    )
    if not has_loopback:
        return env

    has_antigravity = bool((env.get("ANTIGRAVITY_LS_VERSION") or "").strip()) or any(
        _is_temp_proxy_cert(env.get(k), env)
        for k in ("GIT_SSL_CAINFO", "SSL_CERT_FILE")
    )
    if not has_antigravity:
        return env

    removed = False
    for key in _PROXY_KEYS:
        if _is_loopback_proxy(env.get(key)):
            env.pop(key, None)
            removed = True
    for key in _CA_KEYS:
        if _is_temp_proxy_cert(env.get(key), env):
            env.pop(key, None)
            removed = True
    if removed and not PROXY_STATE["noticed"]:
        print(
            "Bypassing Antigravity loopback proxy and injected CA for direct "
            "network subprocesses (set CLICKRA_KEEP_PROXY=1 to keep).",
            file=sys.stderr,
        )
        PROXY_STATE["noticed"] = True
    return env


def invoke(argv, *, capture=True, env=None, timeout=30):
    """Run a previously authorized git/gh command using an absolute executable."""
    _validate_argv(argv)
    if env is not None and not isinstance(env, dict):
        raise ValueError("invalid environment")
    effective_env = direct_network_env(env)
    # git and gh write UTF-8. Windows would otherwise decode it with the system code page and garble it.
    return subprocess.run([executable(argv[0]), *argv[1:]], text=True,
                          encoding="utf-8", errors="replace", capture_output=capture,
                          env=effective_env, timeout=timeout, check=False, shell=False)
