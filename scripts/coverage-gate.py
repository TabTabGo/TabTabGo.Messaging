#!/usr/bin/env python3
"""Unit-tier coverage gate for src/: line and branch totals, and every method executed by a unit test (spec FR-18, R110, R111).

Usage: coverage-gate.py <results-dir> [--line 85] [--branch 75] [--repo .]

Reports: every *coverage.cobertura*.xml under the directory. Each report must be attributable to exactly one test project
(test/*/*.csproj), by its file name (coverlet.MTP with --coverlet-file-prefix writes <TestProject>.coverage.cobertura.<stamp>.xml) or
by a folder named after the project (coverlet.collector writes <guid>/coverage.cobertura.xml, so the build puts each project's
results under <results-dir>/<TestProject>/). The measured tier is the unit tier: every test project except TestKit, IntegrationTests
and LiveSmokeTests. Reports of the other projects are listed as ignored. Each unit test project needs exactly one report.

Paths: a relative class filename is joined with its report's <source>: the source under which the file exists, otherwise the first
join that lies under a src/ folder. The path is then cut at the LAST /src/, so a clone path that itself contains /src/ is credited
to the right package and relative and absolute copies of a file merge. Lines and branches are merged per (file, line) across reports
(the maximum seen). Test and TestKit sources are ignored.

Thresholds: only the merged totals are enforced (line and branch, R110). The per-assembly numbers are printed for information, so a
drop in one package is visible, but they are not gated on their own.

Methods (R111): every constructor (static ones included), method, local function and property accessor that coverlet reports for
a src/ class needs at least one hit. An async or iterator state machine (<Name>d__N::MoveNext) counts for its method Name. Exempt,
because they are lambda and closure machinery that the branch total measures: lambda bodies (<Name>b__*) and everything in the
closure classes <>c and <>c__DisplayClass*. There is no other exemption.

Fails (exit 1) when
  * a total is below its threshold,
  * a method has no hit in the unit-tier reports (each one is printed as Class::Method(signature)),
  * a report cannot be attributed to exactly one test project,
  * a unit test project has no report, or more than one (a rerun or a leftover folder: delete the results directory first),
  * a class of a src/ assembly cannot be placed under src/ (its relative filename resolves under no src/ folder),
  * a package under src/ has no coverage data at all,
  * the reports were written more than 30 minutes apart (a stale report of an earlier run is mixed in: delete the results directory first).
"""
import argparse
import collections
import pathlib
import posixpath
import re
import sys
import xml.etree.ElementTree as ET

NOT_UNIT_TIER = ("TestKit", "IntegrationTests", "LiveSmokeTests")
STATE_MACHINE = re.compile(r"^<(.+)>d(__\d+)?(`\d+)?$")  # <Foo>d__3, <Foo>d__8`1; <<Foo>g__Local|3_0>d for local functions
LAMBDA = re.compile(r"^<.*>b__")

parser = argparse.ArgumentParser()
parser.add_argument("results")
parser.add_argument("--line", type=float, default=85.0)
parser.add_argument("--branch", type=float, default=75.0)
parser.add_argument("--repo", default=str(pathlib.Path(__file__).resolve().parent.parent))
args = parser.parse_args()
repo = pathlib.Path(args.repo)
results = pathlib.Path(args.results)


def is_absolute(filename: str) -> bool:
    return filename.startswith("/") or re.match(r"^[A-Za-z]:/", filename) is not None


def resolve(filename: str, sources: list) -> str:
    """Joins a relative filename with the <source> under which it exists, otherwise with the first source that puts it under src/."""
    filename = filename.replace("\\", "/")
    if is_absolute(filename) or not sources:
        return filename
    joins = [posixpath.join(source, filename) for source in sources]
    existing = [j for j, source in zip(joins, sources) if (pathlib.Path(source) / filename).exists()]
    under_src = [j for j in joins if "/src/" in "/" + j.lstrip("/")]
    return (existing or under_src or joins)[0]


def src_relative(path: str):
    """The part from the last /src/ on, or None for a file outside src/."""
    path = "/" + path.lstrip("/")
    return path[path.rindex("/src/") :] if "/src/" in path else None


def is_closure(segment: str) -> bool:
    return segment == "<>c" or segment.startswith("<>c__DisplayClass")


def method_key(class_name: str, method_name: str, signature: str):
    """The display name of a method that R111 counts, or None for lambda and closure machinery."""
    segments = class_name.split("/")
    machine = STATE_MACHINE.match(segments[-1]) if len(segments) > 1 else None
    if machine:
        if method_name != "MoveNext":
            return None
        segments, method_name, signature = segments[:-1], machine.group(1), f" [{segments[-1]}]"
    if any(is_closure(s) for s in segments) or LAMBDA.match(method_name):
        return None
    return f"{'/'.join(segments)}::{method_name}{signature}"


problems = []
test_projects = sorted(p.stem for p in (repo / "test").glob("*/*.csproj"))
unit_projects = [p for p in test_projects if not any(marker in p for marker in NOT_UNIT_TIER)]
src_packages = sorted(p.stem for p in (repo / "src").rglob("*.csproj"))

all_reports = sorted(results.rglob("*coverage.cobertura*.xml"))
reports, ignored = [], []
per_project = collections.defaultdict(list)
for report in all_reports:
    folders = report.relative_to(results).parts[:-1]
    owners = [p for p in test_projects if report.name.startswith(p + ".coverage.cobertura") or p in folders]
    shown = report.relative_to(results).as_posix()
    if len(owners) != 1:
        problems.append(f"{shown}: attributed to {len(owners)} test projects ({', '.join(owners) or 'none'}); exactly one is required")
    elif owners[0] in unit_projects:
        reports.append(report)
        per_project[owners[0]].append(shown)
    else:
        ignored.append(shown)
for project in unit_projects:
    if not per_project[project]:
        problems.append(f"no report for {project}: the project did not run or wrote no report")
    elif len(per_project[project]) > 1:
        problems.append(f"{len(per_project[project])} reports for {project} ({', '.join(per_project[project])}): "
                        "a rerun or a leftover is mixed in; delete the results directory and rerun")

lines = {}      # (file, number) -> hits
branches = {}   # (file, number) -> (covered, total) maximum seen
methods = {}    # display name -> hits (maximum seen)
contributed = {}
for report in reports:
    root = ET.parse(report).getroot()
    sources = [(s.text or "").strip().replace("\\", "/") for s in root.iter("source") if (s.text or "").strip()]
    files = set()
    for package in root.iter("package"):
        for cls in package.iter("class"):
            raw = cls.get("filename", "")
            filename = src_relative(resolve(raw, sources))
            if filename is None:
                if package.get("name") in src_packages:
                    problems.append(f"{report.relative_to(results).as_posix()}: {raw} of {package.get('name')} resolves under no src/ folder")
                continue
            # Only this repository's own sources (coverlet.MTP also reports third-party assemblies).
            if "TabTabGo.Messaging" not in filename or "Tests" in filename or "TestKit" in filename:
                continue
            files.add(filename)
            for line in cls.iter("line"):
                key = (filename, line.get("number"))
                lines[key] = max(lines.get(key, 0), int(line.get("hits", "0")))
                cond = line.get("condition-coverage")
                if cond and "(" in cond:
                    covered, total = cond.split("(")[1].rstrip(")").split("/")
                    old = branches.get(key, (0, 0))
                    branches[key] = (max(old[0], int(covered)), max(old[1], int(total)))
            for method in cls.iter("method"):
                name = method_key(cls.get("name", ""), method.get("name", ""), method.get("signature", ""))
                if name is not None:
                    hits = sum(int(line.get("hits", "0")) for line in method.iter("line"))
                    methods[name] = max(methods.get(name, 0), hits)
    contributed[report] = files

print(f"{len(reports)} unit-tier report(s) merged:")
for report, files in contributed.items():
    print(f"  {report.relative_to(results).as_posix()}: {len(files)} src file(s), {sum(1 for k in lines if k[0] in files)} line(s) seen")
for shown in ignored:
    print(f"  ignored (not the unit tier): {shown}")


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
print(f"{'assembly (information; the totals are gated)':48} {'lines':>16} {'branches':>16}")
for name in sorted(per_package):
    lc, lt, bc, bt = per_package[name]
    print(f"{name:48} {lc:5}/{lt:<5} {100.0 * lc / lt if lt else 100.0:6.2f}% {bc:5}/{bt:<5} {100.0 * bc / bt if bt else 100.0:6.2f}%")

if not lines:
    problems.append("no coverage data found")
if reports and max(r.stat().st_mtime for r in reports) - min(r.stat().st_mtime for r in reports) > 1800:
    problems.append("the reports span more than 30 minutes: stale reports of an earlier run are mixed in; delete the results directory and rerun")
for package in src_packages:
    if per_package.get(package, [0, 0])[1] == 0:
        problems.append(f"no coverage data for {package}: its report is missing or empty")

line_rate = 100.0 * sum(1 for h in lines.values() if h > 0) / len(lines) if lines else 0.0
total_branches = sum(t for _, t in branches.values())
branch_rate = 100.0 * sum(c for c, _ in branches.values()) / total_branches if total_branches else 100.0
untested = sorted(name for name, hits in methods.items() if hits == 0)
print(f"line coverage   {line_rate:6.2f}%  (gate {args.line}%)")
print(f"branch coverage {branch_rate:6.2f}%  (gate {args.branch}%)")
print(f"methods         {len(methods) - len(untested)}/{len(methods)} with a unit test, {len(untested)} without")
for name in untested:
    print(f"  no unit test: {name}")
if line_rate < args.line or branch_rate < args.branch:
    problems.append("below threshold")
if untested:
    problems.append(f"{len(untested)} method(s) without a unit test")
for problem in problems:
    print(f"coverage-gate: {problem}")
sys.exit(1 if problems else 0)
