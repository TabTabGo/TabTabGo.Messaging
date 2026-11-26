#!/usr/bin/env python3
"""Release guard (spec 8.3, ADR 0006): validates a release tag before anything is built or published.

Checks: tag syntax (ASCII digits, no leading zeros, one line); the tagged commit is on origin/releases/vMAJ.MIN.x/*; Directory.Build.props TargetFramework is
netMAJ.0; the tag is a stable vMAJOR.MINOR.PATCH (pre-release suffixes and build metadata are refused) and equals VersionPrefix; the global.json SDK major equals MAJ. Writes `version` and `prerelease`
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

# ASCII digits only and no leading zeros: \d also matches other scripts' digits, and v010.0.0 / rc.01 are not canonical.
NUM = r"(0|[1-9][0-9]*)"
# Stable tags only (owner decision 2026-11-26): any pre-release suffix (-rc, -beta, -alpha, -ci, ...) and any build metadata (+...) is refused.
TAG_RE = re.compile(rf"^v{NUM}\.{NUM}\.{NUM}$", re.ASCII)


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


def optional_prop(root: Path, name: str) -> str:
    tree = ET.parse(root / "Directory.Build.props")
    for el in tree.getroot().iter(name):
        if el.text and el.text.strip():
            return el.text.strip()
    return ""


def core_range(root: Path) -> str:
    """The bounded TabTabGo.Core range of the line, read from Directory.Packages.props (TabTabGoCoreVersion default)."""
    text = (root / "Directory.Packages.props").read_text(encoding="utf-8-sig")
    m = re.search(r"<TabTabGoCoreVersion[^>]*>\s*([^<]+?)\s*</TabTabGoCoreVersion>", text)
    if not m or not re.fullmatch(r"[\[(][0-9A-Za-z.\-]+, ?[0-9A-Za-z.\-]+[\])]", m.group(1)):
        fail("TabTabGoCoreVersion in Directory.Packages.props is missing or is not a bounded range")
    if "-local" in m.group(1):
        fail("the default Core range is a -local version; local feeds must never be released")
    return m.group(1)


def guard(tag: str, sha: str, root: Path, stable_only: bool, check_branch: bool = True) -> dict:
    # fullmatch on one line: `$` would accept a trailing newline.
    m = TAG_RE.fullmatch(tag) if "\n" not in tag else None
    if not m:
        fail(f"tag {tag!r} refused: only stable vMAJOR.MINOR.PATCH tags are released (ASCII digits, no leading zeros, no pre-release suffix, no build metadata)")
    major, minor, patch = (int(m.group(i)) for i in (1, 2, 3))
    prerelease = False  # kept as an output for the workflow: a pre-release tag cannot pass the tag grammar any more
    if stable_only and prerelease:
        fail("this publish path accepts stable tags only")

    if check_branch:
        # No `git fetch` here: the checkout has fetch-depth 0 (every branch and tag), and with persist-credentials off a fetch would fail
        # silently on a private repository.
        out = subprocess.run(["git", "branch", "-r", "--contains", sha], capture_output=True, text=True).stdout
        pattern = re.compile(rf"^\s*origin/releases/v{major}\.{minor}\.x/.+$", re.M)
        if not pattern.search(out):
            fail(f"commit {sha} is not on a branch origin/releases/v{major}.{minor}.x/*")

    tfm = prop(root, "TargetFramework")
    if tfm != f"net{major}.0":
        fail(f"TargetFramework is {tfm} but the tag major {major} requires net{major}.0")
    # The FULL tag version is compared with the declared version (prefix plus suffix), so a -rc tag can only pass with a matching suffix.
    prefix = prop(root, "VersionPrefix")
    suffix = optional_prop(root, "VersionSuffix")
    declared = prefix + (f"-{suffix}" if suffix else "")
    if declared != tag[1:]:
        fail(f"tag version {tag[1:]} differs from the declared version {declared} (VersionPrefix + VersionSuffix)")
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
