"""Unit tests for the workflow helper scripts: python3 -m unittest discover -s .github/scripts -p test_scripts.py

The package-inspection fixtures use a neutral framework and version (net99.0, 99.0.0): the inspector compares what it is told, so the
fixtures do not depend on the release line of this branch."""
import contextlib
import io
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
<id>{id}</id><version>99.0.0</version><license type="expression">MIT</license><icon>logo@32.png</icon>
<repository type="git" url="https://github.com/TabTabGo/TabTabGo.Messaging"/>
<dependencies><group targetFramework="net99.0">{deps}</group></dependencies></metadata></package>"""


def make(folder: Path, deps_by_id=None, skip=()):
    deps_by_id = deps_by_id or {}
    for pid in sorted(ip.EXPECTED_IDS):
        if pid in skip:
            continue
        deps = deps_by_id.get(pid, '<dependency id="TabTabGo.Core" version="[99.0.0, 100.0.0)" />')
        with zipfile.ZipFile(folder / f"{pid}.99.0.0.nupkg", "w") as z:
            z.writestr(f"{pid}.nuspec", NUSPEC.format(id=pid, deps=deps))
            z.writestr("README.md", "x")
            z.writestr("logo@32.png", "x")
            z.writestr(f"lib/net99.0/{pid}.dll", "x")
        with zipfile.ZipFile(folder / f"{pid}.99.0.0.snupkg", "w") as z:
            z.writestr(f"{pid}.nuspec", NUSPEC.format(id=pid, deps=deps))


class InspectTests(unittest.TestCase):
    def check(self, **kw):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), **kw)
            return ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", kw.pop("stable", False))

    def test_valid_set_passes_stable(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d))
            self.assertEqual([], ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", True))

    def test_local_core_fails_stable_and_range(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), {"TabTabGo.Messaging": '<dependency id="TabTabGo.Core" version="99.0.0-local.abcdef0" />'})
            errors = ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", True)
            self.assertTrue(any("-local" in e or "pre-release" in e for e in errors))
            self.assertTrue(any("range" in e for e in errors))

    def test_prerelease_range_lower_bound_fails_stable(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), {"TabTabGo.Messaging": '<dependency id="TabTabGo.Core" version="[99.0.0-rc.1, 100.0.0)" />'})
            self.assertTrue(ip.inspect(Path(d), 12, "net99.0", "[99.0.0-rc.1, 100.0.0)", True))

    def test_every_file_must_carry_the_tag_version(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d))
            self.assertEqual([], ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0"))

    def test_eleven_packages_at_another_version_plus_one_correct_file_fail(self):
        # The repro: `dotnet nuget push "*.nupkg"` would push all twelve.
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)
            make(folder)
            for pid in sorted(ip.EXPECTED_IDS)[1:]:
                old = folder / f"{pid}.99.0.0.nupkg"
                data = {}
                with zipfile.ZipFile(old) as z:
                    for n in z.namelist():
                        data[n] = z.read(n)
                old.unlink()
                (folder / f"{pid}.99.0.0.snupkg").rename(folder / f"{pid}.9.9.9.snupkg")
                with zipfile.ZipFile(folder / f"{pid}.9.9.9.nupkg", "w") as z:
                    for n, b in data.items():
                        z.writestr(n, b.replace(b"<version>99.0.0</version>", b"<version>9.9.9</version>") if n.endswith(".nuspec") else b)
            errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")
            self.assertTrue(any("9.9.9" in e for e in errors), errors)
            self.assertGreaterEqual(len([e for e in errors if "file name is not" in e]), 11)

    def test_a_correctly_named_file_with_another_nuspec_version_fails(self):
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)
            make(folder)
            pid = sorted(ip.EXPECTED_IDS)[0]
            pkg = folder / f"{pid}.99.0.0.nupkg"
            with zipfile.ZipFile(pkg) as z:
                data = {n: z.read(n) for n in z.namelist()}
            with zipfile.ZipFile(pkg, "w") as z:
                for n, b in data.items():
                    z.writestr(n, b.replace(b"<version>99.0.0</version>", b"<version>9.9.9</version>") if n.endswith(".nuspec") else b)
            self.assertTrue(any("nuspec version" in e for e in ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")))

    def test_a_symbol_package_with_the_wrong_version_fails(self):
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)
            make(folder)
            pid = sorted(ip.EXPECTED_IDS)[0]
            (folder / f"{pid}.99.0.0.snupkg").rename(folder / f"{pid}.9.9.9.snupkg")
            self.assertTrue(any("9.9.9" in e for e in ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")))

    def test_the_workflows_pass_the_version_to_every_package_inspection(self):
        for name in ("workflows/release.yml", "workflows/ci.yml"):
            text = (Path(__file__).parent.parent / name).read_text()
            for line in text.splitlines():
                if "inspect_packages.py" in line:
                    self.assertIn("--version", line, name)

    def test_a_fake_nuspec_below_content_is_not_the_package_nuspec(self):
        # NuGet reads the ROOT nuspec; a content/fake.nuspec that comes first in the archive must not be believed.
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)
            make(folder)
            pid = sorted(ip.EXPECTED_IDS)[0]
            pkg = folder / f"{pid}.99.0.0.nupkg"
            with zipfile.ZipFile(pkg) as z:
                data = {n: z.read(n) for n in z.namelist()}
            root = next(n for n in data if n.endswith(".nuspec"))
            with zipfile.ZipFile(pkg, "w") as z:
                z.writestr("content/fake.nuspec", data[root])
                for n, b in data.items():
                    z.writestr(n, b.replace(b"<version>99.0.0</version>", b"<version>9.9.9</version>") if n == root else b)
            errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")
            self.assertTrue(any("nuspec version 9.9.9" in e for e in errors), errors)

    def rewrite_nuspec(self, folder: Path, new_text: bytes):
        pkg = sorted(folder.glob("*.nupkg"))[0]
        with zipfile.ZipFile(pkg) as z:
            data = {n: z.read(n) for n in z.namelist()}
        with zipfile.ZipFile(pkg, "w") as z:
            for n, b in data.items():
                z.writestr(n, new_text if n.endswith(".nuspec") and "/" not in n else b)

    def test_a_nuspec_without_metadata_or_malformed_fails_with_a_clear_error_not_a_traceback(self):
        for text, expected in (
            (b'<?xml version="1.0"?><package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"></package>', "no metadata element"),
            (b'<?xml version="1.0"?><package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata></metadata></package>', "no id"),
            (b"<package><metadata>", "not well-formed XML"),
        ):
            for with_version in (False, True):
                with self.subTest(expected=expected, with_version=with_version):
                    with tempfile.TemporaryDirectory() as d:
                        folder = Path(d)
                        make(folder)
                        self.rewrite_nuspec(folder, text)
                        version = sorted(folder.glob("*.nupkg"))[0].name.split(".")[-4:-1] if with_version else None
                        version = ".".join(version) if version else None
                        errors = ip.inspect(folder, 12, "net10.0", "[10.0.0, 11.0.0)", False, version)
                        self.assertTrue(any(expected in e for e in errors), errors)

    def test_zero_or_two_root_nuspec_files_fail_closed(self):
        for extra in (0, 2):
            with self.subTest(extra=extra), tempfile.TemporaryDirectory() as d:
                folder = Path(d)
                make(folder)
                pid = sorted(ip.EXPECTED_IDS)[0]
                pkg = folder / f"{pid}.99.0.0.nupkg"
                with zipfile.ZipFile(pkg) as z:
                    data = {n: z.read(n) for n in z.namelist()}
                root = next(n for n in data if n.endswith(".nuspec"))
                with zipfile.ZipFile(pkg, "w") as z:
                    for n, b in data.items():
                        if n != root:
                            z.writestr(n, b)
                    if extra == 2:
                        z.writestr(root, data[root])
                        z.writestr("other.nuspec", data[root])
                errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")
                self.assertTrue(any("exactly one root nuspec" in e for e in errors), errors)

    def test_a_file_that_is_not_a_zip_fails_closed(self):
        for suffix in (".nupkg", ".snupkg"):
            with self.subTest(suffix=suffix), tempfile.TemporaryDirectory() as d:
                folder = Path(d)
                make(folder)
                pid = sorted(ip.EXPECTED_IDS)[0]
                (folder / f"{pid}.99.0.0{suffix}").write_bytes(b"not a zip")
                errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")
                self.assertTrue(any("not a zip" in e for e in errors), errors)

    def test_an_empty_version_fails_closed(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d))
            self.assertTrue(ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", True, ""))

    def test_an_upper_case_nuspec_extension_is_still_a_nuspec(self):
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)
            make(folder)
            pid = sorted(ip.EXPECTED_IDS)[0]
            pkg = folder / f"{pid}.99.0.0.nupkg"
            with zipfile.ZipFile(pkg) as z:
                data = {n: z.read(n) for n in z.namelist()}
            with zipfile.ZipFile(pkg, "w") as z:
                for n, b in data.items():
                    z.writestr(n, b)
                z.writestr("evil.NUSPEC", data[next(n for n in data if n.endswith(".nuspec"))])
            errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")
            self.assertTrue(any("exactly one root nuspec" in e for e in errors), errors)

    def test_duplicate_entries_fail_closed(self):
        import warnings
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)
            make(folder)
            pid = sorted(ip.EXPECTED_IDS)[0]
            pkg = folder / f"{pid}.99.0.0.nupkg"
            with zipfile.ZipFile(pkg) as z:
                data = {n: z.read(n) for n in z.namelist()}
            with zipfile.ZipFile(pkg, "w") as z, warnings.catch_warnings():
                warnings.simplefilter("ignore")
                for n, b in data.items():
                    z.writestr(n, b)
                z.writestr("lib/x.dll", b"one")
                z.writestr("lib/x.dll", b"two")
            errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")
            self.assertTrue(any("duplicate entry names" in e for e in errors), errors)

    def test_a_package_file_with_an_upper_case_extension_or_wrong_case_name_fails(self):
        for stray in ("Evil.NUPKG", "Evil.SNUPKG", f"tabtabgo.messaging.99.0.0.nupkg"):
            with self.subTest(stray=stray), tempfile.TemporaryDirectory() as d:
                folder = Path(d)
                make(folder)
                (folder / stray).write_bytes(b"not a zip")
                errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", True, "99.0.0")
                self.assertTrue(errors, stray)

    def test_legacy_ttg_dependency_fails(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), {"TabTabGo.Messaging.Email": '<dependency id="TTG.Core" version="6.0.2203.271" />'})
            self.assertTrue(any("TTG.Core" in e for e in ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", False)))

    def test_messaging_without_core_dependency_fails(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), {"TabTabGo.Messaging": ""})
            self.assertTrue(any("does not declare" in e for e in ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", False)))

    def test_package_without_icon_fails(self):
        # Either half missing fails: the file at the package root, or the <icon> element in the nuspec.
        for drop_file, drop_element in ((True, False), (False, True)):
            with self.subTest(drop_file=drop_file, drop_element=drop_element), tempfile.TemporaryDirectory() as d:
                folder = Path(d)
                make(folder)
                pkg = folder / "TabTabGo.Messaging.Email.99.0.0.nupkg"
                with zipfile.ZipFile(pkg) as z:
                    entries = {n: z.read(n) for n in z.namelist()}
                with zipfile.ZipFile(pkg, "w") as z:
                    for n, b in entries.items():
                        if drop_file and n == "logo@32.png":
                            continue
                        if drop_element and n.endswith(".nuspec"):
                            b = b.replace(b"<icon>logo@32.png</icon>", b"")
                        z.writestr(n, b)
                errors = ip.inspect(folder, 12, "net99.0", "[99.0.0, 100.0.0)", False)
                self.assertEqual(1, len(errors), errors)
                self.assertIn("TabTabGo.Messaging.Email: package icon", errors[0])

    def test_missing_package_fails(self):
        with tempfile.TemporaryDirectory() as d:
            make(Path(d), skip=("TabTabGo.Messaging.Queue",))
            self.assertTrue(ip.inspect(Path(d), 12, "net99.0", "[99.0.0, 100.0.0)", False))


class GuardTests(unittest.TestCase):
    def repo(self, d, tfm="net10.0", prefix="10.0.0", suffix="", sdk="10.0.401", rng="[10.0.0, 11.0.0)"):
        (Path(d) / "Directory.Packages.props").write_text(
            f'<Project><PropertyGroup><TabTabGoCoreVersion Condition="\'$(TabTabGoCoreVersion)\' == \'\'">{rng}</TabTabGoCoreVersion></PropertyGroup></Project>')
        (Path(d) / "Directory.Build.props").write_text(
            f"<Project><PropertyGroup><TargetFramework>{tfm}</TargetFramework><VersionPrefix>{prefix}</VersionPrefix>"
            f"<VersionSuffix>{suffix}</VersionSuffix></PropertyGroup></Project>")
        (Path(d) / "global.json").write_text(json.dumps({"sdk": {"version": sdk}}))

    def guard(self, tag, **kw):
        # The guard prints its failures as GitHub "::error::" lines. The negative cases below would show them as annotations on a
        # green run, so the output is captured here; a failing guard must still have said why.
        out = io.StringIO()
        with tempfile.TemporaryDirectory() as d, contextlib.redirect_stdout(out):
            self.repo(d, **kw)
            try:
                return rg.guard(tag, "deadbeef", Path(d), False, check_branch=False)
            except SystemExit:
                self.assertTrue(out.getvalue().startswith("::error::"), out.getvalue())
                raise

    def test_stable_and_prerelease_compare_the_full_version(self):
        self.assertEqual({"version": "10.0.0", "tfm": "net10.0", "core_range": "[10.0.0, 11.0.0)"}, self.guard("v10.0.0"))

    def test_only_stable_tags_are_released(self):
        for tag in ("v11.0.0-rc.1", "v11.0.0-beta.1", "v11.0.0-alpha.1", "v11.0.0-ci.5", "v11.0.0-preview.1", "v11.0.0+build.7", "v11.0.0-rc.1+b"):
            out = io.StringIO()
            with self.subTest(tag=tag), contextlib.redirect_stdout(out), self.assertRaises(SystemExit):
                with tempfile.TemporaryDirectory() as d:
                    self.repo(d, **dict(tfm="net11.0", prefix="11.0.0", sdk="11.0.100", rng="[11.0.0, 12.0.0)"))
                    rg.guard(tag, "deadbeef", Path(d), False, check_branch=False)
            self.assertIn("only stable vMAJOR.MINOR.PATCH tags are released", out.getvalue())

    def test_the_whole_tag_must_equal_prefix_and_suffix(self):
        v11 = dict(tfm="net11.0", prefix="11.0.0", sdk="11.0.100", rng="[11.0.0, 12.0.0)")
        for tag, suffix in (("v11.0.0-rc.2", "rc.1"), ("v11.0.0", "rc.1"), ("v11.0.0-rc.1", "")):
            with self.subTest(tag=tag, suffix=suffix), self.assertRaises(SystemExit):
                self.guard(tag, suffix=suffix, **v11)

    def test_core_range_must_be_a_bounded_range(self):
        for rng in ("10.0.1", "10.*", "[10.0.0,)"):
            with self.subTest(rng=rng), self.assertRaises(SystemExit):
                self.guard("v10.0.0", rng=rng)

    def test_a_local_core_range_is_refused(self):
        with self.assertRaises(SystemExit):
            self.guard("v10.0.0", rng="[10.0.0-local.2614f6b, 11.0.0)")

    def test_tag_digits_are_ascii_without_leading_zeros(self):
        for tag in ("v\u0661\u0660.0.0", "v010.0.0", "v10.00.0", "v10.0.00", "v10.0.0-rc.01", "v10.0.0\n", "v10.0.0-rc.1\nv10.0.1", " v10.0.0"):
            with self.subTest(tag=tag), self.assertRaises(SystemExit):
                self.guard(tag)

    def test_bad_inputs_exit(self):
        for tag, kw in (("10.0.0", {}), ("v10.0", {}), ("v8.0.0", {}), ("v10.0.1", {}), ("v10.0.0", {"sdk": "8.0.400"})):
            with self.subTest(tag=tag, kw=kw), self.assertRaises(SystemExit):
                self.guard(tag, **kw)

    def test_a_lock_file_that_mentions_a_local_core_is_refused(self):
        import require_lock_files as rl
        with tempfile.TemporaryDirectory() as d:
            (Path(d) / "a").mkdir()
            (Path(d) / "a" / "a.csproj").write_text("<Project/>")
            (Path(d) / "a" / "packages.lock.json").write_text('{"dependencies":{"net10.0":{"TabTabGo.Core":{"resolved":"10.0.0-local.2614f6b"}}}}')
            self.assertEqual(["a/packages.lock.json"], rl.local_locks(Path(d)))


class NotPublishedTests(unittest.TestCase):
    def test_published_version_is_refused_and_missing_is_allowed(self):
        import check_not_published as cn
        self.assertEqual([], cn.problems(["A"], "10.0.0", status=lambda url: 404))
        self.assertTrue(cn.problems(["A"], "10.0.0", status=lambda url: 200))
        self.assertTrue(cn.problems(["A"], "10.0.0", status=lambda url: 500))

    def test_a_network_failure_is_not_safe_to_publish(self):
        import check_not_published as cn

        def boom(url):
            raise OSError("no route")
        self.assertTrue(cn.problems(["A"], "10.0.0", status=boom))


class CheckPackagesTests(unittest.TestCase):
    def report(self, path, pkgs, kind):
        return {"version": 1, "projects": [{"path": path, "frameworks": [{"framework": "net10.0", "topLevelPackages": pkgs}]}]}

    def test_no_deprecated_package_is_allowed_anywhere(self):
        pkg = [{"id": "xunit", "resolvedVersion": "2.9.3", "deprecationReasons": ["Legacy"]}]
        self.assertEqual(1, len(cp.findings(self.report("/r/test/T/T.csproj", pkg, "d"), "deprecationReasons")))
        self.assertEqual(1, len(cp.findings(self.report("/r/src/A/A.csproj", pkg, "d"), "deprecationReasons")))

    def test_other_deprecated_and_vulnerable_fail(self):
        dep = [{"id": "Foo", "resolvedVersion": "1.0.0", "deprecationReasons": ["Legacy"]}]
        vul = [{"id": "Bar", "resolvedVersion": "1.0.0", "vulnerabilities": [{"severity": "High"}]}]
        self.assertEqual(1, len(cp.findings(self.report("/r/test/T/T.csproj", dep, "d"), "deprecationReasons")))
        self.assertEqual(1, len(cp.findings(self.report("/r/src/A/A.csproj", vul, "v"), "vulnerabilities")))

    def test_vulnerable_xunit_is_never_allowed(self):
        vul = [{"id": "xunit", "resolvedVersion": "1.0.0", "vulnerabilities": [{"severity": "High"}]}]
        self.assertEqual(1, len(cp.findings(self.report("/r/test/T/T.csproj", vul, "v"), "vulnerabilities")))

    def test_reported_problems_fail(self):
        self.assertEqual(1, len(cp.findings({"problems": [{"text": "restore failed"}], "projects": []}, "vulnerabilities")))

    def test_timeout_fails_with_a_clear_error(self):
        import unittest.mock as m
        boom = cp.subprocess.TimeoutExpired(cmd="dotnet", timeout=1)
        with m.patch.object(cp.subprocess, "run", side_effect=boom), self.assertRaises(SystemExit) as ctx:
            cp.run("x.sln", "--vulnerable")
        self.assertIn("timed out", str(ctx.exception))

    def test_non_zero_exit_fails_closed(self):
        import unittest.mock as m
        proc = m.Mock(returncode=1, stdout="", stderr="boom")
        with m.patch.object(cp.subprocess, "run", return_value=proc), self.assertRaises(SystemExit):
            cp.run("x.sln", "--vulnerable")


class LockFileTests(unittest.TestCase):
    def test_missing_lock_file_is_reported(self):
        import require_lock_files as rl
        with tempfile.TemporaryDirectory() as d:
            (Path(d) / "a").mkdir()
            (Path(d) / "a" / "a.csproj").write_text("<Project/>")
            (Path(d) / "b").mkdir()
            (Path(d) / "b" / "b.csproj").write_text("<Project/>")
            (Path(d) / "b" / "packages.lock.json").write_text("{}")
            self.assertEqual(["a/a.csproj"], rl.missing(Path(d)))


class CoverageGateTests(unittest.TestCase):
    GATE = Path(__file__).parent.parent.parent / "scripts" / "coverage-gate.py"
    ACTION = Path(__file__).parent.parent / "actions" / "build-test" / "action.yml"

    @staticmethod
    def report(classes, sources=(), package=""):
        """A Cobertura document; classes are (class name, filename, [(method, signature, hits)]) with one line per method."""
        body = ""
        for name, filename, methods in classes:
            lines = "".join(f'<line number="{i}" hits="{hits}"/>' for i, (_, _, hits) in enumerate(methods, 1))
            body += f'<class name="{name}" filename="{filename}"><methods>' + "".join(
                f'<method name="{m}" signature="{s}"><lines><line number="{i}" hits="{hits}"/></lines></method>'
                for i, (m, s, hits) in enumerate(methods, 1)
            ) + f"</methods><lines>{lines}</lines></class>"
        return ("<coverage><sources>" + "".join(f"<source>{s}</source>" for s in sources) + f'</sources><packages><package name="{package}"><classes>'
                + body + "</classes></package></packages></coverage>")

    def run_gate(self, packages_in_reports=(), test_projects=1, src_projects=("TabTabGo.Messaging.A", "TabTabGo.Messaging.B"), reports=None,
                 extra_projects=(), args=()):
        import subprocess
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            for name in src_projects:
                (root / "src" / name).mkdir(parents=True)
                (root / "src" / name / f"{name}.csproj").write_text("<Project/>")
            for name in [f"T{i}" for i in range(test_projects)] + list(extra_projects):
                (root / "test" / name).mkdir(parents=True)
                (root / "test" / name / f"{name}.csproj").write_text("<Project/>")
            (root / "coverage").mkdir()
            if reports is None:
                xml = "<coverage><packages><package><classes>" + "".join(
                    f'<class filename="/r/src/{n}/X.cs"><lines><line number="1" hits="1"/><line number="2" hits="1"/></lines></class>' for n in packages_in_reports
                ) + "</classes></package></packages></coverage>"
                reports = {"T0.coverage.cobertura.1.xml": xml}
            for name, xml in reports.items():
                (root / "coverage" / name).parent.mkdir(parents=True, exist_ok=True)
                (root / "coverage" / name).write_text(xml)
            return subprocess.run([sys.executable, str(self.GATE), str(root / "coverage"), "--repo", str(root), *args], capture_output=True, text=True)

    def one(self, classes, **kw):
        """A single unit project T0 whose report holds the given classes under src/TabTabGo.Messaging.A."""
        xml = self.report(classes, **{k: kw.pop(k) for k in ("sources", "package") if k in kw})
        return self.run_gate(src_projects=("TabTabGo.Messaging.A",), reports={"T0.coverage.cobertura.1.xml": xml}, **kw)

    A = "/r/src/TabTabGo.Messaging.A/X.cs"

    def test_all_packages_covered_passes_and_prints_files_and_assemblies(self):
        result = self.run_gate(["TabTabGo.Messaging.A", "TabTabGo.Messaging.B"])
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("T0.coverage.cobertura.1.xml", result.stdout)
        self.assertIn("TabTabGo.Messaging.A", result.stdout)

    def test_a_package_without_data_fails_closed(self):
        result = self.run_gate(["TabTabGo.Messaging.A"])
        self.assertEqual(1, result.returncode)
        self.assertIn("no coverage data for TabTabGo.Messaging.B", result.stdout)

    def test_a_unit_project_without_a_report_fails_closed(self):
        result = self.run_gate(["TabTabGo.Messaging.A", "TabTabGo.Messaging.B"], test_projects=3)
        self.assertEqual(1, result.returncode)
        self.assertIn("no report for T1", result.stdout)
        self.assertIn("no report for T2", result.stdout)

    def test_a_report_in_a_guid_folder_cannot_be_attributed_and_fails_closed(self):
        # coverlet.collector writes <guid>/coverage.cobertura.xml: without a project folder the tier is unknown (G1).
        xml = self.report([("N.C", self.A, [("Foo", "()", 1)])])
        result = self.run_gate(src_projects=("TabTabGo.Messaging.A",), extra_projects=("TabTabGo.Messaging.IntegrationTests",),
                               reports={"T0/1b2c/coverage.cobertura.xml": xml, "0f9e8d7c/coverage.cobertura.xml": xml})
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("0f9e8d7c/coverage.cobertura.xml: attributed to 0 test projects", result.stdout)

    def test_an_integration_report_in_its_project_folder_is_ignored_and_not_expected(self):
        unit = self.report([("N.C", self.A, [("Foo", "()", 1)])])
        integration = self.report([("N.C", self.A, [("Foo", "()", 1), ("OnlyIntegration", "()", 1)])])
        result = self.run_gate(src_projects=("TabTabGo.Messaging.A",), extra_projects=("TabTabGo.Messaging.IntegrationTests", "TabTabGo.Messaging.LiveSmokeTests"),
                               reports={"T0/1b2c/coverage.cobertura.xml": unit,
                                        "TabTabGo.Messaging.IntegrationTests/9a8b/coverage.cobertura.xml": integration,
                                        "TabTabGo.Messaging.LiveSmokeTests.coverage.cobertura.2.xml": integration})
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("1 unit-tier report(s) merged", result.stdout)
        self.assertIn("ignored (not the unit tier): TabTabGo.Messaging.IntegrationTests/9a8b/coverage.cobertura.xml", result.stdout)
        self.assertIn("ignored (not the unit tier): TabTabGo.Messaging.LiveSmokeTests.coverage.cobertura.2.xml", result.stdout)
        self.assertNotIn("OnlyIntegration", result.stdout)

    def test_two_reports_for_one_unit_project_fail_closed(self):
        # A rerun or a leftover folder must not stand in for a project, nor credit deleted tests through the max-merge (G2).
        xml = self.report([("N.C", self.A, [("Foo", "()", 1)])])
        result = self.run_gate(src_projects=("TabTabGo.Messaging.A",), test_projects=2,
                               reports={"T0/old/coverage.cobertura.xml": xml, "T0/new/coverage.cobertura.xml": xml})
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("2 reports for T0", result.stdout)
        self.assertIn("no report for T1", result.stdout)

    def test_a_clone_path_containing_src_merges_absolute_and_relative_copies_into_the_right_package(self):
        # BL-20 class: the clone path itself contains /src/; the cut is at the LAST /src/.
        clone = "/home/x/src/TabTabGo.Messaging/"
        absolute = self.report([("N.C", clone + "src/email/TabTabGo.Messaging.Email/X.cs", [("Foo", "()", 1), ("Bar", "()", 0)])])
        relative = self.report([("N.C", "src/email/TabTabGo.Messaging.Email/X.cs", [("Foo", "()", 0), ("Bar", "()", 1)])], sources=[clone])
        result = self.run_gate(test_projects=2, src_projects=("TabTabGo.Messaging.Email",),
                               reports={"T0.coverage.cobertura.1.xml": absolute, "T1.coverage.cobertura.2.xml": relative})
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertRegex(result.stdout, r"TabTabGo\.Messaging\.Email\s+2/2\s+100\.00%")
        self.assertIn("2/2 with a unit test", result.stdout)

    def test_a_relative_filename_under_a_src_source_is_counted(self):
        result = self.one([("N.C", "TabTabGo.Messaging.A/X.cs", [("Foo", "()", 1)])], sources=["/r/src/"])
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertRegex(result.stdout, r"TabTabGo\.Messaging\.A\s+1/1")

    def test_with_several_sources_the_join_under_src_is_used(self):
        # G3: the first source (a deterministic /_/ root) does not put the file under src/; the second one does.
        result = self.one([("N.C", "TabTabGo.Messaging.A/X.cs", [("Foo", "()", 1)])], sources=["/_/", "/r/src/"], package="TabTabGo.Messaging.A")
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertRegex(result.stdout, r"TabTabGo\.Messaging\.A\s+1/1")

    def test_a_src_class_that_resolves_under_no_src_folder_fails_instead_of_being_skipped(self):
        result = self.one([("N.C", "TabTabGo.Messaging.A/X.cs", [("Foo", "()", 1)])], sources=["/_/", "/r/"], package="TabTabGo.Messaging.A")
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("TabTabGo.Messaging.A/X.cs of TabTabGo.Messaging.A resolves under no src/ folder", result.stdout)

    def test_a_method_without_hits_fails_and_is_named(self):
        result = self.one([("N.C", self.A, [("Foo", "(System.String)", 0), ("Bar", "()", 1)])], args=("--line", "0"))
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("no unit test: N.C::Foo(System.String)", result.stdout)
        self.assertIn("1 method(s) without a unit test", result.stdout)

    def test_a_state_machine_with_hits_covers_its_method_and_an_unhit_one_is_named_after_its_method(self):
        result = self.one([("N.C/&lt;Foo&gt;d__3", self.A, [("MoveNext", "()", 2)]),
                           ("N.C/&lt;Bar&gt;d__4`1", self.A, [("MoveNext", "()", 0)])], args=("--line", "0"))
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertNotIn("N.C::Foo", result.stdout)
        self.assertIn("no unit test: N.C::Bar [<Bar>d__4`1]", result.stdout)

    def test_unhit_lambdas_and_closures_do_not_fail(self):
        result = self.one([("N.C", self.A, [("Foo", "()", 1), ("&lt;Foo&gt;b__3_0", "()", 0)]),
                           ("N.C/&lt;&gt;c", self.A, [("&lt;Foo&gt;b__3_1", "(System.Int32)", 0), (".cctor", "()", 0)]),
                           ("N.C/&lt;&gt;c__DisplayClass3_0", self.A, [("&lt;Foo&gt;b__0", "()", 0)]),
                           ("N.C/&lt;&gt;c/&lt;&lt;Foo&gt;b__3_2&gt;d", self.A, [("MoveNext", "()", 0)])], args=("--line", "0", "--branch", "0"))
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("1/1 with a unit test, 0 without", result.stdout)

    def test_an_unhit_local_function_static_constructor_or_async_local_function_fails(self):
        # G4: hand-written code with a compiler-generated name still needs a unit test.
        result = self.one([("N.C", self.A, [("Foo", "()", 1), ("&lt;Foo&gt;g__Local|3_0", "()", 0), (".cctor", "()", 0)]),
                           ("N.C/&lt;&lt;Foo&gt;g__Later|3_1&gt;d", self.A, [("MoveNext", "()", 0)])], args=("--line", "0"))
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("no unit test: N.C::<Foo>g__Local|3_0()", result.stdout)
        self.assertIn("no unit test: N.C::.cctor()", result.stdout)
        self.assertIn("no unit test: N.C::<Foo>g__Later|3_1 [<<Foo>g__Later|3_1>d]", result.stdout)
        self.assertIn("3 method(s) without a unit test", result.stdout)

    def test_a_closure_class_at_any_level_is_machinery(self):
        # G5: every segment is checked, the top-level one included.
        result = self.one([("&lt;&gt;c", self.A, [("Foo", "()", 1), ("&lt;Bar&gt;b__0_0", "()", 0)])], args=("--line", "0"))
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("0/0 with a unit test", result.stdout)

    def test_the_build_runs_the_unit_tier_gate(self):
        action = self.ACTION.read_text()
        self.assertIn("name: Coverage gate (unit tier, line 85 / branch 75, every method)", action)
        self.assertIn("python3 scripts/coverage-gate.py ", action)


class PrintFailuresTests(unittest.TestCase):
    def test_failed_tests_are_listed_with_their_first_detail_line(self):
        import print_failures as pf
        log = "\x1b[31mfailed Ns.Cls.Method(input: 1) (12ms)\x1b[0m\n  Assert.Equal() Failure\n  at x\npassed Ns.Cls.Other (1ms)\n    Ns.Cls.Old [FAIL]\n      boom\n"
        self.assertEqual([("Ns.Cls.Method(input: 1)", "Assert.Equal() Failure"), ("Ns.Cls.Old", "boom")], pf.failures(log))

    def test_a_clean_log_lists_nothing(self):
        import print_failures as pf
        self.assertEqual([], pf.failures("passed A (1ms)\ntotal: 3\n"))

    def test_the_action_captures_the_whole_output_and_prints_names_on_failure(self):
        action = (Path(__file__).parent.parent / "actions" / "build-test" / "action.yml").read_text()
        self.assertIn("tee test-output.txt", action)
        self.assertIn("set -o pipefail", action)
        self.assertIn("print_failures.py test-output.txt", action)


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

    def test_stable_environment_publish_fails_closed(self):
        self.assertIn("vars.STABLE_PUBLISH_MODE == 'environment'", self.text)
        self.assertNotIn("STABLE_PUBLISH_MODE != 'dispatch'", self.text)

    def test_dispatch_allowed_from_master_or_release_branches_only(self):
        self.assertIn("refs/heads/master | refs/heads/releases/v*", self.text)
        self.assertIn("exit 1", self.text)

    def test_tfm_and_core_range_come_from_the_guard_not_the_workflow(self):
        self.assertNotIn("net10.0", self.text)
        self.assertNotIn("[10.0.0, 11.0.0)", self.text)
        self.assertIn("steps.guard.outputs.tfm", self.text)
        self.assertIn("needs.guard.outputs.core_range", self.text)

    def test_release_build_requires_locked_restore(self):
        action = (Path(__file__).parent.parent / "actions" / "build-test" / "action.yml").read_text()
        self.assertIn("require_lock_files.py", action)

    def test_restore_is_always_locked_and_there_is_no_unlocked_fallback(self):
        for name in ("actions/build-test/action.yml", "workflows/release.yml", "workflows/ci.yml"):
            text = (Path(__file__).parent.parent / name).read_text()
            self.assertNotIn("dotnet restore TabTabGo.Messaging.sln\n", text, name)
            self.assertNotIn("elif ls", text, name)
        action = (Path(__file__).parent.parent / "actions" / "build-test" / "action.yml").read_text()
        self.assertIn("dotnet restore TabTabGo.Messaging.sln --locked-mode", action)

    def test_release_runs_the_not_published_check_before_the_push(self):
        self.assertIn("check_not_published.py", self.text)
        self.assertLess(self.text.index("check_not_published.py"), self.text.index("dotnet nuget push"))

    def test_build_runs_apicompat_coverage_gate_and_the_pinned_tool(self):
        action = (Path(__file__).parent.parent / "actions" / "build-test" / "action.yml").read_text()
        for needle in ("dotnet tool restore", "scripts/apicompat.py", "scripts/coverage-gate.py", "-warnaserror"):
            self.assertIn(needle, action)

    def test_apicompat_runs_last_after_the_coverage_gate_and_the_audit(self):
        # R114: an unpinned baseline fails ApiCompat; it must not hide the tests, the gate or the audit.
        action = (Path(__file__).parent.parent / "actions" / "build-test" / "action.yml").read_text()
        apicompat = action.index("python3 scripts/apicompat.py")
        self.assertLess(action.index("python3 scripts/coverage-gate.py"), apicompat)
        self.assertLess(action.index("check_packages.py"), apicompat)
        self.assertEqual(action.rindex("- name:"), action.rindex("- name: API compatibility"))

    def test_no_pipeline_into_grep_q(self):
        import re
        for name in ("actions/build-test/action.yml", "workflows/release.yml", "workflows/ci.yml"):
            text = (Path(__file__).parent.parent / name).read_text()
            self.assertIsNone(re.search(r"\|\s*grep\s+-\w*q", text), name)

    def test_tool_manifest_pins_an_exact_version_without_roll_forward(self):
        tools = json.loads((Path(__file__).parent.parent.parent / ".config" / "dotnet-tools.json").read_text())["tools"]
        for name, tool in tools.items():
            self.assertRegex(tool["version"], r"^\d+\.\d+\.\d+$", name)
            self.assertIs(tool.get("rollForward"), False, name)

    def test_publish_fails_closed_when_the_trusted_login_returns_no_key(self):
        # No silent fallback to the long-lived NUGET_KEY: the key is chosen in the shell and an empty choice stops the job.
        self.assertNotIn("steps.login.outputs.NUGET_API_KEY || secrets.NUGET_KEY", self.text)
        self.assertEqual(2, self.text.count("no NuGet API key"))
        self.assertEqual(2, self.text.count("TRUSTED_KEY: ${{ steps.login.outputs.NUGET_API_KEY }}"))

    def job(self, name):
        """The text of one top-level job of release.yml (up to the next job, or the end)."""
        import re
        m = re.search(rf"^  {re.escape(name)}:\n(.*?)(?=^  [a-z][a-z-]*:\n|\Z)", self.text, re.M | re.S)
        self.assertIsNotNone(m, name)
        return m.group(1)

    def test_dispatch_cannot_bypass_the_reviewer_gated_environment(self):
        dispatch = self.job("publish-stable-dispatch")
        self.assertIn("vars.STABLE_PUBLISH_MODE != 'environment'", dispatch.split("runs-on:")[0])
        self.assertIn("github.event_name == 'workflow_dispatch'", dispatch.split("runs-on:")[0])
        # The two stable paths are exclusive: environment mode runs publish-stable only, any other value runs the dispatch only.
        self.assertIn("vars.STABLE_PUBLISH_MODE == 'environment'", self.job("publish-stable").split("runs-on:")[0])

    def test_release_workflow_has_no_prerelease_publish_path(self):
        for needle in ("publish-prerelease", "nuget-prerelease", "--prerelease"):
            self.assertNotIn(needle, self.text)

    def test_publish_jobs_checkout_before_download_or_download_outside_the_workspace(self):
        stable = self.job("publish-stable")
        self.assertLess(stable.index("actions/checkout@"), stable.index("actions/download-artifact@"))
        dispatch = self.job("publish-stable-dispatch")
        self.assertIn('--dir "${RUNNER_TEMP}/artifacts"', dispatch)

    def test_privileged_jobs_use_the_validated_sha_and_recheck_the_tag(self):
        self.assertIn("sha: ${{ steps.sha.outputs.sha }}", self.job("guard"))
        stable = self.job("publish-stable")
        self.assertIn("ref: ${{ needs.guard.outputs.sha }}", stable)
        self.assertNotIn("refs/tags", stable.split("- name: The tag must still point")[0])
        for name in ("publish-stable", "publish-stable-dispatch"):
            job = self.job(name)
            self.assertEqual(2, job.count("- name: The tag must still point"), name)
            self.assertIn("commits/refs/tags/${TAG}", job)
            self.assertLess(job.index("- name: The tag must still point"), job.index("dotnet nuget push"), name)
            release = job[job.index("gh release create"):]
            self.assertIn("--verify-tag", release.split("\n")[0], name)
            self.assertLess(job.rindex("- name: The tag must still point"), job.index("gh release create"), name)

    def test_dispatch_validates_with_the_scripts_of_the_dispatch_ref_not_of_the_tag(self):
        dispatch = self.job("publish-stable-dispatch")
        self.assertLess(dispatch.index("cp -R .github/scripts"), dispatch.index("git checkout --detach"))
        for script in ("release_guard.py", "inspect_packages.py", "check_not_published.py"):
            self.assertIn(f"trusted-scripts/{script}", dispatch)
            self.assertNotIn(f".github/scripts/{script}", dispatch)

    def test_no_checkout_keeps_its_credentials(self):
        for name in ("workflows/release.yml", "workflows/ci.yml"):
            lines = (Path(__file__).parent.parent / name).read_text().splitlines()
            for i, line in enumerate(lines):
                if "actions/checkout@" in line:
                    self.assertIn("persist-credentials: false", "\n".join(lines[i:i + 6]), f"{name}:{i + 1}")

    # The fields `gh run list --json` accepts (gh 2.x). An unknown field fails the call at run time ("Unknown JSON field"), which on the
    # dispatch path means the stable publish can never run, so the field lists are checked here.
    GH_RUN_LIST_FIELDS = {"attempt", "conclusion", "createdAt", "databaseId", "displayTitle", "event", "headBranch", "headSha", "name",
                          "number", "startedAt", "status", "updatedAt", "url", "workflowDatabaseId", "workflowName"}

    def test_gh_run_list_json_fields_are_all_known(self):
        import re
        for name in ("workflows/release.yml", "workflows/ci.yml", "actions/build-test/action.yml"):
            text = (Path(__file__).parent.parent / name).read_text()
            found = re.findall(r"--json\s+([A-Za-z,]+)", text)
            for fields in found:
                unknown = set(fields.split(",")) - self.GH_RUN_LIST_FIELDS
                self.assertEqual(set(), unknown, f"{name}: {unknown}")
            if name == "workflows/release.yml":
                self.assertTrue(found, "the dispatch job lists runs with --json")

    def test_dispatch_selects_the_tag_run_by_workflow_name_not_path(self):
        dispatch = self.job("publish-stable-dispatch")
        self.assertNotIn("path", dispatch.split("--json")[1].split("\n")[0])
        self.assertIn('.workflowName == \\"release\\"', dispatch)

    def test_every_push_names_the_nuget_source(self):
        for line in self.text.splitlines():
            if "dotnet nuget push" in line:
                self.assertIn("--source https://api.nuget.org/v3/index.json", line)

    def test_dispatch_pushes_from_outside_the_workspace_with_the_trusted_sdk(self):
        dispatch = self.job("publish-stable-dispatch")
        self.assertIn('--dir "${RUNNER_TEMP}/artifacts"', dispatch)
        self.assertLess(dispatch.index('cd "${RUNNER_TEMP}/artifacts"'), dispatch.index("dotnet nuget push"))
        self.assertNotIn("artifacts/*.nupkg", dispatch)
        # setup-dotnet reads global.json: it must run on the dispatch ref, before the tag is checked out.
        self.assertLess(dispatch.index("actions/setup-dotnet@"), dispatch.index("git checkout --detach"))

    def test_every_action_is_pinned_by_sha(self):
        import re
        for line in self.text.splitlines():
            m = re.search(r"uses:\s+(\S+)@(\S+)", line)
            if m and not m.group(1).startswith("./"):
                self.assertRegex(m.group(2), r"^[0-9a-f]{40}$", line)


class CiSecretScanTests(unittest.TestCase):
    """The pull-request pipeline must keep its secret scan (R31): first step, pinned CLI image, fails the job on a finding."""
    text = (Path(__file__).parent.parent / "workflows" / "ci.yml").read_text()

    def test_secret_scan_step_is_present_and_fails_closed(self):
        self.assertIn("name: Secret scan (working tree)", self.text)
        self.assertRegex(self.text, r"ghcr\.io/gitleaks/gitleaks:v[0-9.]+@sha256:[0-9a-f]{64}")
        self.assertIn("detect --source /repo --no-git --redact --no-banner --exit-code 1", self.text)

    def test_secret_scan_runs_before_the_build(self):
        self.assertLess(self.text.index("Secret scan (working tree)"), self.text.index("uses: ./.github/actions/build-test"))


if __name__ == "__main__":
    unittest.main()
