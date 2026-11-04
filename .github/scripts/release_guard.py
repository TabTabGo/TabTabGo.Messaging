#!/usr/bin/env python3
"""Release guard (spec 8.3, ADR 0006): validates a release tag before anything is built or published.

Checks: tag syntax; the tagged commit is on origin/releases/vMAJ.MIN.x/*; Directory.Build.props TargetFramework is
netMAJ.0; VersionPrefix equals MAJ.MIN.PATCH; the global.json SDK major equals MAJ. Writes `version` and `prerelease`
to $GITHUB_OUTPUT. With --stable-only the tag must not be a pre-release (used by the dispatch publish).
"""
import argparse
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

TAG_RE = re.compile(r"^v(\d+)\.(\d+)\.(\d+)(-(rc|preview)\.(\d+))?$")


def fail(msg: str) -> None:
    print(f"::error::{msg}")
    sys.exit(1)


def prop(root: Path, name: str) -> str:
    tree = ET.parse(root / "Directory.Build.props")
    for el in tree.getroot().iter(name):
        if el.text and el.text.strip():
            return el.text.strip()
    fail(f"{name} not found in Directory.Build.props")
    return ""


def core_range(root: Path) -> str:
    """The bounded TabTabGo.Core range of the line, read from Directory.Packages.props (TabTabGoCoreVersion default)."""
    text = (root / "Directory.Packages.props").read_text(encoding="utf-8-sig")
    m = re.search(r"<TabTabGoCoreVersion[^>]*>\s*([^<]+?)\s*</TabTabGoCoreVersion>", text)
    if not m or not re.fullmatch(r"[\[(][0-9A-Za-z.\-]+, ?[0-9A-Za-z.\-]+[\])]", m.group(1)):
        fail("TabTabGoCoreVersion in Directory.Packages.props is missing or is not a bounded range")
    return m.group(1)


def guard(tag: str, sha: str, root: Path, stable_only: bool, check_branch: bool = True) -> dict:
    m = TAG_RE.match(tag)
    if not m:
        fail(f"tag '{tag}' does not match ^v(\\d+)\\.(\\d+)\\.(\\d+)(-(rc|preview)\\.(\\d+))?$")
    major, minor, patch = (int(m.group(i)) for i in (1, 2, 3))
    prerelease = m.group(4) is not None
    if stable_only and prerelease:
        fail("this publish path accepts stable tags only")

    if check_branch:
        subprocess.run(["git", "fetch", "--no-tags", "origin", "+refs/heads/releases/*:refs/remotes/origin/releases/*"],
                       check=False)
        out = subprocess.run(["git", "branch", "-r", "--contains", sha], capture_output=True, text=True).stdout
        pattern = re.compile(rf"^\s*origin/releases/v{major}\.{minor}\.x/.+$", re.M)
        if not pattern.search(out):
            fail(f"commit {sha} is not on a branch origin/releases/v{major}.{minor}.x/*")

    tfm = prop(root, "TargetFramework")
    if tfm != f"net{major}.0":
        fail(f"TargetFramework is {tfm} but the tag major {major} requires net{major}.0")
    prefix = prop(root, "VersionPrefix")
    if prefix != f"{major}.{minor}.{patch}":
        fail(f"VersionPrefix is {prefix} but the tag is {major}.{minor}.{patch}")
    sdk = json.loads((root / "global.json").read_text())["sdk"]["version"]
    if int(sdk.split(".")[0]) != major:
        fail(f"global.json SDK {sdk} does not match tag major {major}")

    return {"version": tag[1:], "prerelease": "true" if prerelease else "false", "tfm": tfm, "core_range": core_range(root)}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("tag")
    ap.add_argument("sha")
    ap.add_argument("--stable-only", action="store_true")
    ap.add_argument("--root", default=".")
    ap.add_argument("--skip-branch-check", action="store_true", help="tests only")
    a = ap.parse_args()
    result = guard(a.tag, a.sha, Path(a.root), a.stable_only, not a.skip_branch_check)
    out = os.environ.get("GITHUB_OUTPUT")
    lines = "".join(f"{k}={v}\n" for k, v in result.items())
    if out:
        Path(out).open("a").write(lines)
    print(lines, end="")
    return 0


if __name__ == "__main__":
    sys.exit(main())
