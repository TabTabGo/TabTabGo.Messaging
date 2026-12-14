#!/usr/bin/env python3
"""Assembly-mode API compatibility check of the v10 assemblies against the 8.0.1 libraries (the v8 line, the first published Messaging version).

v10 may only ADD API relative to 8.0.1 (additive-only rule) except the breaks the spec lists (6.4, B10-*); every break must be a deliberate row in EXACT below. Package
validation compares the package, not the assembly, so this script takes the baseline package's lib assembly and runs
Microsoft.DotNet.ApiCompat.Tool (pinned in .config/dotnet-tools.json) against the freshly built net11.0 assembly.

    python3 scripts/apicompat.py                            # CI: download 8.0.1 from nuget.org (the nuget.org SHA-256 is pinned below)
    python3 scripts/apicompat.py --baseline-dir DIR         # local: use DIR/<package>.8.0.1.nupkg built from a clean checkout of the v8 tip
    python3 scripts/apicompat.py --update [--baseline-dir]  # regenerate compat/*.suppressions.xml; every entry must match an
                                                            # EXACT row or the script fails and lists what is unmapped

Build first: dotnet build TabTabGo.Messaging.sln -c Release. Downloaded packages are cached under artifacts/apicompat-baseline/
(git-ignored); a --baseline-dir package is extracted fresh on every run and never cached. BASELINE_SHA256 holds the SHA-256 of
the nuget.org copies of the 8.0.1 packages (nuget.org adds a repository signature, so a CI pack never matches); a package without
a pin, or a download that does not match it, stops the download mode, so a missing or wrong pin can never pass silently. Known gap: ApiCompat does not report a public field turned into a property as a distinct break the way source
compilers see it; behaviour changes are not API changes at all; both are covered by the README upgrade table and by tests.
"""
import argparse
import hashlib
import pathlib
import re
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.request
import zipfile

REPO = pathlib.Path(__file__).resolve().parent.parent
CACHE = REPO / "artifacts" / "apicompat-baseline"
COMPAT = REPO / "compat"
BASELINE = "8.0.1"

# package id, folder under src (relative), baseline lib TFM
PACKAGES = [
    ("TabTabGo.Messaging", "TabTabGo.Messaging", "net8.0"),
    ("TabTabGo.Messaging.Email", "email/TabTabGo.Messaging.Email", "net8.0"),
    ("TabTabGo.Messaging.Email.Smtp", "email/TabTabGo.Messaging.Email.Smtp", "net8.0"),
    ("TabTabGo.Messaging.Email.Imap", "email/TabTabGo.Messaging.Email.Imap", "net8.0"),
    ("TabTabGo.Messaging.Email.SendGrid", "email/TabTabGo.Messaging.Email.SendGrid", "net8.0"),
    ("TabTabGo.Messaging.Text", "text/TabTabGo.Messaging.Text", "net8.0"),
    ("TabTabGo.Messaging.Text.Twilio", "text/TabTabGo.Messaging.Text.Twilio", "net8.0"),
    ("TabTabGo.Messaging.Text.SmartSmsGateway", "text/TabTabGo.Messaging.Text.SmartSmsGateway", "net8.0"),
    ("TabTabGo.Messaging.Notification", "notification/TabTabGo.Messaging.Notification", "net8.0"),
    ("TabTabGo.Messaging.Notification.Expo", "notification/TabTabGo.Messaging.Notification.Expo", "net8.0"),
    ("TabTabGo.Messaging.Queue", "queue/TabTabGo.Messaging.Queue", "net8.0"),
    ("TabTabGo.Messaging.Queue.AzureStorage", "queue/TabTabGo.Messaging.Queue.AzureStorage", "net8.0"),
]
RIGHT_TFM = "net10.0"

# Exact suppression targets -> (spec row, reason). A break that is not listed here is NOT auto-labelled: --update fails and
# lists it, so a new break needs a deliberate row (substring rules would have labelled an unrelated change by accident).
# Every row cites the spec 6.4 id (B10-*) of a deliberate break; a break without a row fails --update and the CI check.
EXACT = {
    target: ("B10-15", "Message, Participant and MessageFile are TabTabGo.Core Entity types; Message.UpdatedDate is a non-nullable DateTimeOffset")
    for target in (
        "T:TabTabGo.Messaging.Models.Message",
        "T:TabTabGo.Messaging.Models.MessageFile",
        "T:TabTabGo.Messaging.Models.Participant",
        "M:TabTabGo.Messaging.Models.Message.get_CreatedDate",
        "M:TabTabGo.Messaging.Models.Message.set_CreatedDate(System.DateTimeOffset)",
        "M:TabTabGo.Messaging.Models.Message.get_UpdatedDate",
        "M:TabTabGo.Messaging.Models.Message.set_UpdatedDate(System.Nullable{System.DateTimeOffset})",
    )
}

# SHA-256 of the nuget.org copies of the published 8.0.1 packages, so a tampered download or cache cannot change the baseline.
# nuget.org adds a repository signature (.signature.p7s), so these never equal the hash of a CI pack: they were taken from the
# nuget.org flat-container downloads, and each package's lib/*.dll was checked equal to the release run's packages artifact
# (release run 49297231133, tag v8.0.1). Recorded 2026-12-14 per spec R106 / Storage R-24.
BASELINE_SHA256 = {
    "TabTabGo.Messaging": "6f70c7083d64ec4f43a15f339c9e51af0909a7ba2e3c5475cacedb77bd714877",
    "TabTabGo.Messaging.Email": "bd43ffc5efdecae031bc7b46eb4bccdb49ab5ea02665d1f73ef322c01cdb76e6",
    "TabTabGo.Messaging.Email.Imap": "841ceab35672e904a6cb8db1be1f355d4a9ae1e3d89d5a9ee32ed368b0dee222",
    "TabTabGo.Messaging.Email.SendGrid": "304d1db3701c2947ba2646f7ce57f14015aa70e133ec17e3bc4c4a4820f0a35f",
    "TabTabGo.Messaging.Email.Smtp": "68dff3a45c64b2594fa9e2772782bacd9391306283e9c1b6ff64330b1535885b",
    "TabTabGo.Messaging.Notification": "e705b10c0dbe4d6e6496740603bd9910364b0f014445065d51e8afd8d7ccf63f",
    "TabTabGo.Messaging.Notification.Expo": "1923bac07cf0338360393fa3a8925dc63582699a8711d69551887ab53c4281c5",
    "TabTabGo.Messaging.Queue": "334ceff7993096eefbfc4261279a75d1c1c72fb67da49f0bdcf13b7407b56f69",
    "TabTabGo.Messaging.Queue.AzureStorage": "8ebba02884a1451fd6b2108cb412bfec3c65d6e38c2abfde6c844c03c0ac59f5",
    "TabTabGo.Messaging.Text": "83b843e282f6632c06e96ddb5bf7db15c3da7770d330a11c6501f51b0b3eef48",
    "TabTabGo.Messaging.Text.SmartSmsGateway": "4f0884af848671f0b050e4d3a71d18186667bfef8f232935de17f65bbcadfa5d",
    "TabTabGo.Messaging.Text.Twilio": "6d235854c54c4a2290b802374b09dfe303a2462238f41c0e6596cfc89a3f490c",
}


def tool(*args):
    # CP1002 (reference not found) is tooling noise: the Core 6 / EF 6 dependency assemblies are not on the left side.
    return subprocess.run(["dotnet", "tool", "run", "apicompat", "--", "--noWarn", "CP1002", *args], cwd=REPO, text=True,
                          capture_output=True)


def sha256(path: pathlib.Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


DOWNLOAD_TIMEOUT_SECONDS = 60
DOWNLOAD_ATTEMPTS = 3


def download(url: str, dest: pathlib.Path, opener=urllib.request.urlopen, sleep=time.sleep) -> None:
    """Download url to dest. Each attempt has a 60 s socket timeout (connect and every read); 3 attempts with 2 s / 4 s backoff.

    A stalled transfer used to hang for hours because urlretrieve has no timeout. The file is written to a temporary name and
    renamed only when complete, so a failed attempt never leaves a partial package behind.
    """
    partial = dest.with_name(dest.name + ".part")
    last = None
    for attempt in range(1, DOWNLOAD_ATTEMPTS + 1):
        try:
            with opener(url, timeout=DOWNLOAD_TIMEOUT_SECONDS) as response:
                data = response.read()
            partial.write_bytes(data)
            partial.replace(dest)
            return
        except (OSError, urllib.error.URLError) as error:  # socket.timeout and URLError are OSError subclasses
            last = error
            partial.unlink(missing_ok=True)
            if attempt < DOWNLOAD_ATTEMPTS:
                sleep(2 ** attempt)
    sys.exit(f"Could not download {url} after {DOWNLOAD_ATTEMPTS} attempts "
             f"({DOWNLOAD_TIMEOUT_SECONDS} s timeout each): {last}. Check the network or proxy and rerun.")


def fetch_local(package: str, baseline_dir: pathlib.Path) -> pathlib.Path:
    """Extract DIR/<package>.<BASELINE>.nupkg into a fresh folder (a locally built baseline is never cached or pinned)."""
    nupkg = baseline_dir / f"{package}.{BASELINE}.nupkg"
    if not nupkg.exists():
        sys.exit(f"{nupkg} not found: pack a clean checkout of the v8 tip first (dotnet pack TabTabGo.Messaging.sln -c Release -o {baseline_dir})")
    dest = CACHE / "local" / package
    if dest.exists():
        shutil.rmtree(dest)
    dest.mkdir(parents=True)
    with zipfile.ZipFile(nupkg) as z:
        z.extractall(dest)
    return dest


def fetch(package: str, baseline_dir: pathlib.Path | None = None) -> pathlib.Path:
    if baseline_dir is not None:
        return fetch_local(package, baseline_dir)
    if package not in BASELINE_SHA256:
        sys.exit(f"No pinned SHA-256 for {package} {BASELINE}: record the published package hashes in BASELINE_SHA256 after 8.0.1 "
                 "is published, or pass --baseline-dir with packages built from the v8 tip")
    dest = CACHE / package
    marker = dest / ".done"
    nupkg = CACHE / f"{package}.{BASELINE}.nupkg"
    expected = BASELINE_SHA256[package]
    if marker.exists() and (not nupkg.exists() or sha256(nupkg) != expected):
        sys.exit(f"{nupkg} does not match the pinned SHA-256; delete artifacts/apicompat-baseline and rerun")
    if not marker.exists():
        dest.mkdir(parents=True, exist_ok=True)
        url = f"https://api.nuget.org/v3-flatcontainer/{package.lower()}/{BASELINE}/{package.lower()}.{BASELINE}.nupkg"
        download(url, nupkg)
        if sha256(nupkg) != expected:
            sys.exit(f"{package} {BASELINE}: downloaded package does not match the pinned SHA-256 {expected}")
        with zipfile.ZipFile(nupkg) as z:
            z.extractall(dest)
        for f in dest.rglob("*"):
            f.chmod(0o755 if f.is_dir() else 0o644)
        marker.write_text("ok")
    return dest


def paths(package: str, folder: str, tfm: str, baseline_dir: pathlib.Path | None = None):
    asm = package
    left_dir = fetch(package, baseline_dir) / "lib" / tfm
    right_dir = REPO / "src" / folder / "bin" / "Release" / RIGHT_TFM
    if not (right_dir / f"{asm}.dll").exists():
        sys.exit(f"Build first: {right_dir / (asm + '.dll')} not found (dotnet build TabTabGo.Messaging.sln -c Release)")
    return asm, left_dir, right_dir


def annotate(raw: str, package: str):
    """Add a '<!-- SBn: reason -->' comment before every suppression; returns (xml, unmapped targets)."""
    unmapped = []

    def rule_for(target: str):
        return EXACT.get(target)

    def repl(match):
        block = match.group(0)
        target = re.search(r"<Target>([^<]*)</Target>", block).group(1)
        found = rule_for(target)
        if found is None:
            unmapped.append(target)
            return block
        return f"<!-- {found[0]}: {found[1]} -->\n  {block}"

    # Left/Right hold machine-specific absolute paths; matching on DiagnosticId + Target is enough and portable.
    raw = re.sub(r"\s*<(Left|Right)>[^<]*</\1>", "", raw)
    return re.sub(r"<Suppression>.*?</Suppression>", repl, raw, flags=re.S), unmapped


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--update", action="store_true", help="regenerate compat/*.suppressions.xml")
    ap.add_argument("--baseline-dir", type=pathlib.Path, help="folder with locally packed v8 packages (<id>.8.0.1.nupkg)")
    args = ap.parse_args()
    COMPAT.mkdir(exist_ok=True)
    failed = False
    for package, folder, tfm in PACKAGES:
        asm, left, right = paths(package, folder, tfm, args.baseline_dir)
        suppressions = COMPAT / f"{asm}.suppressions.xml"
        common = ["--left-assembly", str(left / f"{asm}.dll"), "--right-assembly", str(right / f"{asm}.dll"),
                  "--left-assembly-references", str(left), "--right-assembly-references", str(right)]
        if args.update:
            raw_path = CACHE / f"{asm}.raw.xml"
            result = tool(*common, "--generate-suppression-file", "--suppression-file", str(raw_path))
            if result.returncode != 0:
                sys.stderr.write(result.stdout + result.stderr)
                failed = True
                continue
            if raw_path.exists():
                xml, unmapped = annotate(raw_path.read_text(), package)
                raw_path.unlink()
                if unmapped:
                    failed = True
                    print(f"{asm}: UNMAPPED breaks (add a RULES row citing the spec 6.4 id, or fix the API):")
                    for target in unmapped:
                        print("   ", target)
                suppressions.write_text(xml)
                print(f"{asm}: {xml.count('<Suppression>')} suppression(s) written")
            else:
                if suppressions.exists():
                    suppressions.unlink()
                print(f"{asm}: no breaks")
            continue

        extra = ["--suppression-file", str(suppressions)] if suppressions.exists() else []
        result = tool(*common, *extra)
        # The tool exits 0 even when it reports breaks, so the output is the verdict.
        output = result.stdout + result.stderr
        broken = result.returncode != 0 or "breaking changes found" in output or re.search(r"^CP\d{4}:", output, re.M)
        sys.stdout.write(output[-2500:] if broken else f"{asm}: ok\n")
        if broken:
            failed = True
        elif suppressions.exists():
            text = suppressions.read_text()
            blocks = text.count("<Suppression>")
            cited = len(re.findall(r"<!--\s*B10[\w-]*:", text))
            if blocks != cited:
                print(f"{asm}: {blocks - cited} suppression(s) do not cite a spec 6.4 B10 row")
                failed = True
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
