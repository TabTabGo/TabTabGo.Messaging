#!/usr/bin/env python3
"""Inspects the packed TabTabGo.Messaging packages (spec 8.2).

Checks: exactly --expect .nupkg files with the section 3.1 ids (plus .snupkg); lib/<tfm> folder, README.md, license
expression and repository URL in each; no dependency id starts with TTG.; the TabTabGo.Core range equals
--core-range wherever a package declares it; --stable fails on any dependency lower bound containing '-' (this covers
pre-release and -local Core). With --version, EVERY .nupkg and .snupkg in the folder must be named <id>.<version>.nupkg / .snupkg and carry
that version in its nuspec: `dotnet nuget push "*.nupkg"` pushes every file of the folder, so a stray or mismatched file must fail here.
"""
import argparse
import re
import sys
import zipfile
from pathlib import Path
import xml.etree.ElementTree as ET

EXPECTED_IDS = {
    "TabTabGo.Messaging", "TabTabGo.Messaging.Email", "TabTabGo.Messaging.Email.Smtp",
    "TabTabGo.Messaging.Email.Imap", "TabTabGo.Messaging.Email.SendGrid", "TabTabGo.Messaging.Text",
    "TabTabGo.Messaging.Text.Twilio", "TabTabGo.Messaging.Text.SmartSmsGateway", "TabTabGo.Messaging.Notification",
    "TabTabGo.Messaging.Notification.Expo", "TabTabGo.Messaging.Queue", "TabTabGo.Messaging.Queue.AzureStorage",
}


def lower_bound(version_range: str) -> str:
    v = version_range.strip()
    if v.startswith("[") or v.startswith("("):
        return v[1:].split(",")[0].strip()
    return v


def inspect(folder: Path, expect: int, tfm: str, core_range: str, stable: bool, version: str = "") -> list:
    errors = []
    packages = sorted(folder.glob("*.nupkg"))
    if len(packages) != expect:
        errors.append(f"expected {expect} .nupkg files, found {len(packages)}")
    ids = set()
    core_declared = set()
    for pkg in packages:
        with zipfile.ZipFile(pkg) as z:
            nuspec_name = next((n for n in z.namelist() if n.endswith(".nuspec")), None)
            if not nuspec_name:
                errors.append(f"{pkg.name}: no nuspec")
                continue
            names = z.namelist()
            root = ET.fromstring(z.read(nuspec_name))
            ns = {"n": root.tag.split("}")[0].strip("{")}
            meta = root.find("n:metadata", ns)
            pid = meta.findtext("n:id", namespaces=ns)
            ids.add(pid)
            if not any(n.startswith(f"lib/{tfm}/") for n in names):
                errors.append(f"{pid}: no lib/{tfm}/ folder")
            if "README.md" not in names:
                errors.append(f"{pid}: README.md missing")
            lic = meta.find("n:license", ns)
            if lic is None or lic.attrib.get("type") != "expression" or not lic.text:
                errors.append(f"{pid}: license expression missing")
            repo = meta.find("n:repository", ns)
            if repo is None or not repo.attrib.get("url"):
                errors.append(f"{pid}: repository url missing")
            if not (folder / pkg.name.replace(".nupkg", ".snupkg")).exists():
                errors.append(f"{pid}: .snupkg missing")
            for dep in meta.iter(f"{{{ns['n']}}}dependency"):
                dep_id, dep_range = dep.attrib["id"], dep.attrib.get("version", "")
                if dep_id.startswith("TTG."):
                    errors.append(f"{pid}: depends on legacy {dep_id}")
                if dep_id == "TabTabGo.Core":
                    core_declared.add(pid)
                if dep_id == "TabTabGo.Core" and dep_range.replace(" ", "") != core_range.replace(" ", ""):
                    errors.append(f"{pid}: TabTabGo.Core range '{dep_range}' != '{core_range}'")
                if stable and "-" in lower_bound(dep_range):
                    errors.append(f"{pid}: stable package has pre-release/-local dependency {dep_id} {dep_range}")
    if core_declared is not None and "TabTabGo.Messaging" in ids and "TabTabGo.Messaging" not in core_declared:
        errors.append("TabTabGo.Messaging does not declare a TabTabGo.Core dependency")
    if ids and ids != EXPECTED_IDS:
        errors.append(f"package ids differ: missing {sorted(EXPECTED_IDS - ids)}, unexpected {sorted(ids - EXPECTED_IDS)}")
    if version:
        errors.extend(version_errors(folder, version))
    return errors


def version_errors(folder: Path, version: str) -> list:
    """Every package file of the folder: the name is <id>.<version>.nupkg|snupkg and the nuspec (when readable) says <version>."""
    errors = []
    for f in sorted(list(folder.glob("*.nupkg")) + list(folder.glob("*.snupkg"))):
        suffix = ".snupkg" if f.name.endswith(".snupkg") else ".nupkg"
        stem = f.name[: -len(suffix)]
        pid = None
        if zipfile.is_zipfile(f):
            with zipfile.ZipFile(f) as z:
                nuspec = next((n for n in z.namelist() if n.endswith(".nuspec")), None)
                if nuspec:
                    root = ET.fromstring(z.read(nuspec))
                    ns = {"n": root.tag.split("}")[0].strip("{")}
                    meta = root.find("n:metadata", ns)
                    pid = meta.findtext("n:id", namespaces=ns)
                    declared = meta.findtext("n:version", namespaces=ns)
                    if declared != version:
                        errors.append(f"{f.name}: nuspec version {declared} != {version}")
        if pid is None:  # a symbol package that is not a readable zip: the id is what the name says
            pid = stem[: -len(version) - 1] if stem.endswith("." + version) else stem
        if f.name != f"{pid}.{version}{suffix}":
            errors.append(f"{f.name}: file name is not {pid}.{version}{suffix}")
        if pid not in EXPECTED_IDS:
            errors.append(f"{f.name}: unexpected package id {pid}")
    return errors


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("folder")
    ap.add_argument("--expect", type=int, default=12)
    ap.add_argument("--tfm", default="net8.0")
    ap.add_argument("--core-range", default="[8.0.1, 9.0.0)")
    ap.add_argument("--stable", action="store_true")
    ap.add_argument("--version", default="", help="the version every file in the folder must carry (name and nuspec)")
    a = ap.parse_args()
    errors = inspect(Path(a.folder), a.expect, a.tfm, a.core_range, a.stable, a.version)
    for e in errors:
        print(f"::error::{e}")
    print("OK" if not errors else f"{len(errors)} problem(s)")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
