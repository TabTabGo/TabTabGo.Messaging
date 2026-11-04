"""Unit tests for the workflow helper scripts: python3 -m unittest .github/scripts/test_scripts.py"""
import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import inspect_packages as ip  # noqa: E402
import release_guard as rg  # noqa: E402
import check_packages as cp  # noqa: E402

NUSPEC = """<?xml version="1.0"?><package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata>
<id>{id}</id><version>8.0.0</version><license type="expression">MIT</license>
<repository type="git" url="https://github.com/TabTabGo/TabTabGo.Messaging"/>
<dependencies><group targetFramework="net8.0">{deps}</group></dependencies></metadata></package>"""


def make(folder: Path, deps_by_id=None, skip=()):
    deps_by_id = deps_by_id or {}
    for pid in sorted(ip.EXPECTED_IDS):
        if pid in skip:
            continue
        deps = deps_by_id.get(pid, '<dependency id="TabTabGo.Core" version="[8.0.1, 9.0.0)" />')
        with zipfile.ZipFile(folder / f"{pid}.8.0.0.nupkg", "w") as z:
            z.writestr(f"{pid}.nuspec", NUSPEC.format(id=pid, deps=deps))
            z.writestr("README.md", "x")
            z.writestr(f"lib/net8.0/{pid}.dll", "x")
        (folder / f"{pid}.8.0.0.snupkg").write_bytes(b"x")


class InspectTests(unittest.TestCase):
    def check(self, **kw):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), **kw)
            return ip.inspect(Path(d), 12, "net8.0", "[8.0.1, 9.0.0)", kw.pop("stable", False))

    def test_valid_set_passes_stable(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d))
            self.assertEqual([], ip.inspect(Path(d), 12, "net8.0", "[8.0.1, 9.0.0)", True))

    def test_local_core_fails_stable_and_range(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), {"TabTabGo.Messaging": '<dependency id="TabTabGo.Core" version="8.0.1-local.1dcd52a" />'})
            errors = ip.inspect(Path(d), 12, "net8.0", "[8.0.1, 9.0.0)", True)
            self.assertTrue(any("-local" in e or "pre-release" in e for e in errors))
            self.assertTrue(any("range" in e for e in errors))

    def test_prerelease_range_lower_bound_fails_stable(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), {"TabTabGo.Messaging": '<dependency id="TabTabGo.Core" version="[8.0.1-rc.1, 9.0.0)" />'})
            self.assertTrue(ip.inspect(Path(d), 12, "net8.0", "[8.0.1-rc.1, 9.0.0)", True))

    def test_legacy_ttg_dependency_fails(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), {"TabTabGo.Messaging.Email": '<dependency id="TTG.Core" version="6.0.2203.271" />'})
            self.assertTrue(any("TTG.Core" in e for e in ip.inspect(Path(d), 12, "net8.0", "[8.0.1, 9.0.0)", False)))

    def test_missing_package_fails(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), skip=("TabTabGo.Messaging.Queue",))
            self.assertTrue(ip.inspect(Path(d), 12, "net8.0", "[8.0.1, 9.0.0)", False))


class GuardTests(unittest.TestCase):
    def repo(self, d, tfm="net8.0", prefix="8.0.0", sdk="8.0.100"):
        (Path(d) / "Directory.Build.props").write_text(
            f"<Project><PropertyGroup><TargetFramework>{tfm}</TargetFramework><VersionPrefix>{prefix}</VersionPrefix>"
            "</PropertyGroup></Project>")
        (Path(d) / "global.json").write_text(json.dumps({"sdk": {"version": sdk}}))

    def guard(self, tag, **kw):
        with tempfile.TemporaryDirectory() as d:
            self.repo(d, **kw)
            return rg.guard(tag, "deadbeef", Path(d), False, check_branch=False)

    def test_stable_and_prerelease(self):
        self.assertEqual({"version": "8.0.0", "prerelease": "false"}, self.guard("v8.0.0"))
        self.assertEqual("true", self.guard("v8.0.0-rc.1")["prerelease"])

    def test_bad_inputs_exit(self):
        for tag, kw in (("8.0.0", {}), ("v8.0", {}), ("v10.0.0", {}), ("v8.0.1", {}), ("v8.0.0", {"sdk": "10.0.401"})):
            with self.subTest(tag=tag, kw=kw), self.assertRaises(SystemExit):
                self.guard(tag, **kw)


class CheckPackagesTests(unittest.TestCase):
    def test_xunit_deprecation_is_allowed_but_others_are_not(self):
        out = "Project 'T' has the following deprecated packages\n   > xunit   2.9.3   Legacy\n   > Foo   1.0.0   Legacy\n"
        found = cp.findings(out, "following deprecated", cp.ALLOWED_DEPRECATED)
        self.assertEqual(1, len(found))
        self.assertIn("Foo", found[0])


class WorkflowHygieneTests(unittest.TestCase):
    """No actionlint/zizmor in this environment: pin the injection and ref-ambiguity rules textually."""

    text = (Path(__file__).parent.parent / "workflows" / "release.yml").read_text()

    def test_dispatch_input_only_reaches_a_job_env(self):
        hits = [l.strip() for l in self.text.splitlines() if "inputs.tag" in l]
        self.assertEqual(["TAG: ${{ inputs.tag }}"], hits)

    def test_dispatch_resolves_tags_only_and_checks_sha_and_branch(self):
        self.assertIn('refs/tags/${TAG}^{commit}', self.text)
        self.assertIn('.headSha == ', self.text)
        self.assertIn('.headBranch == ', self.text)

    def test_approver_check_blocks_reruns_and_actor_mismatch(self):
        self.assertIn('RUN_ATTEMPT}" = "1"', self.text)
        self.assertIn("github.triggering_actor", self.text)
        self.assertIn('"${ACTOR}" = "${TRIGGERING_ACTOR}"', self.text)

    def test_every_action_is_pinned_by_sha(self):
        import re
        for line in self.text.splitlines():
            m = re.search(r"uses:\s+(\S+)@(\S+)", line)
            if m and not m.group(1).startswith("./"):
                self.assertRegex(m.group(2), r"^[0-9a-f]{40}$", line)


if __name__ == "__main__":
    unittest.main()
