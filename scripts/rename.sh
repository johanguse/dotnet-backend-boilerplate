#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 || $# -gt 2 ]]; then
  echo "Usage: $0 <PascalCaseName> [lowercase-slug]" >&2
  echo "Example: $0 Acme acme" >&2
  exit 1
fi

NEW_NAME="$1"
NEW_SLUG="${2:-$(printf '%s' "$NEW_NAME" | tr '[:upper:]' '[:lower:]')}"

if [[ ! "$NEW_NAME" =~ ^[A-Z][A-Za-z0-9]*$ ]]; then
  echo "Error: Name must be PascalCase alphanumeric (e.g. Acme, MyApp)." >&2
  exit 1
fi

if [[ ! "$NEW_SLUG" =~ ^[a-z][a-z0-9-]*$ ]]; then
  echo "Error: Slug must be lowercase alphanumeric/hyphens (e.g. acme, my-app)." >&2
  exit 1
fi

if [[ "$NEW_NAME" == "Boilerplate" ]]; then
  echo "Error: New name must differ from Boilerplate." >&2
  exit 1
fi

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

python3 - "$ROOT" "$NEW_NAME" "$NEW_SLUG" <<'PY'
import os
import pathlib
import sys

root = pathlib.Path(sys.argv[1])
new_name = sys.argv[2]
new_slug = sys.argv[3]

skip_dirs = {".git", "bin", "obj", "TestResults"}
skip_files = {"LICENSE", "rename.sh"}

# 1. Replace contents in text files.
for dirpath, dirnames, filenames in os.walk(root):
    dirnames[:] = [d for d in dirnames if d not in skip_dirs]
    for filename in filenames:
        if filename in skip_files or filename.startswith("coverage"):
            continue
        path = pathlib.Path(dirpath) / filename
        try:
            text = path.read_text(encoding="utf-8")
        except (UnicodeDecodeError, OSError):
            continue
        updated = text.replace("Boilerplate", new_name).replace("boilerplate", new_slug)
        if updated != text:
            path.write_text(updated, encoding="utf-8")

# 2. Rename files and directories bottom-up.
for dirpath, dirnames, filenames in os.walk(root, topdown=False):
    rel_parts = pathlib.Path(dirpath).relative_to(root).parts
    if any(part in skip_dirs for part in rel_parts):
        continue
    for name in filenames + dirnames:
        if name in skip_dirs or name in skip_files:
            continue
        if "Boilerplate" in name or "boilerplate" in name:
            src = pathlib.Path(dirpath) / name
            dst_name = name.replace("Boilerplate", new_name).replace("boilerplate", new_slug)
            dst = pathlib.Path(dirpath) / dst_name
            if src != dst and src.exists():
                src.rename(dst)
PY

echo "Renamed Boilerplate -> ${NEW_NAME} (slug: ${NEW_SLUG})."
echo "Run 'dotnet build -warnaserror && dotnet test' to verify."
