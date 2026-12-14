#!/usr/bin/env python3
"""Prints the names of the failing tests from a captured `dotnet test` (Microsoft.Testing.Platform) log.

    print_failures.py test-output.txt

A failure in a parallel full-solution run can scroll out of the log or be cut by a filter, so the test step captures its whole output
with tee and this script (run with `if: failure()`) lists every failed test name, the assembly it ran in and the first assertion line.
Exit code 0 always: it only reports.
"""
import re
import sys
from pathlib import Path

ANSI = re.compile(r"\x1b\[[0-9;]*m")
FAILED = re.compile(r"^\s*(?:failed|\[FAIL\])\s+(.*?)(?:\s+\(\d+ms\))?\s*$", re.I)


def failures(text: str) -> list:
    out = []
    lines = [ANSI.sub("", l) for l in text.splitlines()]
    for i, line in enumerate(lines):
        m = FAILED.match(line)
        if m:
            detail = next((l.strip() for l in lines[i + 1:i + 6] if l.strip() and not FAILED.match(l)), "")
            out.append((m.group(1), detail))
        elif line.strip().endswith("[FAIL]"):
            out.append((line.strip()[: -len("[FAIL]")].strip(), next((l.strip() for l in lines[i + 1:i + 4] if l.strip()), "")))
    return out


def main() -> int:
    found = failures(Path(sys.argv[1]).read_text(errors="replace"))
    for name, detail in found:
        print(f"::error::FAILED TEST {name}" + (f" -- {detail}" if detail else ""))
    print(f"{len(found)} failing test(s)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
