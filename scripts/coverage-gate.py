#!/usr/bin/env python3
"""Unit-tier coverage gate for src/: line and branch thresholds, and every method executed by a unit test (spec FR-18, R110, R111).

Usage: coverage-gate.py <results-dir> [--line 85] [--branch 75] [--repo .]

Reads every *coverage.cobertura*.xml under the directory (coverlet.collector writes <guid>/coverage.cobertura.xml, coverlet.MTP
writes <TestProject>.coverage.cobertura.<stamp>.xml). The measured tier is the unit tier: a report whose file name or parent folder
names IntegrationTests or LiveSmokeTests is listed as ignored. The reports that were merged are listed, with the number of src files
and lines each contributed. Test and TestKit sources are ignored.

Paths: a relative class filename is joined with its report's <source> (the one under which the file exists, when there are several),
then cut at the LAST /src/, so a clone path that itself contains /src/ is credited to the right package and relative and absolute
copies of a file merge. Lines and branches are merged per (file, line) across reports (the maximum seen). Per-assembly numbers are
printed so a drop in one package cannot hide behind the total.

Methods (R111): every constructor, method and property accessor that coverlet reports for a class under src/ needs at least one hit.
An async or iterator state machine (<Name>d__N::MoveNext) counts for its method Name. Compiler-generated closures and lambdas
(<>c, <>c__DisplayClass*, method names starting with <) and static constructors (.cctor) do not count. There is no exemption list.

Fails (exit 1) when
  * a threshold is not met,
  * a method has no hit in the unit-tier reports (each one is printed as Class::Method(signature)),
  * there are fewer unit-tier reports than unit test projects (test/*/*.csproj except TestKit, IntegrationTests and LiveSmokeTests),
  * a package under src/ has no coverage data at all (an expected report is missing or empty),
  * the reports were written more than 30 minutes apart (a stale report of an earlier run is mixed in: delete the results directory first).
"""
import argparse
import collections
import pathlib
import posixpath
import re
import sys
import xml.etree.ElementTree as ET

NOT_UNIT_TIER = ("IntegrationTests", "LiveSmokeTests")
STATE_MACHINE = re.compile(r"^<([^<>]+)>d__\d+(`\d+)?$")

parser = argparse.ArgumentParser()
parser.add_argument("results")
parser.add_argument("--line", type=float, default=85.0)
parser.add_argument("--branch", type=float, default=75.0)
parser.add_argument("--repo", default=str(pathlib.Path(__file__).resolve().parent.parent))
args = parser.parse_args()
repo = pathlib.Path(args.repo)


def not_unit_tier(path: pathlib.Path) -> bool:
    return any(marker in part for marker in NOT_UNIT_TIER for part in (path.name, path.parent.name))


def is_absolute(filename: str) -> bool:
    return filename.startswith("/") or re.match(r"^[A-Za-z]:/", filename) is not None


def resolve(filename: str, sources: list) -> str:
    """Joins a relative filename with the <source> under which it exists (the first source when none matches)."""
    filename = filename.replace("\\", "/")
    if is_absolute(filename) or not sources:
        return filename
    for source in sources:
        if (pathlib.Path(source) / filename).exists():
            return posixpath.join(source, filename)
    return posixpath.join(sources[0], filename)


def src_relative(path: str):
    """The part from the last /src/ on, or None for a file outside src/."""
    path = "/" + path.lstrip("/")
    return path[path.rindex("/src/") :] if "/src/" in path else None


def method_key(class_name: str, method_name: str, signature: str):
    """(owner class, display name) for a method that R111 counts, or None for compiler-generated code."""
    segments = class_name.split("/")
    machine = STATE_MACHINE.match(segments[-1]) if len(segments) > 1 else None
    if machine:
        if method_name != "MoveNext":
            return None
        segments, method_name, signature = segments[:-1], machine.group(1), f" [{segments[-1]}]"
    if any(s.startswith("<") for s in segments[1:]) or method_name.startswith("<") or method_name == ".cctor":
        return None
    owner = "/".join(segments)
    return owner, f"{owner}::{method_name}{signature}"


lines = {}      # (file, number) -> hits
branches = {}   # (file, number) -> (covered, total) maximum seen
methods = {}    # display name -> hits (maximum seen)
all_reports = sorted(pathlib.Path(args.results).rglob("*coverage.cobertura*.xml"))
reports = [r for r in all_reports if not not_unit_tier(r)]
ignored = [r for r in all_reports if not_unit_tier(r)]
contributed = {}
for report in reports:
    root = ET.parse(report).getroot()
    sources = [(s.text or "").strip().replace("\\", "/") for s in root.iter("source") if (s.text or "").strip()]
    files = set()
    for cls in root.iter("class"):
        filename = src_relative(resolve(cls.get("filename", ""), sources))
        # Only this repository's own sources (coverlet.MTP also reports third-party assemblies).
        if filename is None or "TabTabGo.Messaging" not in filename:
            continue
        if "Tests" in filename or "TestKit" in filename:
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
            key = method_key(cls.get("name", ""), method.get("name", ""), method.get("signature", ""))
            if key is None:
                continue
            hits = sum(int(line.get("hits", "0")) for line in method.iter("line"))
            methods[key[1]] = max(methods.get(key[1], 0), hits)
    contributed[report] = files

print(f"{len(reports)} unit-tier report(s) merged:")
for report, files in contributed.items():
    print(f"  {report.name}: {len(files)} src file(s), {sum(1 for k in lines if k[0] in files)} line(s) seen")
for report in ignored:
    print(f"  ignored (not the unit tier): {report.parent.name}/{report.name}")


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
expected_projects = [
    p for p in sorted((repo / "test").glob("*/*.csproj")) if "TestKit" not in p.name and not any(m in p.name for m in NOT_UNIT_TIER)
]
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
