#!/usr/bin/env python3
"""Compare 7-sample PDF compression benchmark reports across Windows, Linux, and macOS."""
import argparse
import re
import sys
from pathlib import Path

SAMPLE_RE = re.compile(r"^\[(?P<name>[^\]]+)\]")
LEVEL_RE = re.compile(
    r"^\s*(?P<level>small|balanced|high)\s*:\s*[\d,]+\s*B\s*\(\s*(?P<shrink>-?\d+\.\d+)%\),\s*"
    r"ImgPSNR=(?P<psnr>[^,]+),\s*ImgSSIM=(?P<ssim>\S+)"
)


def parse_report(path: Path) -> dict[tuple[str, str], tuple[float, str, str]]:
    results: dict[tuple[str, str], tuple[float, str, str]] = {}
    current_sample: str | None = None
    for raw_line in path.read_text(encoding="utf-8").splitlines():
        m_sample = SAMPLE_RE.match(raw_line.strip())
        if m_sample:
            current_sample = m_sample.group("name")
            continue
        if current_sample is None:
            continue
        m_lvl = LEVEL_RE.match(raw_line)
        if m_lvl:
            key = (current_sample, m_lvl.group("level"))
            results[key] = (
                float(m_lvl.group("shrink")),
                m_lvl.group("psnr"),
                m_lvl.group("ssim"),
            )
    return results


def main() -> int:
    parser = argparse.ArgumentParser(description="Verify cross-platform PDF benchmark parity.")
    parser.add_argument("--win", required=True, help="Path to Windows baseline_report.txt")
    parser.add_argument("--linux", required=True, help="Path to Linux baseline_report.txt")
    parser.add_argument("--macos", required=True, help="Path to macOS baseline_report.txt")
    parser.add_argument("--max-gap-pp", type=float, default=5.0, help="Max allowed shrink%% gap in percentage points")
    args = parser.parse_args()

    win = parse_report(Path(args.win))
    linux = parse_report(Path(args.linux))
    macos = parse_report(Path(args.macos))

    all_keys = sorted(set(win) | set(linux) | set(macos), key=lambda k: (k[0], ["small", "balanced", "high"].index(k[1])))
    if not all_keys:
        print("ERROR: No benchmark rows parsed.", file=sys.stderr)
        return 1

    print(f"{'Sample':<26} {'Level':<9} {'WIN':>22} {'LINUX':>22} {'MACOS':>22} {'Gap(pp)':>8}")
    print("-" * 114)

    failures: list[str] = []
    for sample, level in all_keys:
        w = win.get((sample, level))
        l = linux.get((sample, level))
        m = macos.get((sample, level))
        if w is None or l is None or m is None:
            failures.append(f"Missing entry for {sample} [{level}]")
            continue
        gap = max(w[0], l[0], m[0]) - min(w[0], l[0], m[0])
        w_str = f"{w[0]:6.2f}% {w[1]}/{w[2]}"
        l_str = f"{l[0]:6.2f}% {l[1]}/{l[2]}"
        m_str = f"{m[0]:6.2f}% {m[1]}/{m[2]}"
        print(f"{sample:<26} {level:<9} {w_str:>22} {l_str:>22} {m_str:>22} {gap:8.2f}")
        if gap > args.max_gap_pp:
            failures.append(f"{sample} [{level}] shrink gap {gap:.2f} pp > {args.max_gap_pp:.2f} pp")

    if failures:
        print("\nPARITY GATE FAILED:", file=sys.stderr)
        for msg in failures:
            print(f"  - {msg}", file=sys.stderr)
        return 1

    print(f"\nALL {len(all_keys)} CROSS-PLATFORM BENCHMARK CHECKS PASSED (max gap <= {args.max_gap_pp:.2f} pp)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
