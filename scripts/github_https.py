"""Read/GraphQL/PR-create GitHub HTTPS fallback when gh CLI fails on proxy x509 roots.

Uses Python's urllib.request, which honors SSL_CERT_FILE and https_proxy with
full TLS certificate verification enabled. Never disables TLS verification.
"""
import io
import json
import os
import re
import subprocess
import zipfile
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import Request, urlopen

from process_guard import direct_network_env, executable

API_BASE = "https://api.github.com"
GITHUB_ACCEPT = "application/vnd.github+json"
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
        # nosemgrep: python.lang.security.audit.dangerous-subprocess-use-audit
        proc = subprocess.run(
            [executable("gh"), "auth", "token"],
            capture_output=True, text=True, encoding="utf-8", errors="replace",
            check=False, shell=False, timeout=10,
            env=direct_network_env(),
        )
        if proc.returncode == 0 and proc.stdout.strip():
            return proc.stdout.strip()
    except (OSError, ValueError):
        pass
    return None


def _request_bytes(url, method="GET", payload=None, accept=GITHUB_ACCEPT,
                   opener=urlopen, token=None):
    if not url.startswith(f"{API_BASE}/"):
        raise ValueError("refusing non-GitHub API URL")
    headers = {"User-Agent": "Clickra-PR-Tool/1.0", "Accept": accept}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    data = None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(payload).encode("utf-8")
    req = Request(url, data=data, headers=headers, method=method)
    try:
        with opener(req, timeout=30) as resp:
            content_type = (resp.headers.get("Content-Type") or "").lower() if resp.headers else ""
            return resp.read(), content_type
    except HTTPError as exc:
        body = ""
        try:
            body = exc.read(400).decode("utf-8", errors="replace")
        except OSError:
            pass
        raise RuntimeError(f"GitHub API {method} {url} failed ({exc.code}): {body.strip()}") from exc


def _request_text(url, method="GET", payload=None, accept=GITHUB_ACCEPT,
                  opener=urlopen, token=None):
    raw, _ = _request_bytes(url, method=method, payload=payload, accept=accept, opener=opener, token=token)
    return raw.decode("utf-8", errors="replace")


def _coerce_graphql_var(flag, raw_value):
    if flag != "-F":
        return raw_value
    if raw_value.lstrip("-").isdecimal():
        return int(raw_value)
    if raw_value in ("true", "false"):
        return raw_value == "true"
    if raw_value == "null":
        return None
    return raw_value


def _parse_graphql_args(argv):
    query = ""
    variables = {}
    i = 3
    while i + 1 < len(argv):
        flag = argv[i]
        if flag not in ("-f", "-F"):
            i += 1
            continue
        raw = argv[i + 1]
        if "=" not in raw:
            raise ValueError(f"invalid GraphQL parameter: {raw}")
        key, val = raw.split("=", 1)
        if key == "query":
            query = val
        else:
            variables[key] = _coerce_graphql_var(flag, val)
        i += 2
    if not query:
        raise ValueError("GraphQL query missing")
    return query, variables


def _flag_value(argv, *names):
    for i, item in enumerate(argv):
        if item in names and i + 1 < len(argv):
            return argv[i + 1]
    return None


def _git_repo_and_branch():
    # nosemgrep: python.lang.security.audit.dangerous-subprocess-use-audit
    url_proc = subprocess.run(
        [executable("git"), "remote", "get-url", "origin"],
        capture_output=True, text=True, encoding="utf-8", errors="replace",
        check=False, shell=False, timeout=10,
    )
    match = re.search(r"github\.com[:/]([^/]+)/([^/]+?)(?:\.git)?$", (url_proc.stdout or "").strip())
    if not match:
        raise ValueError("origin is not a recognizable GitHub repository")
    # nosemgrep: python.lang.security.audit.dangerous-subprocess-use-audit
    br_proc = subprocess.run(
        [executable("git"), "branch", "--show-current"],
        capture_output=True, text=True, encoding="utf-8", errors="replace",
        check=False, shell=False, timeout=10,
    )
    return f"{match.group(1)}/{match.group(2)}", (br_proc.stdout or "").strip()


def _resolve_pr_target(repo, number_arg, opener, token):
    if repo and number_arg and str(number_arg).isdecimal():
        return repo, int(number_arg)
    git_repo, branch = _git_repo_and_branch()
    target_repo = repo or git_repo
    if number_arg and str(number_arg).isdecimal():
        return target_repo, int(number_arg)
    found = _pr_list_via_rest(target_repo, branch, "open", "number", ".[0].number", opener, token)
    if not found or not found.isdecimal():
        raise RuntimeError(f"no open PR found for branch {branch} in {target_repo}")
    return target_repo, int(found)


def _fetch_pr_view_page(repo, number, files_after, checks_after, opener, token):
    owner, name = repo.split("/", 1)
    query = (
        "query($owner:String!,$name:String!,$number:Int!,$filesAfter:String,$checksAfter:String){"
        "repository(owner:$owner,name:$name){pullRequest(number:$number){"
        "number title state isDraft baseRefName headRefName headRefOid "
        "mergeable reviewDecision url body "
        "assignees(first:20){nodes{login}} "
        "labels(first:50){nodes{name}} "
        "milestone{title} "
        "files(first:100,after:$filesAfter){pageInfo{hasNextPage endCursor} nodes{path}} "
        "commits(last:1){nodes{commit{statusCheckRollup{contexts(first:100,after:$checksAfter){"
        "pageInfo{hasNextPage endCursor} "
        "nodes{__typename "
        "... on CheckRun{name status conclusion detailsUrl} "
        "... on StatusContext{context state targetUrl}"
        "}}}}}}}}}"
    )
    variables = {
        "owner": owner, "name": name, "number": int(number),
        "filesAfter": files_after, "checksAfter": checks_after,
    }
    raw = _request_text(
        f"{API_BASE}/graphql",
        method="POST",
        payload={"query": query, "variables": variables},
        opener=opener,
        token=token,
    )
    data = json.loads(raw)
    if data.get("errors"):
        raise RuntimeError(f"GitHub GraphQL query failed: {data['errors']}")
    pr = ((data.get("data") or {}).get("repository") or {}).get("pullRequest")
    if not isinstance(pr, dict):
        raise RuntimeError(f"PR #{number} not found in {repo}")
    return pr


def _extract_rollup_contexts(pr):
    commit_nodes = (pr.get("commits") or {}).get("nodes") or []
    if not commit_nodes:
        return [], False, None
    rollup = ((commit_nodes[-1].get("commit") or {}).get("statusCheckRollup") or {})
    contexts = rollup.get("contexts") or {}
    info = contexts.get("pageInfo") or {}
    return contexts.get("nodes") or [], bool(info.get("hasNextPage")), info.get("endCursor")


def _next_page_cursor(conn):
    info = conn.get("pageInfo") or {}
    return info.get("endCursor") if info.get("hasNextPage") else None


def _collect_pr_view_pages(repo, pr_num, first_pr, opener, token):
    files_conn = first_pr.get("files") or {}
    all_files = list(files_conn.get("nodes") or [])
    files_after = _next_page_cursor(files_conn)

    all_checks, has_more_checks, checks_after = _extract_rollup_contexts(first_pr)
    if not has_more_checks:
        checks_after = None

    while files_after or checks_after:
        next_pr = _fetch_pr_view_page(repo, pr_num, files_after, checks_after, opener, token)
        if files_after:
            fc = next_pr.get("files") or {}
            all_files.extend(fc.get("nodes") or [])
            files_after = _next_page_cursor(fc)
        if checks_after:
            more_checks, has_more, next_cursor = _extract_rollup_contexts(next_pr)
            all_checks.extend(more_checks)
            checks_after = next_cursor if has_more else None
    return all_files, all_checks


def _pr_view_via_graphql(repo, number, fields_csv, opener, token):
    repo, pr_num = _resolve_pr_target(repo, number, opener, token)
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    requested = [f.strip() for f in (fields_csv or "").split(",") if f.strip()]
    unknown = set(requested) - SUPPORTED_PR_VIEW_FIELDS
    if unknown:
        raise ValueError(f"unsupported pr view fields for HTTPS fallback: {sorted(unknown)}")

    pr = _fetch_pr_view_page(repo, pr_num, None, None, opener, token)
    all_files, all_checks = _collect_pr_view_pages(repo, pr_num, pr, opener, token)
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
        "statusCheckRollup": all_checks,
        "files": all_files,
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
        return str(items[0].get("number") or "") if items else ""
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


def _decode_job_log(raw, ctype):
    if "zip" in ctype or raw.startswith(b"PK"):
        with zipfile.ZipFile(io.BytesIO(raw)) as archive:
            parts = [
                archive.read(name).decode("utf-8", errors="replace")
                for name in archive.namelist()
                if not name.endswith("/")
            ]
        return "\n".join(parts)
    return raw.decode("utf-8", errors="replace")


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
            raw, ctype = _request_bytes(
                f"{API_BASE}/repos/{repo}/actions/jobs/{job_id}/logs",
                accept=GITHUB_ACCEPT,
                opener=opener,
                token=token,
            )
            text = _decode_job_log(raw, ctype)
            chunks.append(f"=== {job.get('name', job_id)} ===\n{text[-4000:]}")
        except (RuntimeError, zipfile.BadZipFile) as exc:
            chunks.append(f"=== {job.get('name', job_id)} ===\n({exc})")
    return "\n".join(chunks)


def _dispatch_pr_command(argv, opener, tok):
    if argv[1:3] == ["pr", "view"]:
        number_arg = argv[3] if len(argv) >= 4 and not argv[3].startswith("-") else None
        return _pr_view_via_graphql(
            _flag_value(argv, "--repo", "-R"), number_arg, _flag_value(argv, "--json"), opener, tok,
        )
    if argv[1:3] == ["pr", "list"]:
        return _pr_list_via_rest(
            _flag_value(argv, "--repo", "-R"), _flag_value(argv, "--head"),
            _flag_value(argv, "--state") or "open", _flag_value(argv, "--json"),
            _flag_value(argv, "--jq"), opener, tok,
        )
    return None


def gh_https_fallback(argv, opener=urlopen, token=None):
    """Execute supported read/GraphQL gh commands directly via GitHub HTTPS API."""
    if not argv or os.path.basename(argv[0]).lower() not in ("gh", "gh.exe"):
        raise ValueError("fallback only supports gh commands")
    tok = token if token is not None else _github_token()

    if argv[1:3] == ["api", "graphql"]:
        query, variables = _parse_graphql_args(argv)
        return _request_text(
            f"{API_BASE}/graphql", method="POST",
            payload={"query": query, "variables": variables}, opener=opener, token=tok,
        )
    if len(argv) >= 3 and argv[1] == "api":
        return _request_text(f"{API_BASE}/{argv[2].lstrip('/')}", opener=opener, token=tok)
    pr_result = _dispatch_pr_command(argv, opener, tok)
    if pr_result is not None:
        return pr_result
    if len(argv) >= 4 and argv[1:3] == ["run", "view"] and "--log-failed" in argv:
        return _run_failed_log_via_rest(_flag_value(argv, "--repo", "-R"), argv[3], opener, tok)

    raise RuntimeError(f"gh TLS fallback does not support command: {' '.join(argv[:4])}")


def create_pr_via_rest(repo, *, title, body, head, base="main", label=None,
                       milestone_number=None, assignee=None, draft=False,
                       opener=urlopen, token=None):
    """Create a GitHub PR via REST API when gh pr create hits proxy x509 errors."""
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    tok = token if token is not None else _github_token()
    payload = {"title": title, "body": body, "head": head, "base": base}
    if draft:
        payload["draft"] = True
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
        try:
            _request_text(
                f"{API_BASE}/repos/{repo}/issues/{number}",
                method="PATCH",
                payload=issue_patch,
                opener=opener,
                token=tok,
            )
        except (OSError, RuntimeError, ValueError) as exc:
            raise RuntimeError(
                f"PR #{number} ({html_url}) created, but metadata update failed: {exc}; reconcile before retry"
            ) from exc
    return html_url


def list_milestones_via_rest(repo, *, opener=urlopen, token=None):
    """List all GitHub milestones (open and closed) via REST API."""
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    tok = token if token is not None else _github_token()
    items = []
    page = 1
    while True:
        batch = json.loads(_request_text(
            f"{API_BASE}/repos/{repo}/milestones?state=all&per_page=100&page={page}",
            opener=opener,
            token=tok,
        ))
        if not isinstance(batch, list):
            raise RuntimeError("repository milestones returned invalid data")
        items.extend(batch)
        if len(batch) < 100:
            return items
        page += 1


def create_milestone_via_rest(repo, *, title, state="open", description="",
                              opener=urlopen, token=None):
    """Create a GitHub milestone via REST API."""
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    if state not in ("open", "closed"):
        raise ValueError(f"invalid milestone state: {state}")
    tok = token if token is not None else _github_token()
    payload = {"title": title, "state": state}
    if description:
        payload["description"] = description
    return json.loads(_request_text(
        f"{API_BASE}/repos/{repo}/milestones",
        method="POST",
        payload=payload,
        opener=opener,
        token=tok,
    ))


def get_pr_via_rest(repo, pr_number, *, opener=urlopen, token=None):
    """Fetch a single pull request via REST API."""
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    tok = token if token is not None else _github_token()
    return json.loads(_request_text(
        f"{API_BASE}/repos/{repo}/pulls/{int(pr_number)}",
        opener=opener,
        token=tok,
    ))


def assign_pr_milestone_via_rest(repo, pr_number, milestone_number, *,
                                 opener=urlopen, token=None):
    """Patch ONLY the milestone field of a PR/issue via REST API."""
    if not REPO_RE.fullmatch(repo):
        raise ValueError(f"invalid repository: {repo}")
    tok = token if token is not None else _github_token()
    return json.loads(_request_text(
        f"{API_BASE}/repos/{repo}/issues/{int(pr_number)}",
        method="PATCH",
        payload={"milestone": int(milestone_number)},
        opener=opener,
        token=tok,
    ))
