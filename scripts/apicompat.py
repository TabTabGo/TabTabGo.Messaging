#!/usr/bin/env python3
"""Assembly-mode API compatibility check of the freshly built assemblies against the previous release of the same line.

A patch release may neither remove nor add public API, so this script runs ApiCompat in STRICT mode against the BASELINE
packages. Strict mode is derived, never set by hand: the baseline has the same major.minor as VersionPrefix in
Directory.Build.props -> strict; otherwise (the first release of a new line) the default mode, where only additions are
allowed and every break must be a deliberate row in EXACT. Package validation compares the package, not the assembly, so this
script takes the baseline package's lib assembly and runs Microsoft.DotNet.ApiCompat.Tool (pinned in .config/dotnet-tools.json)
against the freshly built assembly.

    python3 scripts/apicompat.py                            # CI: download BASELINE from nuget.org (the nuget.org SHA-256 is pinned below)
    python3 scripts/apicompat.py --baseline-dir DIR         # local: use DIR/<package>.<BASELINE>.nupkg built from a clean checkout of the baseline tag
    python3 scripts/apicompat.py --update [--baseline-dir]  # regenerate compat/*.suppressions.xml; in strict mode ANY entry is a break
                                                            # and fails; otherwise every entry must match an EXACT row

Build first: dotnet build TabTabGo.Messaging.sln -c Release. Downloaded packages are cached under artifacts/apicompat-baseline/
(git-ignored); a --baseline-dir package is extracted fresh on every run and never cached. BASELINE_SHA256 holds the SHA-256 of
the nuget.org copies of the BASELINE packages (nuget.org adds a repository signature, so a CI pack never matches); a package
without a pin, or a download that does not match it, stops the download mode, so a missing or wrong pin can never pass silently.

CP0003 (assembly identity) is the only rule switched off, and only in strict mode: a patch may raise AssemblyVersion. The
run fails closed: each side is resolved against the targeting packs of its own major with no fallback to another major, a
missing pack exits 1, and any 'Could not resolve reference' line fails the run. CP1002 is never silenced.

Known gap: ApiCompat does not report a public field turned into a property as a distinct break the way source compilers see
it; behaviour changes are not API changes at all; both are covered by the README and by tests.
"""
import argparse
import hashlib
import json
import os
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
BASELINE = "10.0.1"

# package id, folder under src (relative), baseline lib TFM
PACKAGES = [
    ("TabTabGo.Messaging", "TabTabGo.Messaging", "net10.0"),
    ("TabTabGo.Messaging.Email", "email/TabTabGo.Messaging.Email", "net10.0"),
    ("TabTabGo.Messaging.Email.Smtp", "email/TabTabGo.Messaging.Email.Smtp", "net10.0"),
    ("TabTabGo.Messaging.Email.Imap", "email/TabTabGo.Messaging.Email.Imap", "net10.0"),
    ("TabTabGo.Messaging.Email.SendGrid", "email/TabTabGo.Messaging.Email.SendGrid", "net10.0"),
    ("TabTabGo.Messaging.Text", "text/TabTabGo.Messaging.Text", "net10.0"),
    ("TabTabGo.Messaging.Text.Twilio", "text/TabTabGo.Messaging.Text.Twilio", "net10.0"),
    ("TabTabGo.Messaging.Text.SmartSmsGateway", "text/TabTabGo.Messaging.Text.SmartSmsGateway", "net10.0"),
    ("TabTabGo.Messaging.Notification", "notification/TabTabGo.Messaging.Notification", "net10.0"),
    ("TabTabGo.Messaging.Notification.Expo", "notification/TabTabGo.Messaging.Notification.Expo", "net10.0"),
    ("TabTabGo.Messaging.Queue", "queue/TabTabGo.Messaging.Queue", "net10.0"),
    ("TabTabGo.Messaging.Queue.AzureStorage", "queue/TabTabGo.Messaging.Queue.AzureStorage", "net10.0"),
]
RIGHT_TFM = "net10.0"

# Exact suppression targets -> (spec row, reason). A break that is not listed here is NOT auto-labelled: --update fails and
# lists it, so a new break needs a deliberate row (substring rules would have labelled an unrelated change by accident).
# A same-line baseline has none: a patch may not break anything. Add a row here (with the spec id) before accepting a break
# against a baseline of an older line.
EXACT = {}

# SHA-256 of the nuget.org copies of the published BASELINE packages, so a tampered download or cache cannot change the baseline.
# nuget.org adds a repository signature (.signature.p7s), so these never equal the hash of a CI pack: they were taken from the
# nuget.org flat-container downloads (2026-12-23), and each package's lib/*.dll was checked equal to the release run's packages
# artifact (tag v10.0.1).
BASELINE_SHA256 = {
    "TabTabGo.Messaging": "1a9fc9f9632d2a24054c31789e0294cfbf264a0db80efb82d57d41178690ecf8",
    "TabTabGo.Messaging.Email": "3a1eca60f97bf0e64a39770a4960971d9f2cfde9f0a6301ceaf9ad148d853cb9",
    "TabTabGo.Messaging.Email.Imap": "2c730f465938f115ff45f1aaf4b09b71189308e4a31a548fc491d1fa88c3f0fe",
    "TabTabGo.Messaging.Email.SendGrid": "ca431f1d1ba2189c88c2c3cf7701d49aa81814f9289589c4e95f4300dd7f6d99",
    "TabTabGo.Messaging.Email.Smtp": "8772f227b94506149516f94f8625c844183157b0a818d5a1d745ad1c14088c12",
    "TabTabGo.Messaging.Notification": "59b2142365d8e7623413d75aea8e765064c306aeafadf2bdb0ddbb45531a09cd",
    "TabTabGo.Messaging.Notification.Expo": "2e3d816443de4de432a3e3088f36e3ff6a3266586e5b65c3ab9f6f578a8598b9",
    "TabTabGo.Messaging.Queue": "419da7fb93a96216727aa0e7d5fd45c3d834ff6a7dc9bee83caa3a5fbeaf634c",
    "TabTabGo.Messaging.Queue.AzureStorage": "1db0364538e17de2e3a9bb7b8169a8e12625dd869e1bf7042201d3a1f04b4c81",
    "TabTabGo.Messaging.Text": "968d52ff18a8d90df8cfbd820c1465403f32a619db7c1af86491b230c89a1bad",
    "TabTabGo.Messaging.Text.SmartSmsGateway": "72c537a4844fe0309b010e5d2c2f69ff6a727c55d13f9056fd832f7da333617a",
    "TabTabGo.Messaging.Text.Twilio": "3457ca845604b171dcf88595117b55776f2f3f216cb643588d269072f744a4ae",
}


def major_minor(version: str):
    """(major, minor) of a version string; a prerelease or build suffix is ignored."""
    match = re.match(r"(\d+)\.(\d+)", version)
    if match is None:
        sys.exit(f"not a version: {version!r}")
    return int(match.group(1)), int(match.group(2))


def is_strict(baseline: str, version: str) -> bool:
    """Strict mode (no API removed or added) when the baseline has the same major.minor as the version being built."""
    return major_minor(baseline) == major_minor(version)


def current_version(repo: pathlib.Path | None = None) -> str:
    """VersionPrefix of Directory.Build.props, the version the next tag carries."""
    text = ((repo or REPO) / "Directory.Build.props").read_text(encoding="utf-8-sig")
    match = re.search(r"<VersionPrefix>\s*([^<\s]+)\s*</VersionPrefix>", text)
    if match is None:
        sys.exit("VersionPrefix not found in Directory.Build.props")
    return match.group(1)


def tool(*args, strict: bool = False):
    """Run the pinned ApiCompat tool. CP0003 is the only rule switched off, and only in strict mode."""
    no_warn = ["--noWarn", "CP0003"] if strict else []
    mode = ["--strict-mode"] if strict else []
    return subprocess.run(["dotnet", "tool", "run", "apicompat", "--", *mode, *no_warn, *args], cwd=REPO, text=True,
                          capture_output=True)


def dotnet_root() -> pathlib.Path:
    """The root of the dotnet installation that runs this build: DOTNET_ROOT, otherwise the folder of the dotnet executable."""
    if os.environ.get("DOTNET_ROOT"):
        return pathlib.Path(os.environ["DOTNET_ROOT"])
    exe = shutil.which("dotnet")
    if exe is None:
        sys.exit("dotnet is not on PATH (and DOTNET_ROOT is not set)")
    return pathlib.Path(exe).resolve().parent


def nuget_packages() -> pathlib.Path:
    return pathlib.Path(os.environ.get("NUGET_PACKAGES") or pathlib.Path.home() / ".nuget" / "packages")


def version_key(name: str):
    """Sort key of a version folder name: numeric parts first, and a release above its own prereleases (10.0.0 > 10.0.0-rc.1)."""
    release, _, prerelease = name.partition("-")
    numbers = [int(part) if part.isdigit() else 0 for part in release.split(".")]
    return numbers, 0 if prerelease else 1, prerelease


def framework_reference_dirs(tfm: str, root: pathlib.Path | None = None, packages: pathlib.Path | None = None):
    """Targeting packs (reference assemblies) of Microsoft.NETCore.App and Microsoft.AspNetCore.App for a target framework.

    The newest patch of the SAME major version, in <root>/packs/<framework>.Ref or in the NuGet cache. There is no fallback to
    another major: the framework types must be resolved on both sides from the matching pack, so a missing pack stops the
    run (exit 1) and names what to install: setup-dotnet's dotnet-version in CI, a SDK of that major locally.
    """
    root = root or dotnet_root()
    packages = packages or nuget_packages()
    major = re.match(r"net(\d+)\.", tfm).group(1)
    found = []
    for framework in ("Microsoft.NETCore.App", "Microsoft.AspNetCore.App"):
        hits = []
        for base in (root / "packs" / f"{framework}.Ref", packages / f"{framework}.Ref".lower()):
            hits = [(version_key(v.name), v / "ref" / tfm) for v in base.glob(f"{major}.*") if (v / "ref" / tfm).is_dir()]
            if hits:
                break
        if not hits:
            sys.exit(f"No {framework}.Ref {major}.x targeting pack found in {root / 'packs'} or {packages}: install a {major}.0 SDK "
                     f"(CI: dotnet-version '{major}.0.x' on actions/setup-dotnet) so the {tfm} reference assemblies can be resolved")
        found.append(max(hits, key=lambda hit: hit[0])[1])
    return found


def dependency_dirs(project_folder: str, tfm: str, packages: pathlib.Path | None = None):
    """Folders of the compile assemblies of the project's NuGet dependencies, from the restore result obj/project.assets.json."""
    assets = REPO / "src" / project_folder / "obj" / "project.assets.json"
    if not assets.exists():
        return []
    document = json.loads(assets.read_text(encoding="utf-8"))
    folders = [pathlib.Path(f) for f in document.get("packageFolders", {})] or [packages or nuget_packages()]
    dirs = []
    for key, entry in document.get("targets", {}).get(tfm, {}).items():
        if entry.get("type") != "package":
            continue
        package_id, version = key.split("/")
        for asset in entry.get("compile", {}):
            if asset.endswith(".dll"):
                for folder in folders:
                    candidate = (folder / package_id.lower() / version.lower() / asset).parent
                    if candidate.is_dir() and candidate not in dirs:
                        dirs.append(candidate)
                        break
    return dirs


def reference_args(side_dir: pathlib.Path, tfm: str, project_folder: str, siblings=()):
    """The comma-separated reference folders of one side: its own folder, the sibling packages it references (the baseline
    packages on the left), the shared framework and the package dependencies."""
    dirs = [side_dir, *siblings, *framework_reference_dirs(tfm), *dependency_dirs(project_folder, RIGHT_TFM)]
    return ",".join(str(d) for d in dirs)


UNRESOLVED = re.compile(r"^Could not resolve reference", re.M)


def unresolved_lines(output: str):
    """The 'Could not resolve reference ...' lines. They carry no CP code and the tool still exits 0 and says it ran successfully."""
    return [line for line in output.splitlines() if UNRESOLVED.match(line)]


def is_broken(returncode: int, output: str) -> bool:
    """The tool exits 0 even when it reports breaks, so the output is the verdict; unresolved references fail too (a verdict
    reached without every reference is not a verdict)."""
    return (returncode != 0 or "breaking changes found" in output or bool(re.search(r"^CP\d{4}:", output, re.M))
            or bool(unresolved_lines(output)))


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
        sys.exit(f"{nupkg} not found: pack a clean checkout of the {BASELINE} tag first (dotnet pack TabTabGo.Messaging.sln -c Release -o {baseline_dir})")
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
        sys.exit(f"No pinned SHA-256 for {package} {BASELINE}: record the published package hashes in BASELINE_SHA256, "
                 f"or pass --baseline-dir with packages built from the {BASELINE} tag")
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
    """Add a '<!-- B10-n: reason -->' comment before every suppression; returns (xml, unmapped targets)."""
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
    ap.add_argument("--baseline-dir", type=pathlib.Path, help=f"folder with locally packed baseline packages (<id>.{BASELINE}.nupkg)")
    args = ap.parse_args()
    version = current_version()
    strict = is_strict(BASELINE, version)
    print(f"baseline {BASELINE}, version {version}: {'strict' if strict else 'default'} mode")
    COMPAT.mkdir(exist_ok=True)
    failed = False
    # The baseline packages reference each other (every one references TabTabGo.Messaging), so all of them are left-side references.
    baseline_libs = [fetch(package, args.baseline_dir) / "lib" / tfm for package, _, tfm in PACKAGES]
    for package, folder, tfm in PACKAGES:
        asm, left, right = paths(package, folder, tfm, args.baseline_dir)
        suppressions = COMPAT / f"{asm}.suppressions.xml"
        common = ["--left-assembly", str(left / f"{asm}.dll"), "--right-assembly", str(right / f"{asm}.dll"),
                  "--left-assembly-references", reference_args(left, tfm, folder, baseline_libs),
                  "--right-assembly-references", reference_args(right, RIGHT_TFM, folder)]
        if args.update:
            raw_path = CACHE / f"{asm}.raw.xml"
            result = tool(*common, "--generate-suppression-file", "--suppression-file", str(raw_path), strict=strict)
            if result.returncode != 0 or unresolved_lines(result.stdout + result.stderr):
                # fail before a suppression file is written or deleted from an unreliable run
                sys.stderr.write(result.stdout + result.stderr)
                failed = True
                continue
            if raw_path.exists():
                xml, unmapped = annotate(raw_path.read_text(encoding="utf-8"), package)
                raw_path.unlink()
                if strict:
                    # a patch may not break anything: the entries are not written, they stop the release
                    failed = True
                    print(f"{asm}: strict mode, {xml.count('<Suppression>')} break(s) against {BASELINE}; nothing is suppressed in a patch")
                    continue
                if unmapped:
                    failed = True
                    print(f"{asm}: UNMAPPED breaks (add an EXACT row citing the spec id, or fix the API):")
                    for target in unmapped:
                        print("   ", target)
                suppressions.write_text(xml, encoding="utf-8")
                print(f"{asm}: {xml.count('<Suppression>')} suppression(s) written")
            else:
                if suppressions.exists():
                    suppressions.unlink()
                print(f"{asm}: no breaks")
            continue

        if strict and suppressions.exists():
            failed = True
            print(f"{asm}: {suppressions.name} exists, but strict mode (a patch of the baseline's line) allows no suppression; delete it")
            continue
        extra = ["--suppression-file", str(suppressions)] if suppressions.exists() else []
        result = tool(*common, *extra, strict=strict)
        output = result.stdout + result.stderr
        broken = is_broken(result.returncode, output)
        sys.stdout.write(output[-2500:] if broken else f"{asm}: ok\n")
        if broken:
            failed = True
        elif suppressions.exists():
            text = suppressions.read_text(encoding="utf-8")
            blocks = text.count("<Suppression>")
            cited = len(re.findall(r"<!--\s*B10[\w-]*:", text))
            if blocks != cited:
                print(f"{asm}: {blocks - cited} suppression(s) do not cite a spec 6.4 B10 row")
                failed = True
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
