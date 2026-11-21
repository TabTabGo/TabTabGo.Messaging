#!/usr/bin/env python3
"""release.yml pre-condition: every project has a committed packages.lock.json (no silent unlocked restore) and none records a -local Core."""
import sys
from pathlib import Path


def _projects(root: Path):
    for csproj in sorted(root.rglob("*.csproj")):
        if {"bin", "obj", "node_modules"} & set(csproj.relative_to(root).parts):
            continue
        yield csproj


def missing(root: Path) -> list:
    return [str(c.relative_to(root)) for c in _projects(root) if not (c.parent / "packages.lock.json").exists()]


def local_locks(root: Path) -> list:
    """Lock files that mention a locally packed (-local) package: such a lock can never restore on CI."""
    return [str((c.parent / "packages.lock.json").relative_to(root)) for c in _projects(root)
            if (c.parent / "packages.lock.json").exists() and "-local" in (c.parent / "packages.lock.json").read_text()]


def main() -> int:
    root = Path(sys.argv[1] if len(sys.argv) > 1 else ".")
    problems = 0
    for g in missing(root):
        print(f"::error::no packages.lock.json next to {g}; generate and commit lock files after TabTabGo.Core is on nuget.org")
        problems += 1
    for g in local_locks(root):
        print(f"::error::{g} records a -local Core; regenerate it after TabTabGo.Core is on nuget.org")
        problems += 1
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
