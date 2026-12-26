"""Host-only regression tests for the runner; the fake executable is not Unity."""
import contextlib
import io
import json
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest import mock
from xml.etree import ElementTree as ET

import run


class RunnerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.template = self.root / "blank VCC Worlds"
        self.pkgdir = self.template / "Packages"
        self.pkgdir.mkdir(parents=True)
        (self.template / "Assets").mkdir()
        (self.template / "Assets" / "not-to-copy.txt").write_text("not copied")
        (self.template / "ProjectSettings").mkdir()
        for name in ("com.vrchat.worlds", "com.vrchat.base"):
            path = self.pkgdir / name
            path.mkdir()
            run.write_json(path / "package.json", dict(name=name, version="3.10.7"))
        run.write_json(self.pkgdir / "manifest.json", {"dependencies": {}})
        payload = json.dumps({"name": run.PACKAGE, "version": "0.1.0"}).encode()
        self.archive = self.root / "WorldCheck package.tgz"
        with tarfile.open(self.archive, "w:gz") as tf:
            ti = tarfile.TarInfo("package/package.json")
            ti.size = len(payload)
            tf.addfile(ti, io.BytesIO(payload))
        self.out = self.root / "unique evidence"
        self.args = [str(Path(run.__file__).resolve()), "--unity", sys.executable, "--template",
                     str(self.template), "--output", str(self.out), "--package", str(self.archive)]
        self.omit_named = None
        self.omit_case = self.skip = self.same_red = self.bad_version = self.early_exit = False
        self.calls = []

    def cli(self):
        with mock.patch.object(sys, "argv", self.args), mock.patch.object(
                subprocess, "run", side_effect=self.fake_editor), contextlib.redirect_stderr(
                    io.StringIO()), contextlib.redirect_stdout(io.StringIO()):
            return run.main()

    def fake_editor(self, cmd, timeout):
        self.calls.append(cmd)
        value = lambda flag: cmd[cmd.index(flag) + 1]
        log = Path(value("-logFile"))
        log.write_text("stub log", encoding="utf-8")
        project = Path(value("-projectPath"))
        if "-runTests" in cmd:
            self.assertNotIn("-quit", cmd)
            self.assertEqual(value("-assemblyNames"), run.ASSEMBLY)
            self.assertEqual(value("-testPlatform"), "EditMode")
            root = ET.Element("test-run", result="Passed")
            suite = ET.SubElement(root, "test-suite", type="Assembly", name=run.ASSEMBLY + ".dll")
            for i, method in enumerate(sorted(run.BASELINE)):
                if (i or not self.omit_case) and method != self.omit_named:
                    ET.SubElement(suite, "test-case", methodname=method,
                                  result="Skipped" if self.skip and not i else "Passed")
            ET.ElementTree(root).write(value("-testResults"), encoding="utf-8")
            return subprocess.CompletedProcess(cmd, 0)
        method = value("-executeMethod")
        if method == "WorldCheckAcceptance.Create":
            self.assertTrue((project / "Assets/Editor/WorldCheckAcceptance.cs").is_file())
            self.assertFalse((project / "Assets/not-to-copy.txt").exists())
            manifest = run.read_json(project / "Packages/manifest.json")
            self.assertIn(run.PACKAGE, manifest["testables"])
            self.assertEqual(manifest["dependencies"][run.PACKAGE], "file:worldcheck-under-test.tgz")
            self.assertEqual((project / "Packages/worldcheck-under-test.tgz").read_bytes(), self.archive.read_bytes())
            run.write_json(project / "worldcheck-environment.json", dict(
                unity="wrong" if self.bad_version else "2022.3.22f1", worlds="3.10.7",
                baseSdk="3.10.7", package="0.1.0"))
            return subprocess.CompletedProcess(cmd, 0)
        self.assertEqual(method, "WorldCheck.Editor.Batch.Run")
        scene = Path(value("-wcScene")).stem
        if scene == "DoesNotExist":
            log.write_text("WorldCheck could not complete: invalid", encoding="utf-8")
            return subprocess.CompletedProcess(cmd, 2)
        red = scene.endswith("Red")
        if self.early_exit:
            return subprocess.CompletedProcess(cmd, 1)
        report = Path(value("-wcOutput")) / "WorldCheck-fresh"
        report.mkdir(parents=True)
        findings = [dict(id="WC001", blocking=True), dict(id="WC010", blocking=False)] if red or self.same_red else []
        run.write_json(report / "report.json", dict(schema="worldcheck/1", scene=scene, platform="PC", findings=findings))
        (report / "report.html").write_text(scene, encoding="utf-8")
        return subprocess.CompletedProcess(cmd, int(red))

    def test_complete_cli_and_no_template_mutation(self):
        self.assertEqual(self.cli(), 0)
        self.assertEqual(run.read_json(self.out / "summary.json")["editmode_passed"], 17)
        self.assertEqual(len(self.calls), 5)
        self.assertEqual(run.read_json(self.pkgdir / "manifest.json"), {"dependencies": {}})

    def test_absent_case_rejected(self):
        self.omit_case = True
        self.assertEqual(self.cli(), 1)

    def test_missing_new_inspector_case_rejected(self):
        self.omit_named = "LocateRejectsForeignScenesAndMovedOrDestroyedObjects"
        self.assertEqual(self.cli(), 1)

    def test_missing_new_scanner_case_rejected(self):
        self.omit_named = "TextMeshSuppliesGeometryWithoutMeshFilter_OrdinaryRendererStillWarns"
        self.assertEqual(self.cli(), 1)

    def test_skipped_sdk_case_rejected(self):
        self.skip = True
        self.assertEqual(self.cli(), 1)

    def test_green_report_still_red_rejected(self):
        self.same_red = True
        self.assertEqual(self.cli(), 1)
        self.assertFalse((self.out / "summary.json").exists())

    def test_editor_exit_one_without_report_rejected(self):
        self.early_exit = True
        self.assertEqual(self.cli(), 1)

    def test_wrong_actual_editor_rejected(self):
        self.bad_version = True
        self.assertEqual(self.cli(), 1)

    def test_existing_output_rejected(self):
        self.out.mkdir()
        self.assertEqual(self.cli(), 1)
        self.assertEqual(self.calls, [])

    def test_output_inside_source_rejected(self):
        self.args[self.args.index("--output") + 1] = str(self.template / "new")
        self.assertEqual(self.cli(), 1)
        self.assertFalse((self.template / "new").exists())

    def test_foreign_file_dependency_rejected(self):
        run.write_json(self.pkgdir / "manifest.json", {"dependencies": {"x": "file:../../do-not-open"}})
        self.assertEqual(self.cli(), 1)
        self.assertEqual(self.calls, [])


if __name__ == "__main__":
    unittest.main()
