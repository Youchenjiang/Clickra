"""Read/GraphQL GitHub HTTPS fallback when gh CLI fails on proxy x509 roots.

Uses Python's urllib.request, which honors SSL_CERT_FILE and https_proxy with
full TLS certificate verification enabled. Never disables TLS verification.
"""
import json
import os
import re
import subprocess
from urllib.error import HTTPError
from urllib.parse import quote, urlencode
from urllib.request import Request, urlopen

from process_guard import executable

API_BASE = "https://api.github.com"
REPO_RE = re.compile(r"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")
TLS_MARKERS = (
    "x509: certificate signed by unknown authority",
    "tls: failed to verify certificate",
)
SUPPORTED_PR_VIEW_FIELDS = {
    "number", "title", "state", "isDraft", "baseRefName", "headRefName",
    "headRefOid", "mergeable", "reviewDecision", "statusCheckRollup",
    "files", "url", "body", "assignees", "labels", "milestone",
}
_MERGEABLE_MAP = {
    "MERGEABLE": "MERGEABLE",
    "CONFLICTING": "CONFLICTING",
    "UNKNOWN": "UNKNOWN",
}


def is_gh_tls_error(argv, message):
    """Return True only when a gh invocation failed due to x509 trust errors."""
    if not argv or os.path.basename(argv[0]).lower() not in ("gh", "gh.exe"):
        return False
    lower = (message or "").lower()
    return any(marker in lower for marker in TLS_MARKERS)


def _github_token():
    for name in ("GH_TOKEN", "GITHUB_TOKEN"):
        value = (os.environ.get(name) or "").strip()
        if value:
            return value
    try:
        proc = subprocess.run(
            [executable("gh"), "auth", "token"],
            capture_output=True, text=True, check=False, shell=False, timeout=10,
        )
        if proc.returncode == 0 and proc.stdout.strip():
            return proc.stdout.strip()
    except (OSError, ValueError):
        pass
    return None


def _request_text(url, method="GET", payload=None, accept="application/vnd.github+json",
                  opener=urlopen, token=None):
    if not url.startswith(f"{API_BASE}/"):
        raise ValueError("refusing non-GitHub API URL")
    headers = {
        "User-Agent": "Clickra-PR-Tool/1.0",
        "Accept": accept,
    }
    if token:
        headers["Authorization"] = f"Bearer {token}"
    data = None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(payload).encode("utf-8")
    req = Request(url, data=data, headers=headers, method=method)
    try:
        with opener(req, timeout=30) as resp:
            return resp.read().decode("utf-8", errors="replace")
    except HTTPError as exc:
        body = ""
        try:
            body = exc.read(400).decode("utf-8", errors="replace")
        except OSError:
            pass
        raise RuntimeError(f"GitHub API {method} {url} failed ({exc.code}): {body.strip()}") from exc


def _parse_graphql_args(argv):
    query = ""
    variables = {}
    i = 3
    while i < len(argv):
        flag = argv[i]
        if flag in ("-f", "-F") and i + 1 < len(argv):
            raw = argv[i + 1]
            if "=" not in raw:
                raise ValueError(f"invalid GraphQL parameter: {raw}")
            key, val = raw.split("=", 1)
            if key == "query":
                query = val
            elif flag == "-F":
                if val.lstrip("-").isdecimal():
                    variables[key] = int(val)
                elif val in ("true", "false"):
                    variables[key] = (val == "true")
                elif val == "null":
                    variables[key] = None
                else:
                    variables[key] = val
            else:
                variables[key] = val
            i += 2
        else:
            i += 1
    if not query:
        raise ValueError("GraphQL query missing")
    return query, variables


def _flag_value(argv, *names):
    for i, item in enumerate(argv):
        if item in names and i + 1 < len(argv):
            return argv[i + 1]
    return None


def _pr_view_via_graphql(repo, number, fields_csv, opener, token):
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    requested = [f.strip() for f in (fields_csv or "").split(",") if f.strip()]
    unknown = set(requested) - SUPPORTED_PR_VIEW_FIELDS
    if unknown:
        raise ValueError(f"unsupported pr view fields for HTTPS fallback: {sorted(unknown)}")
    owner, name = repo.split("/", 1)
    query = (
        "query($owner:String!,$name:String!,$number:Int!){"
        "repository(owner:$owner,name:$name){pullRequest(number:$number){"
        "number title state isDraft baseRefName headRefName headRefOid "
        "mergeable reviewDecision url body "
        "assignees(first:20){nodes{login}} "
        "labels(first:50){nodes{name}} "
        "milestone{title} "
        "files(first:100){nodes{path}} "
        "commits(last:1){nodes{commit{statusCheckRollup{contexts(first:100){nodes{"
        "__typename "
        "... on CheckRun{name status conclusion detailsUrl} "
        "... on StatusContext{context state targetUrl}"
        "}}}}}}}}}"
    )
    raw = _request_text(
        f"{API_BASE}/graphql",
        method="POST",
        payload={"query": query, "variables": {"owner": owner, "name": name, "number": int(number)}},
        opener=opener,
        token=token,
    )
    data = json.loads(raw)
    if data.get("errors"):
        raise RuntimeError(f"GitHub GraphQL query failed: {data['errors']}")
    pr = ((data.get("data") or {}).get("repository") or {}).get("pullRequest")
    if not isinstance(pr, dict):
        raise RuntimeError(f"PR #{number} not found in {repo}")

    rollup_nodes = []
    commit_nodes = (pr.get("commits") or {}).get("nodes") or []
    if commit_nodes:
        rollup = ((commit_nodes[-1].get("commit") or {}).get("statusCheckRollup") or {})
        rollup_nodes = (rollup.get("contexts") or {}).get("nodes") or []

    full = {
        "number": pr.get("number"),
        "title": pr.get("title"),
        "state": pr.get("state"),
        "isDraft": pr.get("isDraft"),
        "baseRefName": pr.get("baseRefName"),
        "headRefName": pr.get("headRefName"),
        "headRefOid": pr.get("headRefOid"),
        "mergeable": _MERGEABLE_MAP.get(pr.get("mergeable"), pr.get("mergeable")),
        "reviewDecision": pr.get("reviewDecision"),
        "statusCheckRollup": rollup_nodes,
        "files": (pr.get("files") or {}).get("nodes") or [],
        "url": pr.get("url"),
        "body": pr.get("body"),
        "assignees": (pr.get("assignees") or {}).get("nodes") or [],
        "labels": (pr.get("labels") or {}).get("nodes") or [],
        "milestone": pr.get("milestone"),
    }
    if not requested:
        return json.dumps(full)
    return json.dumps({k: full[k] for k in requested})


def _pr_list_via_rest(repo, head, state, fields_csv, jq_expr, opener, token):
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    owner = repo.split("/", 1)[0]
    params = urlencode({"state": state or "open", "head": f"{owner}:{head}"})
    raw = _request_text(f"{API_BASE}/repos/{repo}/pulls?{params}", opener=opener, token=token)
    items = json.loads(raw)
    if jq_expr == ".[0].number":
        if not items:
            return ""
        return str(items[0].get("number") or "")
    requested = [f.strip() for f in (fields_csv or "").split(",") if f.strip()]
    if not requested:
        return raw
    projected = []
    for pr in items:
        full = {
            "number": pr.get("number"),
            "state": (pr.get("state") or "").upper(),
            "headRefName": (pr.get("head") or {}).get("ref"),
            "headRefOid": (pr.get("head") or {}).get("sha"),
        }
        projected.append({k: full.get(k) for k in requested})
    return json.dumps(projected)


def _run_failed_log_via_rest(repo, run_id, opener, token):
    if not REPO_RE.fullmatch(repo) or not str(run_id).isdecimal():
        raise ValueError("invalid repository or run id")
    jobs_raw = _request_text(
        f"{API_BASE}/repos/{repo}/actions/runs/{run_id}/jobs?per_page=100",
        opener=opener,
        token=token,
    )
    jobs = json.loads(jobs_raw).get("jobs") or []
    failed_jobs = [j for j in jobs if j.get("conclusion") in ("failure", "timed_out", "action_required")]
    chunks = []
    for job in failed_jobs[:5]:
        job_id = job.get("id")
        if not job_id:
            continue
        try:
            log = _request_text(
                f"{API_BASE}/repos/{repo}/actions/jobs/{job_id}/logs",
                accept="application/vnd.github+json",
                opener=opener,
                token=token,
            )
            chunks.append(f"=== {job.get('name', job_id)} ===\n{log[-4000:]}")
        except RuntimeError as exc:
            chunks.append(f"=== {job.get('name', job_id)} ===\n({exc})")
    return "\n".join(chunks)


def gh_https_fallback(argv, opener=urlopen, token=None):
    """Execute supported read/GraphQL gh commands directly via GitHub HTTPS API."""
    if not argv or os.path.basename(argv[0]).lower() not in ("gh", "gh.exe"):
        raise ValueError("fallback only supports gh commands")
    tok = token if token is not None else _github_token()

    if len(argv) >= 3 and argv[1:3] == ["api", "graphql"]:
        query, variables = _parse_graphql_args(argv)
        return _request_text(
            f"{API_BASE}/graphql",
            method="POST",
            payload={"query": query, "variables": variables},
            opener=opener,
            token=tok,
        )

    if len(argv) >= 3 and argv[1] == "api":
        path = argv[2].lstrip("/")
        return _request_text(f"{API_BASE}/{path}", opener=opener, token=tok)

    if len(argv) >= 4 and argv[1:3] == ["pr", "view"]:
        number = argv[3]
        repo = _flag_value(argv, "--repo", "-R")
        fields = _flag_value(argv, "--json")
        return _pr_view_via_graphql(repo, number, fields, opener, tok)

    if len(argv) >= 3 and argv[1:3] == ["pr", "list"]:
        repo = _flag_value(argv, "--repo", "-R")
        head = _flag_value(argv, "--head")
        state = _flag_value(argv, "--state") or "open"
        fields = _flag_value(argv, "--json")
        jq_expr = _flag_value(argv, "--jq")
        return _pr_list_via_rest(repo, head, state, fields, jq_expr, opener, tok)

    if len(argv) >= 4 and argv[1:3] == ["run", "view"] and "--log-failed" in argv:
        run_id = argv[3]
        repo = _flag_value(argv, "--repo", "-R")
        return _run_failed_log_via_rest(repo, run_id, opener, tok)

    raise RuntimeError(f"gh TLS fallback does not support command: {' '.join(argv[:4])}")


def create_pr_via_rest(repo, *, title, body, head, base="main", label=None,
                       milestone_number=None, assignee=None, opener=urlopen, token=None):
    """Create a GitHub PR via REST API when gh pr create hits proxy x509 errors."""
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    tok = token if token is not None else _github_token()
    payload = {"title": title, "body": body, "head": head, "base": base}
    created = json.loads(_request_text(
        f"{API_BASE}/repos/{repo}/pulls",
        method="POST",
        payload=payload,
        opener=opener,
        token=tok,
    ))
    number = created.get("number")
    html_url = created.get("html_url") or ""
    if not number or not html_url:
        raise RuntimeError("PR create via REST returned no PR number")
    issue_patch = {}
    if label:
        issue_patch["labels"] = [label]
    if milestone_number is not None:
        issue_patch["milestone"] = milestone_number
    if assignee:
        issue_patch["assignees"] = [assignee]
    if issue_patch:
        _request_text(
            f"{API_BASE}/repos/{repo}/issues/{number}",
            method="PATCH",
            payload=issue_patch,
            opener=opener,
            token=tok,
        )
    return html_url
