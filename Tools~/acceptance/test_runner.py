"""Host-only regression tests for the runner; the fake executable is not Unity."""
import contextlib
from html import escape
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



def synthetic_report(path, red, version="0.1.0"):
    """Independent fixture; use exact report layout with escaped Unicode/details."""
    name = "WorldCheckRed" if red else "WorldCheckGreen"
    findings = [
        dict(id="WC001", severity="Error", blocking=True, message="Missing descriptor", path=""),
        dict(id="WC010", severity="Warning", blocking=False, message='No mesh <&> "光🌙"',
             path="Synthetic/空 <&>\nline")
    ] if red else []
    report = dict(schema="worldcheck/1", version=version, scene=name, platform="PC", findings=findings,
                  metrics={"triangles": 0}, settings={"platform": "PC"})
    run.write_json(path / "report.json", report)
    html_rows = []
    for f in findings:
        html_rows.append("<li><strong>" + escape(f["severity"]) + " · " + escape(f["id"])
                         + "</strong><br>" + escape(f["message"]) + "<br><small>"
                         + escape(f["path"]) + "</small></li>")
    if not findings:
        html_rows.append("<li>No enabled rule reported an issue.</li>")
    html = ("<main><h1>" + name + "</h1><p>Profile: PC · " + str(len(findings)) +
            " findings · Blocking findings: " + ("present" if red else "none") +
            "</p><ol>" + "".join(html_rows) + "</ol><h2>Inventory</h2><pre>" +
            escape(json.dumps(report["metrics"])) + "</pre><h2>Settings used</h2><pre>" +
            escape(json.dumps(report["settings"])) + "</pre></main>")
    (path / "report.html").write_text(html, encoding="utf-8")
    return html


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
        self.omit_named = self.bad_html = None
        self.omit_case = self.skip = self.same_red = self.bad_version = self.early_exit = False
        self.bad_report_version = self.missing_green = False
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
            self.assertIn(run.GATE_FIXTURE_FLAG, cmd)
            self.assertTrue((project / "Assets/WorldCheckGreen.unity").is_file())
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
            (project / "Assets/WorldCheckRed.unity").write_text("synthetic, not Unity", encoding="utf-8")
            if not self.missing_green:
                (project / "Assets/WorldCheckGreen.unity").write_text("synthetic, not Unity", encoding="utf-8")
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
        html = synthetic_report(report, red or self.same_red, "0.0.0" if self.bad_report_version else "0.1.0")
        if self.bad_html == ("red" if red else "green"):
            (report / "report.html").write_text(html.replace("Profile: PC", "Profile: Android"), encoding="utf-8")
        return subprocess.CompletedProcess(cmd, int(red))

    def test_complete_cli_and_no_template_mutation(self):
        self.assertEqual(self.cli(), 0)
        self.assertEqual(run.read_json(self.out / "summary.json")["editmode_passed"], 22)
        self.assertEqual(len(self.calls), 5)
        self.assertEqual(run.read_json(self.pkgdir / "manifest.json"), {"dependencies": {}})

    def test_absent_case_rejected(self):
        self.omit_case = True
        self.assertEqual(self.cli(), 1)

    def test_missing_new_inspector_case_rejected(self):
        self.omit_named = "LargeResultSetsFilterAndPageWithoutTruncatingTheReport"
        self.assertEqual(self.cli(), 1)

    def test_missing_new_scanner_case_rejected(self):
        self.omit_named = "VisibleFields_TraversesSharedAndCyclicManagedReferencesOncePerHost"
        self.assertEqual(self.cli(), 1)

    def test_missing_gate_case_rejected(self):
        self.omit_named = "Callback_OnlyBlocksKnownSingleWorldErrorsWhenEnabled"
        self.assertEqual(self.cli(), 1)

    def test_missing_prepared_gate_scene_rejected_before_editmode(self):
        self.missing_green = True
        self.assertEqual(self.cli(), 1)
        self.assertEqual(len(self.calls), 1)

    def test_wrong_report_version_rejected(self):
        self.bad_report_version = True
        self.assertEqual(self.cli(), 1)
        self.assertFalse((self.out / "summary.json").exists())

    def test_nonfinite_json_report_rejected(self):
        directory = self.root / "reports"
        path = directory / "WorldCheck-synthetic"
        path.mkdir(parents=True)
        html = synthetic_report(path, True)
        json_path = path / "report.json"
        clean = json_path.read_text(encoding="utf-8")
        # Both independent formats must remain strict JSON, not Python NaN/Infinity constants.
        for literal in ("NaN", "Infinity", "-Infinity"):
            with self.subTest(literal=literal):
                json_path.write_text(clean.replace('"triangles": 0', '"triangles": ' + literal), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "Non-finite JSON"):
                    run.verify_scan(directory, True, "0.1.0")
                json_path.write_text(clean, encoding="utf-8")
                (path / "report.html").write_text(html.replace("&quot;triangles&quot;: 0", "&quot;triangles&quot;: " + literal), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "Non-finite JSON"):
                    run.verify_scan(directory, True, "0.1.0")
                (path / "report.html").write_text(html, encoding="utf-8")

    def test_skipped_sdk_case_rejected(self):
        self.skip = True
        self.assertEqual(self.cli(), 1)

    def test_green_report_still_red_rejected(self):
        self.same_red = True
        self.assertEqual(self.cli(), 1)
        self.assertFalse((self.out / "summary.json").exists())

    def test_inconsistent_html_red_rejected(self):
        self.bad_html = "red"
        self.assertEqual(self.cli(), 1)
        self.assertFalse((self.out / "summary.json").exists())

    def test_inconsistent_html_green_rejected(self):
        self.bad_html = "green"
        self.assertEqual(self.cli(), 1)
        self.assertFalse((self.out / "summary.json").exists())

    def test_html_semantics_match_json_and_reject_mutations(self):
        directory = self.root / "reports"
        path = directory / "WorldCheck-synthetic"
        path.mkdir(parents=True)
        html_file = path / "report.html"
        red = synthetic_report(path, True)
        self.assertEqual(run.verify_scan(directory, True, "0.1.0"), ["WC001", "WC010"])
        mutations = [
            ("Profile: PC", "Profile: Android"),
            ("2 findings", "999 findings"),
            ("findings: present", "findings: none"),
            ("<h1>WorldCheckRed</h1>", "<h1>Wrong</h1><p>WorldCheckRed</p>"),
            ("Error · WC001", "Error · WC002"),
            ("Warning · WC010", "Info · WC010"),
            ("No mesh", "Other message"),
            ("Synthetic/空", "Another path"),
            ("<small>", "<span>"),
            ("<li><strong>Error · WC001</strong><br>Missing descriptor<br><small></small></li>", ""),
            ("triangles", "mismatchedMetric"),
            ("&quot;PC&quot;", "&quot;Android&quot;"),
        ]
        for before, after in mutations:
            with self.subTest(before=before):
                self.assertIn(before, red)
                html_file.write_text(red.replace(before, after), encoding="utf-8")
                with self.assertRaises(ValueError):
                    run.verify_scan(directory, True, "0.1.0")
        green = synthetic_report(path, False)
        self.assertEqual(run.verify_scan(directory, False, "0.1.0"), [])
        for before, after in [("0 findings", "2 findings"), ("findings: none", "findings: present"),
                              ("No enabled rule reported an issue.", "Unexpected finding")]:
            with self.subTest(before=before):
                html_file.write_text(green.replace(before, after), encoding="utf-8")
                with self.assertRaises(ValueError):
                    run.verify_scan(directory, False, "0.1.0")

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
