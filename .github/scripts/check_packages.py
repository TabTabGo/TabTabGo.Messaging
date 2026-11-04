#!/usr/bin/env python3
"""Fails when `dotnet list package --vulnerable --include-transitive` or `--deprecated` reports anything.

The only allow-list: the xunit family in test projects (xunit 2.x is flagged Legacy on nuget.org; accepted on the
v8 line, ADR 0004). Everything else, including every src project, must be empty.
"""
import re
import subprocess
import sys

ALLOWED_DEPRECATED = re.compile(r"^\s*>\s*(xunit|xunit\.abstractions|xunit\.analyzers|xunit\.assert|xunit\.core|"
                                r"xunit\.extensibility\.core|xunit\.extensibility\.execution)\s", re.I)


def run(sln: str, flag: str) -> str:
    args = ["dotnet", "list", sln, "package", flag]
    if flag == "--vulnerable":
        args.append("--include-transitive")
    return subprocess.run(args, capture_output=True, text=True).stdout


def findings(output: str, header: str, allow_re=None) -> list:
    out, project = [], None
    for line in output.splitlines():
        if line.startswith("Project '"):
            project = line
        elif header in line:
            project = line
        elif line.strip().startswith(">"):
            if allow_re and allow_re.match(line):
                continue
            out.append(f"{project}: {line.strip()}")
    return out


def main() -> int:
    sln = sys.argv[1]
    bad = findings(run(sln, "--vulnerable"), "following vulnerable") + \
        findings(run(sln, "--deprecated"), "following deprecated", ALLOWED_DEPRECATED)
    for b in bad:
        print(f"::error::{b}")
    print("package audit clean" if not bad else f"{len(bad)} finding(s)")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
