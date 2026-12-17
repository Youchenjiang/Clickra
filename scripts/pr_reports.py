"""Conservative, read-only PR report fetching for trusted provider URLs."""

from html.parser import HTMLParser
import re
from urllib.parse import urlsplit
from urllib.request import Request, urlopen

DEEPSOURCE_HOST = "app.deepsource.com"
ALLOWED_HOSTS = frozenset({DEEPSOURCE_HOST, "sonarcloud.io", "sourcery.ai"})
MAX_REPORT_BYTES = 1024 * 1024


class _PageText(HTMLParser):
    def __init__(self):
        super().__init__()
        self.parts = []
        self.skip = 0

    def handle_starttag(self, tag, attrs):
        if tag in ("script", "style"):
            self.skip += 1

    def handle_endtag(self, tag):
        if tag in ("script", "style") and self.skip:
            self.skip -= 1

    def handle_data(self, data):
        if not self.skip and data.strip():
            self.parts.append(data.strip())


def fetch_report(url, opener=urlopen):
    """Only fetch HTTPS from known providers; reject redirects to other hosts."""
    parts = urlsplit(url)
    if parts.scheme != "https" or parts.hostname not in ALLOWED_HOSTS or parts.username or parts.password:
        raise ValueError("unsupported report URL")
    request = Request(url, headers={"User-Agent": "Clickra-PR-Diagnostics/1.0", "Accept": "text/html"})
    with opener(request, timeout=15) as response:
        actual = urlsplit(response.geturl())
        if actual.scheme != "https" or actual.hostname not in ALLOWED_HOSTS:
            raise ValueError("report redirected outside trusted providers")
        content_type = response.headers.get("Content-Type", "")
        if "text/html" not in content_type.lower():
            raise ValueError("report is not HTML")
        raw = response.read(MAX_REPORT_BYTES + 1)
    if len(raw) > MAX_REPORT_BYTES:
        raise ValueError("report exceeds read limit")
    html = raw.decode("utf-8", errors="replace")
    parser = _PageText()
    parser.feed(html)
    text = " ".join(parser.parts)
    # DeepSource embeds its issue inventory in Nuxt SSR even when it is not
    # included in human-visible HTML or in GitHub review comments.
    issue_count = len(re.findall(r"allIssuesNodes:\[\{", html)) if parts.hostname == DEEPSOURCE_HOST else 0
    return {"text": re.sub(r"\s+", " ", text), "has_ssr_issues": issue_count > 0,
            "bytes": len(raw)}


def _node_to_issue(node):
    return {
        "rule": node.get("shortcode", ""),
        "severity": node.get("severity", ""),
        "category": node.get("category", ""),
        "path": node.get("path", ""),
        "line": node.get("beginLine"),
        "message": node.get("text", ""),
    }


def _append_unique_issues(collected, seen_keys, issues):
    for item in issues:
        key = (item["rule"], item["path"], item["line"], item["message"])
        if key not in seen_keys:
            seen_keys.add(key)
            collected.append(item)


def parse_deepsource_graphql_response(payload):
    """Parse a DeepSource checkAllIssues GraphQL JSON payload into structured issues."""
    all_issues = (payload.get("data") or {}).get("check", {}).get("allIssues") or {}
    total_count = all_issues.get("totalCount")
    page_info = all_issues.get("pageInfo") or {}
    issues = [_node_to_issue(edge["node"]) for edge in (all_issues.get("edges") or []) if (edge or {}).get("node")]
    return {
        "total_count": total_count,
        "has_next_page": bool(page_info.get("hasNextPage", False)),
        "issues": issues,
    }


def _validate_deepsource_url(url):
    parts = urlsplit(url)
    if parts.scheme != "https" or parts.hostname != DEEPSOURCE_HOST:
        raise ValueError("unsupported DeepSource URL")


def _import_sync_playwright():
    try:
        from playwright.sync_api import sync_playwright
        return sync_playwright
    except ImportError as exc:
        raise RuntimeError(
            "Playwright is not installed. Run: pip install -r scripts/requirements-tools.txt"
        ) from exc


def _launch_local_browser(playwright):
    last_error = None
    for channel in ("msedge", "chrome"):
        try:
            return playwright.chromium.launch(channel=channel, headless=True)
        except Exception as exc:
            last_error = exc
    raise RuntimeError(
        "No supported local browser (msedge/chrome) found for Playwright. "
        f"Install Microsoft Edge or Google Chrome. Last error: {last_error}"
    )


def _extract_ssr_issues_and_total(page):
    return page.evaluate("""() => {
        const found = [];
        const seen = new Set();
        let totalCount = null;
        function walk(val) {
            if (!val || typeof val !== 'object' || seen.has(val)) return;
            seen.add(val);
            if (Array.isArray(val)) {
                for (const item of val) walk(item);
                return;
            }
            if (typeof val.totalCount === 'number' && totalCount === null) {
                totalCount = val.totalCount;
            }
            if (typeof val.shortcode === 'string' && typeof val.beginLine === 'number' && typeof val.path === 'string') {
                found.push(val);
            }
            for (const v of Object.values(val)) walk(v);
        }
        walk(window.__NUXT__);
        return { nodes: found, totalCount };
    }""")


def _scroll_until_complete(page, collected, get_total_count, timeout_s, max_issues):
    import time

    deadline = time.monotonic() + timeout_s
    while time.monotonic() < deadline:
        total = get_total_count()
        if total is not None and (len(collected) >= total or len(collected) >= max_issues):
            return total
        page.evaluate("window.scrollTo(0, document.body.scrollHeight)")
        page.wait_for_timeout(800)
        if total is None and page.locator("text=No issues").count() > 0:
            return 0
    return get_total_count()


def fetch_deepsource_issues(url, timeout_s=30, max_issues=500):
    """Load a DeepSource run page in a real headless browser and collect all issues."""
    _validate_deepsource_url(url)
    sync_playwright = _import_sync_playwright()

    collected = []
    seen_keys = set()
    total_count = None

    def handle_response(response):
        nonlocal total_count
        if "graphql" not in response.url or "checkAllIssues" not in response.url:
            return
        try:
            parsed = parse_deepsource_graphql_response(response.json())
        except Exception:
            return
        if parsed["total_count"] is not None:
            total_count = parsed["total_count"]
        _append_unique_issues(collected, seen_keys, parsed["issues"])

    with sync_playwright() as p:
        browser = _launch_local_browser(p)
        try:
            page = browser.new_page()
            page.on("response", handle_response)
            page.goto(url, wait_until="networkidle", timeout=timeout_s * 1000)

            ssr = _extract_ssr_issues_and_total(page) or {}
            _append_unique_issues(collected, seen_keys, [_node_to_issue(n) for n in (ssr.get("nodes") or [])])
            if total_count is None and ssr.get("totalCount") is not None:
                total_count = ssr["totalCount"]
            if total_count is None or len(collected) < min(total_count, max_issues):
                total_count = _scroll_until_complete(
                    page, collected, lambda: total_count, timeout_s, max_issues
                )
        finally:
            browser.close()

    if total_count is None:
        raise RuntimeError("Timed out waiting for DeepSource checkAllIssues response.")
    if len(collected) < min(total_count, max_issues):
        raise RuntimeError(
            f"Incomplete DeepSource issue list: collected {len(collected)} of {total_count}."
        )
    return {"total_count": total_count, "issues": collected}
