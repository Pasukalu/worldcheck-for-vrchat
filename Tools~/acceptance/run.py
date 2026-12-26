#!/usr/bin/env python3
"""Run a real, licensed Unity Editor against a fresh clone of a blank VCC Worlds template."""
import argparse
import hashlib
from html.parser import HTMLParser
import json
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tarfile
from xml.etree import ElementTree as ET

PACKAGE = "com.pasukalu.worldcheck"
ASSEMBLY = "Pasukalu.WorldCheck.Editor.Tests"
GATE_FIXTURE_FLAG = "-wcAcceptanceGateFixture"
BASELINE = {
    "RepeatedCubeCountsInstancesButSharesMaterial_RequestsNoDrawCallOrFrameratePromise",
    "EditorOnlyParent_ExcludesChildRendererAndLight",
    "AndroidAndPcUseDifferentAdvisoriesWithoutChangingEditorTarget",
    "UdonAndObjectSyncInventory_CanFlagBudgetButCannotCertifyNetwork",
    "DeletedPrefabReference_IsDistinctFromExplicitlyEmptyReference",
    "LostScriptGuid_IsReportedByScanner_AndRestoringGuidClearsIt",
    "ActiveDescriptorAndFloor_ClearMissingDescriptorAndSpawnWarnings",
    "DuplicateActiveDescriptor_DetectedThenClearedByRemoval",
    "InvalidSpawnAndRespawnHeight_DetectedAndCorrected",
    "TriggerIsNotSpawnSupport_ButSolidColliderIs",
    "GroundInAnotherLoadedScene_DoesNotSupportInspectedSpawn",
    "NullRendererSlot_IsNotGenericDanglingReference",
    "MissingRenderMeshAndColliderMesh_AreDistinctFromMissingScripts",
    "FiltersDoNotChangeTheFullReportOrItsCounts",
    "DemoEntryOpensOnlyItsOwnUnsavedSceneAndRejectsSecondDemo",
    "InspectorRejectsPrefabPreviewAndPlayingContexts",
    "WarningCsvTrimsBlankEntriesButStillRejectsBlockingAndUnknownIds",
    "LocateRejectsForeignScenesAndMovedOrDestroyedObjects",
    "TextMeshSuppliesGeometryWithoutMeshFilter_OrdinaryRendererStillWarns",
    "MeshFilterExcludedFromBuild_DoesNotSupplyTriangleInventoryOrGeometry",
    "LargeResultSetsFilterAndPageWithoutTruncatingTheReport",
    "VisibleFields_TraversesSharedAndCyclicManagedReferencesOncePerHost",
    "ReportVersionMatchesTheInstalledWorldCheckPackage",
    "BuildGateRequiresAnUnambiguousLoadedAuthoringScene",
    "Callback_OnlyBlocksKnownSingleWorldErrorsWhenEnabled",
}


def check(condition, message):
    if not condition:
        raise ValueError(message)


def parse_json(text):
    def reject_constant(value):
        raise ValueError("Non-finite JSON number: " + value)
    return json.loads(text, parse_constant=reject_constant)


def read_json(path):
    return parse_json(path.read_text(encoding="utf-8-sig"))


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def safe_clone(src, dst):
    # Reject symlinks and Windows junctions rather than following them out of the blank template.
    def guard(directory, names):
        for name in names:
            node = Path(directory) / name
            info = node.lstat()
            check(not stat.S_ISLNK(info.st_mode) and not (
                getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 1024)),
                "Template contains a linked path: " + str(node))
        return []
    guard(src.parent, [src.name])
    shutil.copytree(src, dst, ignore=guard)


def check_sdk_initialization(readiness):
    if readiness.get("missingUdonDefine") is True:
        target = readiness.get("buildTargetGroup") or "the active target"
        raise ValueError(
            "Official Worlds SDK 3.10.7 initialization required: missing UDON define for "
            + target + ". Open the blank Worlds template via VCC and let the SDK initialize, "
            "then close Unity and retry in a new work folder. WorldCheck did not change scripting defines. "
            "See Documentation~/Unity-Acceptance.md for the official isolated-template setup."
        )


def verify_xml(path):
    root = ET.parse(path).getroot()
    suites = [n for n in root.iter("test-suite") if n.get("type") == "Assembly"
              and any(Path(n.get(k, "").replace("\\", "/")).name in (ASSEMBLY, ASSEMBLY + ".dll") for k in ("name", "fullname"))]
    check(len(suites) == 1, "Expected exactly one WorldCheck EditMode assembly")
    cases = list(suites[0].iter("test-case"))
    methods = {case.get("methodname") or case.get("name") for case in cases}
    check(BASELINE.issubset(methods), "Missing baseline tests: " + ", ".join(sorted(BASELINE - methods)))
    check(root.get("result") == "Passed" and all(c.get("result") == "Passed" for c in cases)
          and len(cases) == len(list(root.iter("test-case"))), "Failed/skipped/foreign tests in XML")
    return len(cases)


class ReportMarkup(HTMLParser):
    """Parse the report's known main element, retaining text and ordered children."""
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.main = None
        self.stack = []

    def handle_starttag(self, tag, attrs):
        if tag == "main":
            check(self.main is None and not attrs, "Unexpected HTML main element")
            self.main = (tag, [])
            self.stack.append(self.main)
        elif self.stack:
            check(not attrs, "Unexpected HTML report attributes")
            check(tag in {"h1", "h2", "p", "ol", "li", "strong", "small", "br", "pre"},
                  "Unexpected element in HTML report: " + tag)
            node = (tag, [])
            self.stack[-1][1].append(node)
            if tag != "br":
                self.stack.append(node)

    def handle_endtag(self, tag):
        if self.stack:
            check(self.stack[-1][0] == tag, "Mismatched HTML report tag: " + tag)
            self.stack.pop()

    def handle_data(self, data):
        if self.stack:
            self.stack[-1][1].append(data)


def text_content(children):
    check(all(isinstance(child, str) for child in children), "Unexpected nested markup in report text")
    return "".join(children)


def elements(children, tag):
    return [child[1] for child in children if isinstance(child, tuple) and child[0] == tag]


def verify_html(path, report):
    markup = ReportMarkup()
    markup.feed(path.read_text(encoding="utf-8"))
    markup.close()
    check(markup.main is not None and not markup.stack, "Missing or unfinished HTML main element")
    main = markup.main[1]
    titles = [text_content(x) for x in elements(main, "h1")]
    check(titles == [report["scene"]], "HTML scene heading disagrees with JSON")

    findings = report["findings"]
    blocked = "present" if any(f["blocking"] for f in findings) else "none"
    expected = f'Profile: {report["platform"]} · {len(findings)} findings · Blocking findings: {blocked}'
    summaries = [text_content(x) for x in elements(main, "p")]
    check([p for p in summaries if p.startswith("Profile:")] == [expected],
          "HTML profile/count/blocker summary disagrees with JSON")
    lists = elements(main, "ol")
    check(len(lists) == 1, "Expected exactly one HTML findings list")
    rows = elements(lists[0], "li")
    check(len(rows) == len(lists[0]), "Unexpected content in HTML findings list")
    if not findings:
        check(len(rows) == 1 and text_content(rows[0]) == "No enabled rule reported an issue.",
              "HTML empty findings disagrees with JSON")
    else:
        check(len(rows) == len(findings), "HTML findings count disagrees with JSON")
        for row, finding in zip(rows, findings):
            check(len(row) >= 4 and isinstance(row[0], tuple) and row[0][0] == "strong"
                  and row[1] == ("br", []) and row[-2] == ("br", [])
                  and isinstance(row[-1], tuple) and row[-1][0] == "small", "Malformed HTML finding")
            check(text_content(row[0][1]) == f'{finding["severity"]} · {finding["id"]}'
                  and text_content(row[2:-2]) == finding["message"]
                  and text_content(row[-1][1]) == finding["path"],
                  "HTML rule/severity/message/path disagrees with JSON")
    check([text_content(x) for x in elements(main, "h2")] == ["Inventory", "Settings used"],
          "Missing or reordered HTML inventory/settings headings")
    pre = elements(main, "pre")
    check(len(pre) == 2 and parse_json(text_content(pre[0])) == report["metrics"]
          and parse_json(text_content(pre[1])) == report["settings"], "HTML inventory/settings disagrees with JSON")


def verify_scan(parent, red, expected_version):
    reports = list(parent.glob("WorldCheck-*/report.json"))
    check(len(reports) == 1, "Expected one new report in " + str(parent))
    report = read_json(reports[0])
    name = "WorldCheckRed" if red else "WorldCheckGreen"
    check(report["schema"] == "worldcheck/1" and report["platform"] == "PC" and report["scene"] == name,
          "Unexpected report identity")
    check(report["version"] == expected_version, "Unexpected report version")
    findings = report["findings"]
    check(isinstance(findings, list) and isinstance(report["metrics"], dict)
          and isinstance(report["settings"], dict) and report["settings"]["platform"] == report["platform"],
          "Invalid JSON report findings/inventory/settings")
    for f in findings:
        check(isinstance(f, dict) and all(isinstance(f[k], str) for k in ("id", "severity", "message", "path"))
              and isinstance(f["blocking"], bool) and f["severity"] in ("Error", "Warning", "Info")
              and f["blocking"] == (f["id"] in ("WC001", "WC002")) and f["blocking"] == (f["severity"] == "Error")
              and "instanceId" not in f, "Invalid JSON finding")
    ids = {f["id"] for f in findings}
    blockers = {f["id"] for f in findings if f["blocking"]}
    check(({"WC001", "WC010"} <= ids and blockers == {"WC001"}) if red
          else (not {"WC001", "WC002", "WC010"}.intersection(ids) and not blockers),
          "Missing/incorrect finding or blocker transition")
    verify_html(reports[0].with_name("report.html"), report)
    return sorted(ids)


def invoke(editor, project, output, label, args, expected, timeout):
    log = output / (label + ".log")
    command = [str(editor), "-batchmode", "-nographics", "-projectPath", str(project),
               "-logFile", str(log), *map(str, args)]
    print(label + " ...", flush=True)
    result = subprocess.run(command, timeout=timeout)
    check(result.returncode == expected and log.is_file() and log.stat().st_size,
          f"{label}: exit {result.returncode} (expected {expected}); inspect {log.name}")


def run(args):
    template, out, package, editor = [p.expanduser().resolve() for p in
                                       (args.template, args.output, args.package, args.unity)]
    repo = Path(__file__).resolve().parents[2]
    check(editor.is_file(), "Pass the actual Unity executable, not Hub or an .app folder")
    check(args.timeout > 0, "--timeout must be positive")
    for src in [repo, template]:
        check(out != src and src not in out.parents and out not in src.parents,
              "Choose a new output path disjoint from template and checkout")
    check(not out.exists(), "Refusing to reuse an output folder; choose a new path")
    check(template.is_dir() and (template / "Assets").is_dir(), "Expected a new blank VCC Worlds template")
    for name in ["com.vrchat.worlds", "com.vrchat.base"]:
        p = read_json(template / "Packages" / name / "package.json")
        check(p["name"] == name and p["version"] == args.sdk, f"Template {name} must be {args.sdk}")
    with tarfile.open(package, mode="r:gz") as tf:
        with tf.extractfile("package/package.json") as f:
            pkg = json.load(f)
        check(pkg["name"] == PACKAGE, "The tgz is not WorldCheck")
    out.mkdir(parents=True, exist_ok=False)
    project = out / "project"
    project.mkdir()
    for name in ["Packages", "ProjectSettings"]:
        safe_clone(template / name, project / name)
    pkgs = project / "Packages"
    manifest = read_json(pkgs / "manifest.json")
    deps = manifest["dependencies"]
    check(PACKAGE not in deps and not (pkgs / PACKAGE).exists(), "Use a template without WorldCheck")
    check(not any(isinstance(v, str) and v.startswith("file:") for v in deps.values()),
          "Use the stock VCC template without local file: dependencies")
    tgz_name = "worldcheck-under-test.tgz"
    check(not (pkgs / tgz_name).exists(), "Unexpected pre-existing package artifact")
    shutil.copyfile(package, pkgs / tgz_name)
    deps[PACKAGE] = "file:" + tgz_name
    deps.setdefault("com.unity.test-framework", "1.1.33")
    testables = manifest.setdefault("testables", [])
    if PACKAGE not in testables:
        testables.append(PACKAGE)
    write_json(pkgs / "manifest.json", manifest)
    assets = project / "Assets" / "Editor"
    assets.mkdir(parents=True)
    shutil.copyfile(Path(__file__).with_name("Fixtures.cs.txt"), assets / "WorldCheckAcceptance.cs")

    def execute(label, cmd, expected=0):
        invoke(editor, project, out, label, cmd, expected, args.timeout)

    # Never pass -quit to the asynchronous Unity Test Runner.
    execute("prepare", ["-executeMethod", "WorldCheckAcceptance.Create", "-quit"])
    identity = read_json(project / "worldcheck-environment.json")
    check(identity["unity"] == args.editor_version and identity["worlds"] == args.sdk
          and identity["baseSdk"] == args.sdk and identity["package"] == pkg["version"],
          f"Unexpected actual editor/package versions: {identity}")
    for scene in ("WorldCheckRed", "WorldCheckGreen"):
        check((project / "Assets" / (scene + ".unity")).is_file(),
              "Preparation did not save the synthetic " + scene + " scene")
    # A separate Editor restart verifies that imported SDK scene-template metadata
    # is usable before tests create assets. Retry only this exact transient once.
    ready_marker = project / "worldcheck-ready.json"
    ready_cmd = ["-executeMethod", "WorldCheckAcceptance.Ready", "-quit"]
    execute("ready", ready_cmd)
    readiness = read_json(ready_marker)
    check_sdk_initialization(readiness)
    readiness_attempts = 1
    if (readiness.get("waitingForImport") is True and readiness.get("syntheticSave") is False
            and not readiness.get("pipelineClass")):
        write_json(out / "ready-first.json", readiness)
        ready_marker.unlink()
        execute("ready-retry", ready_cmd)
        readiness = read_json(ready_marker)
        check_sdk_initialization(readiness)
        readiness_attempts = 2
    check(readiness.get("waitingForImport") is False and readiness.get("syntheticSave") is True
          and isinstance(readiness.get("pipelineClass"), str) and bool(readiness["pipelineClass"]),
          "SDK scene-template readiness failed; check ready logs, no tests were started")
    xml = out / "editmode.xml"
    execute("editmode", ["-runTests", "-testPlatform", "EditMode", "-assemblyNames", ASSEMBLY,
                          "-testResults", xml, GATE_FIXTURE_FLAG])
    count = verify_xml(xml)
    scans = {}
    for red in [True, False]:
        label = "red" if red else "green"
        scene = "Assets/WorldCheck" + label.capitalize() + ".unity"
        dest = out / (label + "-reports")
        execute(label, ["-executeMethod", "WorldCheck.Editor.Batch.Run", "-wcScene", scene,
                        "-wcPlatform", "PC", "-wcOutput", dest], 1 if red else 0)
        scans[label] = verify_scan(dest, red, identity["package"])
    # A compilation/licensing failure must not be mistaken for Batch's expected exit.
    execute("invalid", ["-executeMethod", "WorldCheck.Editor.Batch.Run", "-wcScene",
                        "Assets/DoesNotExist.unity", "-wcOutput", out / "invalid-reports"], 2)
    bad_log = (out / "invalid.log").read_text(encoding="utf-8", errors="replace")
    check("WorldCheck could not complete:" in bad_log and not (out / "invalid-reports").exists(),
          "Invalid-input case did not reach the expected no-report error path")
    digest = hashlib.sha256(package.read_bytes()).hexdigest()
    summary = dict(environment=identity, readiness=readiness, readiness_attempts=readiness_attempts,
                   package_sha256=digest, editmode_passed=count,
                   scan_findings=scans, invalid_input_exit=2, inspector_gui="manual, not run")
    write_json(out / "summary.json", summary)
    print(f"PASS: {count} EditMode cases; red/green/invalid batch controls. See {out / 'summary.json'}")


def failure_message(exc, windows):
    message = str(exc)
    # shutil.copytree wraps multiple entry failures in a shutil.Error containing
    # stringified WinErrors. Also handle a direct OSError.winerror.
    path_error = isinstance(exc, OSError) and (
        getattr(exc, "winerror", None) in (3, 206)
        or "[WinError 3]" in message or "[WinError 206]" in message)
    if windows and path_error:
        message += (
            "\nOn Windows these errors can also indicate paths that are too long. "
            "Check that the source path exists. Retry in a new short directory via "
            "start.py --work-root D:\\ (or an existing short writable folder); "
            "when invoking run.py directly, use a fresh short --output path. "
            "If the source template itself is deeply nested, create a new blank Worlds template "
            "at a shorter path. Do not edit the SDK or change system-wide settings; "
            "the failed run directory is not reused."
        )
    return message


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name, hint in [("unity", "Licensed Editor executable"), ("template", "Blank VCC Worlds project"),
                       ("package", "WorldCheck .tgz from pack.py"), ("output", "New run folder")]:
        ap.add_argument("--" + name, type=Path, required=True, help=hint)
    ap.add_argument("--editor-version", default="2022.3.22f1",
                    help="Actual Application.unityVersion expected (c1 is a separate compatibility run)")
    ap.add_argument("--sdk", default="3.10.7", help="Expected Worlds and Base SDK version")
    ap.add_argument("--timeout", type=int, default=1800, help="Max seconds per Unity invocation")
    try:
        run(ap.parse_args())
    except (ValueError, OSError, KeyError, TypeError, tarfile.TarError, ET.ParseError, subprocess.TimeoutExpired) as exc:
        print("NOT VERIFIED: " + failure_message(exc, sys.platform == "win32"), file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
