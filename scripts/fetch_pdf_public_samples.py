#!/usr/bin/env python3
"""Download and SHA-256-verify the 6 public-domain / CC-licensed PDF benchmark samples.

Samples are stored in tmp/pdf-public-samples/ (git-ignored) for local measurement only.
"""
import argparse
import hashlib
import os
import sys
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from process_guard import direct_network_env

CC_BY_4 = "CC BY 4.0"
CC_BY_SA_4 = "CC BY-SA 4.0"

PUBLIC_SAMPLES = [
    {
        "file": "real_01_presentation.pdf",
        "category": "簡報匯出 (Presentation export)",
        "license": CC_BY_SA_4,
        "source": "https://commons.wikimedia.org/wiki/File:Template-RDA-teaching-slides-2024-11-15.pptx.pdf",
        "url": "https://upload.wikimedia.org/wikipedia/commons/4/46/Template-RDA-teaching-slides-2024-11-15.pptx.pdf",
        "sha256": "14d8af73111fefc742d476910f9910d8992a4c1d1082493818b6199be6dffa8e",
    },
    {
        "file": "real_02_word_report.pdf",
        "category": "含照片報告 (Report with photos)",
        "license": CC_BY_4,
        "source": "https://commons.wikimedia.org/wiki/File:Wiki_In_Africa_Annual_Report_2020_(Grant_Report).pdf",
        "url": "https://upload.wikimedia.org/wikipedia/commons/2/26/Wiki_In_Africa_Annual_Report_2020_%28Grant_Report%29.pdf",
        "sha256": "32d15d239d9a107ec806fcf6f65834ab7a751ac343af4105464662bab02df8be",
    },
    {
        "file": "real_03_scanned.pdf",
        "category": "掃描文件 (Scanned document)",
        "license": CC_BY_SA_4,
        "source": "https://commons.wikimedia.org/wiki/File:Scanned_Documents_Saylah.pdf",
        "url": "https://upload.wikimedia.org/wikipedia/commons/a/a5/Scanned_Documents_Saylah.pdf",
        "sha256": "ecf1dd44cfb79394c62749853370ef56d7597ecaf01908b3a859cd06ba30305e",
    },
    {
        "file": "real_04_screenshots.pdf",
        "category": "含真實反鋸齒螢幕截圖 (Screenshots guide)",
        "license": CC_BY_SA_4,
        "source": "https://commons.wikimedia.org/wiki/File:Art%2BFeminism_Virtual_Meeting_Guide_(2020).pdf",
        "url": "https://upload.wikimedia.org/wikipedia/commons/0/04/Art%2BFeminism_Virtual_Meeting_Guide_%282020%29.pdf",
        "sha256": "bdcc16c800ac114ffc67dd1d3159b89044ec3f031761789e4fa72c8f552d7e51",
    },
    {
        "file": "real_05_paper_arxiv.pdf",
        "category": "含向量圖與圖片的論文 (arXiv paper)",
        "license": CC_BY_4,
        "source": "https://arxiv.org/abs/2608.12262v1",
        "url": "https://arxiv.org/pdf/2608.12262v1.pdf",
        "sha256": "0027c6fbe1ef1d9aee39c168b7d963cce39b577f3c46f2955b057fe4abf2cfc9",
    },
    {
        "file": "real_06_design_poster.pdf",
        "category": "設計海報 (Design poster, vector)",
        "license": CC_BY_4,
        "source": "https://commons.wikimedia.org/wiki/File:Wikimania_2019_-_Poster_on_Wikimedia_projects_for_indigenous_languages_by_Subhashish_Panigrahi,_O_Foundation.pdf",
        "url": "https://upload.wikimedia.org/wikipedia/commons/d/d3/Wikimania_2019_-_Poster_on_Wikimedia_projects_for_indigenous_languages_by_Subhashish_Panigrahi%2C_O_Foundation.pdf",
        "sha256": "ffc0835941417fde0d8f5f5480e145edbeaee2c0f4dc0328af4f78c28c9bef25",
    },
]


def _apply_direct_env() -> None:
    env = direct_network_env()
    for key in [k for k in os.environ if k not in env]:
        os.environ.pop(key, None)
    os.environ.update(env)


def fetch_all(out_dir: Path) -> None:
    _apply_direct_env()
    out_dir.mkdir(parents=True, exist_ok=True)
    for item in PUBLIC_SAMPLES:
        dest = out_dir / item["file"]
        if dest.is_file() and hashlib.sha256(dest.read_bytes()).hexdigest() == item["sha256"]:
            print(f"[OK cached] {item['file']} ({dest.stat().st_size:,} B)")
            continue
        if not item["url"].startswith("https://"):
            raise ValueError(f"Unsupported scheme in sample URL: {item['url']}")
        req = urllib.request.Request(
            item["url"],
            headers={"User-Agent": "ClickraBench/1.0 (https://github.com/Youchenjiang/Clickra)"},
        )
        # Hardcoded HTTPS URLs from PUBLIC_SAMPLES verified against pinned SHA-256 below.
        with urllib.request.urlopen(req, timeout=60) as resp:  # skipcq: BAN-B310
            data = resp.read()
        actual = hashlib.sha256(data).hexdigest()
        if actual != item["sha256"]:
            raise RuntimeError(f"SHA-256 mismatch for {item['file']}: expected {item['sha256']}, got {actual}")
        dest.write_bytes(data)
        print(f"[Downloaded] {item['file']} ({len(data):,} B) | {item['license']}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dir", default="tmp/pdf-public-samples", help="Output directory")
    args = parser.parse_args()
    fetch_all(Path(args.dir))
    return 0


if __name__ == "__main__":
    sys.exit(main())
