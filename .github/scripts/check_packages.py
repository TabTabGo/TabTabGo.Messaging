#!/usr/bin/env python3
"""Fails when `dotnet list package --vulnerable --include-transitive` or `--deprecated` reports anything.

Parses `--format json` and fails on a non-zero exit code, on reported problems and on any finding. The only
allow-list: the xunit family in projects under test/ (xunit 2.x is flagged Legacy on nuget.org; accepted on the v8
line, ADR 0004). Every src project must be empty.
"""
import json
import re
import subprocess
import sys

TIMEOUT_SECONDS = 600
XUNIT = re.compile(r"^xunit(\.|$)", re.I)


def is_test_project(path: str) -> bool:
    return "/test/" in path.replace("\\", "/")


def findings(report: dict, kind: str) -> list:
    """kind: 'vulnerabilities' or 'deprecationReasons'. Returns human-readable findings."""
    out = []
    for problem in report.get("problems", []):
        out.append(f"dotnet list problem: {problem.get('text', problem)}")
    for project in report.get("projects", []):
        path = project.get("path", "?")
        for framework in project.get("frameworks", []):
            for pkg in framework.get("topLevelPackages", []) + framework.get("transitivePackages", []):
                if not pkg.get(kind):
                    continue
                if kind == "deprecationReasons" and XUNIT.match(pkg["id"]) and is_test_project(path):
                    continue
                out.append(f"{path}: {pkg['id']} {pkg.get('resolvedVersion', '')} ({kind})")
    return out


def run(sln: str, flag: str) -> dict:
    args = ["dotnet", "list", sln, "package", flag, "--format", "json", "--output-version", "1"]
    if flag == "--vulnerable":
        args.append("--include-transitive")
    try:
        proc = subprocess.run(args, capture_output=True, text=True, timeout=TIMEOUT_SECONDS)
    except subprocess.TimeoutExpired:
        raise SystemExit(f"::error::dotnet list package {flag} timed out after {TIMEOUT_SECONDS} s (nuget.org unreachable?)")
    if proc.returncode != 0:
        raise SystemExit(f"::error::dotnet list package {flag} exited {proc.returncode}: {proc.stderr[-500:] or proc.stdout[-500:]}")
    return json.loads(proc.stdout)


def main() -> int:
    sln = sys.argv[1]
    bad = findings(run(sln, "--vulnerable"), "vulnerabilities") + findings(run(sln, "--deprecated"), "deprecationReasons")
    for b in bad:
        print(f"::error::{b}")
    print("package audit clean" if not bad else f"{len(bad)} finding(s)")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
