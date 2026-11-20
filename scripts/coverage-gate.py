#!/usr/bin/env python3
"""Fail when merged Cobertura coverage of src/ assemblies is below the thresholds (spec FR-18); fail closed on missing reports.

Usage: coverage-gate.py <results-dir> [--line 85] [--branch 75] [--repo .]

Reads every *coverage.cobertura*.xml (<TestProject>.coverage.cobertura.<stamp>.xml) under the directory (coverlet.MTP writes one per test project run). The report files that were
merged are listed, with the number of src files and lines each contributed. Test and TestKit assemblies are ignored. Lines and
branches are merged per (file, line) across reports (the maximum seen), so the same source covered by several test projects counts
once. The per-assembly numbers are printed so a drop in one package cannot hide behind the total.

Fails (exit 1) when
  * a threshold is not met,
  * there are fewer reports than test projects (test/*/*.csproj except TestKit): a project that did not run or did not write a report,
  * a package under src/ has no coverage data at all (an expected report is missing or empty),
  * the reports were written more than 30 minutes apart (a stale report of an earlier run is mixed in: delete the results directory first).
"""
import argparse
import collections
import pathlib
import sys
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("results")
parser.add_argument("--line", type=float, default=85.0)
parser.add_argument("--branch", type=float, default=75.0)
parser.add_argument("--repo", default=str(pathlib.Path(__file__).resolve().parent.parent))
args = parser.parse_args()
repo = pathlib.Path(args.repo)

lines = {}      # (file, number) -> hits
branches = {}   # (file, number) -> (covered, total) maximum seen
reports = sorted(pathlib.Path(args.results).rglob("*coverage.cobertura*.xml"))
contributed = {}
for report in reports:
    files = set()
    for cls in ET.parse(report).getroot().iter("class"):
        filename = cls.get("filename", "").replace("\\", "/")
        # Only this repository's own sources (coverlet.MTP also reports third-party assemblies).
        if "/src/" not in "/" + filename or "TabTabGo.Messaging" not in filename:
            continue
        if "Tests" in filename or "TestKit" in filename:
            continue
        # The same file can be reported with a relative or an absolute path: merge on the part from src/ on.
        filename = filename[("/" + filename).index("/src/") :]
        files.add(filename)
        for line in cls.iter("line"):
            key = (filename, line.get("number"))
            lines[key] = max(lines.get(key, 0), int(line.get("hits", "0")))
            cond = line.get("condition-coverage")
            if cond and "(" in cond:
                covered, total = cond.split("(")[1].rstrip(")").split("/")
                old = branches.get(key, (0, 0))
                branches[key] = (max(old[0], int(covered)), max(old[1], int(total)))
    contributed[report] = files

print(f"{len(reports)} report(s) merged:")
for report, files in contributed.items():
    print(f"  {report.name}: {len(files)} src file(s), {sum(1 for k in lines if k[0] in files)} line(s) seen")


def package_of(filename: str) -> str:
    parts = filename.strip("/").split("/")  # src/<package>/... or src/<domain>/<package>/...
    return next((p for p in parts[1:3] if p.startswith("TabTabGo.Messaging")), parts[1])


per_package = collections.defaultdict(lambda: [0, 0, 0, 0])  # lines covered, lines, branches covered, branches
for (filename, number), hits in lines.items():
    entry = per_package[package_of(filename)]
    entry[1] += 1
    entry[0] += 1 if hits > 0 else 0
for (filename, number), (covered, total) in branches.items():
    entry = per_package[package_of(filename)]
    entry[3] += total
    entry[2] += covered
print(f"{'assembly':48} {'lines':>16} {'branches':>16}")
for name in sorted(per_package):
    lc, lt, bc, bt = per_package[name]
    print(f"{name:48} {lc:5}/{lt:<5} {100.0 * lc / lt if lt else 100.0:6.2f}% {bc:5}/{bt:<5} {100.0 * bc / bt if bt else 100.0:6.2f}%")

problems = []
if not lines:
    problems.append("no coverage data found")
expected_projects = [p for p in sorted((repo / "test").glob("*/*.csproj")) if "TestKit" not in p.name]
if len(reports) < len(expected_projects):
    problems.append(f"{len(reports)} report(s) for {len(expected_projects)} test projects: a project did not run or wrote no report")
if reports and max(r.stat().st_mtime for r in reports) - min(r.stat().st_mtime for r in reports) > 1800:
    problems.append("the reports span more than 30 minutes: stale reports of an earlier run are mixed in; delete the results directory and rerun")
for csproj in sorted((repo / "src").rglob("*.csproj")):
    if per_package.get(csproj.stem, [0, 0])[1] == 0:
        problems.append(f"no coverage data for {csproj.stem}: its report is missing or empty")

line_rate = 100.0 * sum(1 for h in lines.values() if h > 0) / len(lines) if lines else 0.0
total_branches = sum(t for _, t in branches.values())
branch_rate = 100.0 * sum(c for c, _ in branches.values()) / total_branches if total_branches else 100.0
print(f"line coverage   {line_rate:6.2f}%  (gate {args.line}%)")
print(f"branch coverage {branch_rate:6.2f}%  (gate {args.branch}%)")
if line_rate < args.line or branch_rate < args.branch:
    problems.append("below threshold")
for problem in problems:
    print(f"coverage-gate: {problem}")
sys.exit(1 if problems else 0)
