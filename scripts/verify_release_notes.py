"""Verify a published GitHub Release's body and assets against expected sources."""

import argparse
import json
from pathlib import Path
import sys

from process_guard import direct_network_env, invoke


def compare_release_body_and_assets(actual_body, expected_body, actual_assets, expected_assets):
    """Compare published release body and asset names against expected values."""
    errors = []
    if actual_body.strip() != expected_body.strip():
        errors.append("Published GitHub Release body does not match expected release notes.")
    actual_set = sorted(actual_assets)
    expected_set = sorted(expected_assets)
    if actual_set != expected_set:
        errors.append(
            f"Published GitHub Release assets mismatch: actual={actual_set}, expected={expected_set}"
        )
    return {"passed": len(errors) == 0, "errors": errors}


def verify_published_release(tag, expected_body_file=None, expected_assets_dir=None, runner=invoke):
    """Fetch a published GitHub Release via gh and verify its body/assets."""
    res = runner(["gh", "release", "view", tag, "--json", "body,assets"], env=direct_network_env())
    if res.returncode != 0:
        raise RuntimeError(res.stderr.strip() or f"Failed to read release {tag}")
    data = json.loads(res.stdout)
    actual_body = data.get("body", "")
    actual_assets = [a.get("name", "") for a in (data.get("assets") or []) if a.get("name")]

    expected_body = Path(expected_body_file).read_text(encoding="utf-8") if expected_body_file else actual_body
    if expected_assets_dir:
        expected_assets = [p.name for p in Path(expected_assets_dir).iterdir() if p.is_file()]
    else:
        expected_assets = actual_assets

    result = compare_release_body_and_assets(actual_body, expected_body, actual_assets, expected_assets)
    result["tag"] = tag
    result["asset_count"] = len(actual_assets)
    result["assets"] = sorted(actual_assets)
    return result


def main(argv=None):
    parser = argparse.ArgumentParser(description="Verify published GitHub Release body and assets.")
    parser.add_argument("tag")
    parser.add_argument("--expected-body-file", default=None)
    parser.add_argument("--expected-assets-dir", default=None)
    parser.add_argument("--json", action="store_true")
    args = parser.parse_args(argv)
    result = verify_published_release(
        args.tag,
        expected_body_file=args.expected_body_file,
        expected_assets_dir=args.expected_assets_dir,
    )
    if args.json:
        print(json.dumps(result, indent=2, ensure_ascii=False))
    else:
        for err in result["errors"]:
            print(err, file=sys.stderr)
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
