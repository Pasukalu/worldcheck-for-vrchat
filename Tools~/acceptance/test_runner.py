"""Host-only regression tests for the runner; the fake executable is not Unity."""
import contextlib
from html import escape
import io
import json
import shutil
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest import mock
from xml.etree import ElementTree as ET

import run
import start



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
        self.readiness_pending = 0
        self.readiness_failed = self.readiness_missing = False
        self.readiness_missing_udon = False
        self.ready_calls = 0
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
            self.assertTrue(run.read_json(project / "worldcheck-ready.json")["syntheticSave"])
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
        if method == "WorldCheckAcceptance.Ready":
            self.ready_calls += 1
            self.assertIn("-quit", cmd)
            if not self.readiness_missing:
                waiting = self.ready_calls <= self.readiness_pending
                missing_udon = self.readiness_missing_udon
                run.write_json(project / "worldcheck-ready.json", dict(
                    waitingForImport=waiting and not missing_udon,
                    pipelineClass="" if waiting or missing_udon else "DefaultSceneTemplatePipeline",
                    syntheticSave=not (waiting or missing_udon or self.readiness_failed),
                    missingUdonDefine=missing_udon,
                    buildTargetGroup="Standalone" if missing_udon else ""))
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
        self.assertEqual(run.read_json(self.out / "summary.json")["editmode_passed"], 25)
        self.assertEqual(len(self.calls), 6)
        self.assertEqual(run.read_json(self.out / "summary.json")["readiness_attempts"], 1)
        self.assertEqual(run.read_json(self.pkgdir / "manifest.json"), {"dependencies": {}})

    def test_only_pending_import_restarts_ready_once(self):
        self.readiness_pending = 1
        self.assertEqual(self.cli(), 0)
        self.assertEqual(self.ready_calls, 2)
        self.assertTrue(run.read_json(self.out / "ready-first.json")["waitingForImport"])
        self.assertEqual(run.read_json(self.out / "summary.json")["readiness_attempts"], 2)

    def test_persistent_unready_pipeline_refuses_tests(self):
        self.readiness_pending = 2
        self.assertEqual(self.cli(), 1)
        self.assertEqual(self.ready_calls, 2)
        self.assertFalse(any("-runTests" in cmd for cmd in self.calls))
        self.assertFalse((self.out / "summary.json").exists())

    def test_missing_official_sdk_define_refuses_tests_without_retry(self):
        self.readiness_missing_udon = True
        self.assertEqual(self.cli(), 1)
        self.assertEqual(self.ready_calls, 1)
        self.assertFalse(any("-runTests" in cmd for cmd in self.calls))
        self.assertFalse((self.out / "summary.json").exists())
        with self.assertRaisesRegex(ValueError, "missing UDON define for Standalone"):
            run.check_sdk_initialization(dict(missingUdonDefine=True, buildTargetGroup="Standalone"))

    def test_save_failure_is_not_retried(self):
        self.readiness_failed = True
        self.assertEqual(self.cli(), 1)
        self.assertEqual(self.ready_calls, 1)
        self.assertFalse(any("-runTests" in cmd for cmd in self.calls))

    def test_missing_readiness_marker_is_not_retried(self):
        self.readiness_missing = True
        self.assertEqual(self.cli(), 1)
        self.assertEqual(self.ready_calls, 1)
        self.assertFalse(any("-runTests" in cmd for cmd in self.calls))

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


    def test_windows_copy_path_error_keeps_diagnostics_and_stops(self):
        failure = shutil.Error([("SDK source", "deep SDK target", "[WinError 3] path not found")])
        stderr = io.StringIO()
        with mock.patch.object(run, "safe_clone", side_effect=failure), \
                mock.patch.object(sys, "platform", "win32"), \
                mock.patch.object(sys, "argv", self.args), \
                mock.patch.object(subprocess, "run") as editor, contextlib.redirect_stderr(stderr):
            self.assertEqual(run.main(), 1)
        editor.assert_not_called()
        text = stderr.getvalue()
        self.assertIn("[WinError 3] path not found", text)
        self.assertIn("deep SDK target", text)
        self.assertIn("--work-root", text)
        self.assertIn("--output", text)
        self.assertFalse((self.out / "summary.json").exists())

    def test_path_hint_is_windows_specific_not_all_io_errors(self):
        direct = OSError("path too long")
        direct.winerror = 206
        self.assertIn("--work-root", run.failure_message(direct, windows=True))
        self.assertEqual(str(direct), run.failure_message(direct, windows=False))
        unrelated = OSError("[WinError 32] file in use")
        self.assertEqual(str(unrelated), run.failure_message(unrelated, windows=True))


class WorkRootTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.repo = self.root / "source"
        self.template = self.root / "blank template"
        self.parent = self.root / "short root"
        for path in (self.repo, self.parent, self.template / "Packages"):
            path.mkdir(parents=True)
        (self.template / "Packages" / "manifest.json").write_text('{"dependencies": {}}', encoding="utf-8")

    def test_explicit_root_is_short_unique_and_does_not_reuse_evidence(self):
        first = start.make_workdir(self.parent, self.repo, self.template)
        (first / "evidence").write_text("previous result", encoding="utf-8")
        second = start.make_workdir(self.parent, self.repo, self.template)
        self.assertEqual(first.parent, self.parent)
        self.assertEqual(second.parent, self.parent)
        self.assertTrue(first.name.startswith("wcqa-"))
        self.assertTrue(second.name.startswith("wcqa-"))
        self.assertNotEqual(first, second)
        self.assertEqual((first / "evidence").read_text(encoding="utf-8"), "previous result")
        self.assertEqual(list(second.iterdir()), [])

    def test_default_temp_root_preserves_existing_prefix(self):
        with mock.patch.object(tempfile, "gettempdir", return_value=str(self.parent)):
            work = start.make_workdir(None, self.repo, self.template)
        self.assertEqual(work.parent, self.parent)
        self.assertTrue(work.name.startswith("worldcheck-acceptance-"))

    def test_reject_inside_source_roots_missing_directory_and_regular_file(self):
        child = self.template / "Packages"
        file = self.parent / "not-a-directory"
        file.write_text("untouched", encoding="utf-8")
        for parent in (self.repo, self.template, child, self.parent / "missing", file):
            with self.subTest(parent=parent), self.assertRaises(ValueError):
                start.make_workdir(parent, self.repo, self.template)
        self.assertEqual(list(self.repo.iterdir()), [])
        self.assertEqual(list(child.iterdir()), [child / "manifest.json"])
        self.assertFalse((self.parent / "missing").exists())
        self.assertEqual(file.read_text(encoding="utf-8"), "untouched")

    def test_common_parent_is_allowed(self):
        # A writable drive root may also contain the original repo/template,
        # but a fresh sibling work directory must not touch either.
        work = start.make_workdir(self.root, self.repo, self.template)
        self.assertEqual(work.parent, self.root)
        self.assertNotIn(work, (self.repo, self.template))

    def test_cli_forwards_short_workspace_to_pack_and_run(self):
        argv = [str(start.__file__), "--unity", sys.executable, "--template", str(self.template),
                "--work-root", str(self.parent)]
        with mock.patch.object(sys, "argv", argv), \
                mock.patch.object(subprocess, "run",
                                  side_effect=lambda command: subprocess.CompletedProcess(command, 0)) as invoke, \
                contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(start.main(), 0)
        self.assertEqual(invoke.call_count, 2)
        commands = [call.args[0] for call in invoke.call_args_list]
        pack, acceptance = commands
        work = Path(pack[-1]).parent
        self.assertEqual(work.parent, self.parent)
        self.assertTrue(work.name.startswith("wcqa-"))
        self.assertEqual(Path(acceptance[acceptance.index("--output") + 1]), work / "run")
        self.assertEqual(Path(acceptance[acceptance.index("--package") + 1]).parent, work / "packages")

    def test_cli_rejects_missing_root_before_launch(self):
        missing = self.parent / "missing"
        argv = [str(start.__file__), "--unity", sys.executable, "--template", str(self.template),
                "--work-root", str(missing)]
        with mock.patch.object(sys, "argv", argv), mock.patch.object(subprocess, "run") as invoke, \
                contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(start.main(), 1)
        invoke.assert_not_called()
        self.assertFalse(missing.exists())


if __name__ == "__main__":
    unittest.main()
