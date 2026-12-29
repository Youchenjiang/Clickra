#!/usr/bin/env bash
# Fails when a Linux build needs a newer glibc than the systems Clickra supports.
# A binary takes the glibc of the machine that builds it, so a newer build image
# would otherwise make downloads that do not start on current distributions.
set -euo pipefail

SUPPORTED_GLIBC="2.39" # Ubuntu 24.04

if [[ "$#" -ne 1 || ! -d "$1" ]]; then
  echo "Usage: $0 <folder with the published files>" >&2
  exit 1
fi

CHECKED=0
FAILED=0
while IFS= read -r -d '' FILE; do
  if [[ "$(head -c 4 "$FILE" | od -An -tx1 | tr -d ' \n')" != "7f454c46" ]]; then
    continue
  fi
  CHECKED=$((CHECKED + 1))
  NEEDED="$(objdump -T "$FILE" | grep -oE 'GLIBC_[0-9]+(\.[0-9]+)+' | sed 's/^GLIBC_//' | sort -uV | tail -n 1 || true)"
  if [[ -n "$NEEDED" && "$(printf '%s\n%s\n' "$NEEDED" "$SUPPORTED_GLIBC" | sort -V | tail -n 1)" != "$SUPPORTED_GLIBC" ]]; then
    echo "ERROR: $(basename "$FILE") needs glibc $NEEDED, but Clickra supports systems from glibc $SUPPORTED_GLIBC. Build it on ubuntu-24.04." >&2
    FAILED=1
  fi
done < <(find "$1" -type f -print0)

if [[ "$CHECKED" -eq 0 ]]; then
  echo "ERROR: No Linux binaries found in $1" >&2
  exit 1
fi
if [[ "$FAILED" -ne 0 ]]; then
  exit 1
fi
echo "All $CHECKED binaries run on glibc $SUPPORTED_GLIBC or newer."
