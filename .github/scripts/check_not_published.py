#!/usr/bin/env python3
"""release.yml: refuse to push a version that is already on nuget.org.

`dotnet nuget push --skip-duplicate` would make a re-run look green while skipping what is already published, so the
re-run must fail instead. An unknown answer (network failure, 5xx) is not safe to publish either.

    check_not_published.py --dir artifacts --version 10.0.0
"""
import argparse
import sys
import urllib.error
import urllib.request
from pathlib import Path


def _status(url: str) -> int:
    class NoRedirect(urllib.request.HTTPRedirectHandler):
        def redirect_request(self, *args, **kwargs):
            return None

    opener = urllib.request.build_opener(NoRedirect)
    try:
        with opener.open(urllib.request.Request(url, method="HEAD"), timeout=30) as response:
            return response.status
    except urllib.error.HTTPError as error:
        return error.code


def problems(ids, version: str, status=_status) -> list:
    out = []
    for package_id in ids:
        lower = package_id.lower()
        url = f"https://api.nuget.org/v3-flatcontainer/{lower}/{version.lower()}/{lower}.nuspec"
        try:
            code = status(url)
        except Exception as error:  # network failure: unknown, so not safe to publish
            out.append(f"could not check whether {package_id} {version} exists on nuget.org: {error}")
            continue
        if code == 200:
            out.append(f"{package_id} {version} is already published on nuget.org; a re-run would silently skip it")
        elif code != 404:
            out.append(f"unexpected answer {code} for {package_id} {version} on nuget.org")
    return out


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--dir", required=True)
    ap.add_argument("--version", required=True)
    a = ap.parse_args()
    suffix = f".{a.version}.nupkg"
    ids = [f.name[: -len(suffix)] for f in sorted(Path(a.dir).glob(f"*{suffix}"))]
    if not ids:
        print("::error::no packages to check")
        return 1
    found = problems(ids, a.version)
    for message in found:
        print(f"::error::{message}")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
