"""Tests for the strict-mode derivation and the tool switches of apicompat.py.

Run: python3 -m unittest scripts/test_apicompat_strict.py
"""
import pathlib
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import apicompat  # noqa: E402


class StrictDerivationTests(unittest.TestCase):
    def test_SameMajorMinor_IsStrict(self):
        self.assertTrue(apicompat.is_strict("11.0.1", "11.0.2"))
        self.assertTrue(apicompat.is_strict("11.0.1", "11.0.1"))

    def test_OtherMinorOrMajor_IsNotStrict(self):
        self.assertFalse(apicompat.is_strict("11.0.1", "11.1.0"))
        self.assertFalse(apicompat.is_strict("10.0.1", "11.0.0"))
        self.assertFalse(apicompat.is_strict("11.0.1", "12.0.0"))

    def test_PrereleaseSuffix_DoesNotChangeTheLine(self):
        self.assertTrue(apicompat.is_strict("11.0.1", "11.0.2-rc.1"))

    def test_NotAVersion_Fails(self):
        with self.assertRaises(SystemExit):
            apicompat.is_strict("abc", "11.0.2")

    def test_VersionPrefix_IsReadFromDirectoryBuildProps(self):
        with tempfile.TemporaryDirectory() as tmp:
            pathlib.Path(tmp, "Directory.Build.props").write_text(
                "<Project><PropertyGroup><VersionPrefix>11.0.2</VersionPrefix></PropertyGroup></Project>")

            self.assertEqual("11.0.2", apicompat.current_version(pathlib.Path(tmp)))

    def test_MissingVersionPrefix_Fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            pathlib.Path(tmp, "Directory.Build.props").write_text("<Project />")

            with self.assertRaises(SystemExit):
                apicompat.current_version(pathlib.Path(tmp))

    def test_BaselineAndVersionOfTheRepository_AreOnTheSameLine(self):
        self.assertEqual(apicompat.major_minor(apicompat.BASELINE)[0], apicompat.major_minor(apicompat.current_version())[0])


class ToolSwitchTests(unittest.TestCase):
    def arguments(self, strict):
        with mock.patch.object(apicompat.subprocess, "run") as run:
            apicompat.tool("--left-assembly", "a", strict=strict)
        return run.call_args.args[0]

    def test_Strict_SwitchesStrictModeOnAndOnlyCP0003Off(self):
        command = self.arguments(True)

        self.assertIn("--strict-mode", command)
        self.assertEqual("CP0003", command[command.index("--noWarn") + 1])

    def test_NotStrict_HasNeitherStrictModeNorAnyNoWarn(self):
        command = self.arguments(False)

        self.assertNotIn("--strict-mode", command)
        self.assertNotIn("--noWarn", command)

    def test_CP1002_IsNeverSilenced(self):
        self.assertNotIn("CP1002", pathlib.Path(apicompat.__file__).read_text(encoding="utf-8").split("def tool")[1].split("def dotnet_root")[0])


class StrictRunTests(unittest.TestCase):
    def test_Main_StrictWithASuppressionFile_Fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            compat = pathlib.Path(tmp)
            (compat / "A.suppressions.xml").write_text("<Suppressions />")
            with mock.patch.object(apicompat, "COMPAT", compat), mock.patch.object(apicompat, "PACKAGES", [("A", "A", "net11.0")]), \
                    mock.patch.object(apicompat, "current_version", return_value="11.0.2"), \
                    mock.patch.object(apicompat, "fetch", return_value=compat), \
                    mock.patch.object(apicompat, "paths", return_value=("A", compat, compat)), \
                    mock.patch.object(apicompat, "reference_args", return_value=""), \
                    mock.patch.object(apicompat, "tool") as tool, \
                    mock.patch.object(sys, "argv", ["apicompat.py"]):
                code = apicompat.main()

            self.assertEqual(1, code)
            tool.assert_not_called()

    def test_Main_StrictUpdateWithABreak_FailsAndWritesNothing(self):
        with tempfile.TemporaryDirectory() as tmp:
            compat = pathlib.Path(tmp)
            raw = compat / "A.raw.xml"
            raw.write_text("<Suppressions><Suppression><DiagnosticId>CP0001</DiagnosticId><Target>T:A.B</Target></Suppression></Suppressions>")
            result = mock.Mock(returncode=0, stdout="", stderr="")
            with mock.patch.object(apicompat, "COMPAT", compat), mock.patch.object(apicompat, "CACHE", compat), \
                    mock.patch.object(apicompat, "PACKAGES", [("A", "A", "net11.0")]), \
                    mock.patch.object(apicompat, "current_version", return_value="11.0.2"), \
                    mock.patch.object(apicompat, "fetch", return_value=compat), \
                    mock.patch.object(apicompat, "paths", return_value=("A", compat, compat)), \
                    mock.patch.object(apicompat, "reference_args", return_value=""), \
                    mock.patch.object(apicompat, "tool", return_value=result), \
                    mock.patch.object(sys, "argv", ["apicompat.py", "--update"]):
                code = apicompat.main()

            self.assertEqual(1, code)
            self.assertFalse((compat / "A.suppressions.xml").exists())


if __name__ == "__main__":
    unittest.main()
