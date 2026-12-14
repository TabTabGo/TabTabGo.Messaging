#!/usr/bin/env python3
"""Regenerate every packages.lock.json.

    python3 scripts/refresh-locks.py            # against nuget.org: needs TabTabGo.Core of this line to be published
    python3 scripts/refresh-locks.py --local    # against the locally packed Core (nuget.local.config); development only

Restore is always locked (--locked-mode) on CI and in the release, so the lock files are committed. Until TabTabGo.Core of this
line is on nuget.org they can only be generated against the local pack, and then they record a -local Core; CI and release.yml
refuse such a lock file (require_lock_files.py), so a stale one can never be released. After Core is published, run this script
without --local and commit the result.
"""
import argparse
import os
import pathlib
import subprocess
import sys

REPO = pathlib.Path(__file__).resolve().parent.parent


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--local", action="store_true", help="use nuget.local.config and the newest local Core pack")
    args = ap.parse_args()
    env = dict(os.environ)
    command = ["dotnet", "restore", "TabTabGo.Messaging.sln", "--force-evaluate"]
    if args.local:
        listing = subprocess.run([sys.executable, str(REPO / "scripts" / "local-core.py"), "--env"], capture_output=True, text=True, check=True)
        env["TabTabGoCoreVersion"] = listing.stdout.strip().split("=", 1)[1]
        command += ["--configfile", "nuget.local.config"]
    elif env.get("TabTabGoCoreVersion"):
        sys.exit("TabTabGoCoreVersion is set: refresh the lock files against the published range, not an override")
    for lock in REPO.rglob("packages.lock.json"):
        if "obj" not in lock.parts and "bin" not in lock.parts:
            lock.unlink()
    return subprocess.run(command, cwd=REPO, env=env).returncode


if __name__ == "__main__":
    sys.exit(main())
