#!/usr/bin/env python3
"""release.yml pre-condition: every project has a committed packages.lock.json (no silent unlocked restore)."""
import sys
from pathlib import Path


def missing(root: Path) -> list:
    out = []
    for csproj in sorted(root.rglob("*.csproj")):
        if {"bin", "obj", "node_modules"} & set(csproj.relative_to(root).parts):
            continue
        if not (csproj.parent / "packages.lock.json").exists():
            out.append(str(csproj.relative_to(root)))
    return out


def main() -> int:
    root = Path(sys.argv[1] if len(sys.argv) > 1 else ".")
    gaps = missing(root)
    for g in gaps:
        print(f"::error::no packages.lock.json next to {g}; generate and commit lock files after TabTabGo.Core is on nuget.org")
    return 1 if gaps else 0


if __name__ == "__main__":
    sys.exit(main())
