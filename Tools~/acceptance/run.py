#!/usr/bin/env python3
"""Run a real, licensed Unity Editor against a fresh clone of a blank VCC Worlds template."""
import argparse
import hashlib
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
    "LocateRejectsForeignScenesAndMovedOrDestroyedObjects",
    "TextMeshSuppliesGeometryWithoutMeshFilter_OrdinaryRendererStillWarns",
    "MeshFilterExcludedFromBuild_DoesNotSupplyTriangleInventoryOrGeometry",
}


def check(condition, message):
    if not condition:
        raise ValueError(message)


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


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


def verify_scan(parent, red):
    reports = list(parent.glob("WorldCheck-*/report.json"))
    check(len(reports) == 1, "Expected one new report in " + str(parent))
    report = read_json(reports[0])
    name = "WorldCheckRed" if red else "WorldCheckGreen"
    check(report["schema"] == "worldcheck/1" and report["platform"] == "PC" and report["scene"] == name,
          "Unexpected report identity")
    findings = report["findings"]
    ids = {f["id"] for f in findings}
    blockers = {f["id"] for f in findings if f["blocking"]}
    check(({"WC001", "WC010"} <= ids and blockers == {"WC001"}) if red
          else (not {"WC001", "WC002", "WC010"}.intersection(ids) and not blockers),
          "Missing/incorrect finding or blocker transition")
    check(name in reports[0].with_name("report.html").read_text(encoding="utf-8"),
          "Expected a matching HTML report")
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
    xml = out / "editmode.xml"
    execute("editmode", ["-runTests", "-testPlatform", "EditMode", "-assemblyNames", ASSEMBLY,
                          "-testResults", xml])
    count = verify_xml(xml)
    scans = {}
    for red in [True, False]:
        label = "red" if red else "green"
        scene = "Assets/WorldCheck" + label.capitalize() + ".unity"
        dest = out / (label + "-reports")
        execute(label, ["-executeMethod", "WorldCheck.Editor.Batch.Run", "-wcScene", scene,
                        "-wcPlatform", "PC", "-wcOutput", dest], 1 if red else 0)
        scans[label] = verify_scan(dest, red)
    # A compilation/licensing failure must not be mistaken for Batch's expected exit.
    execute("invalid", ["-executeMethod", "WorldCheck.Editor.Batch.Run", "-wcScene",
                        "Assets/DoesNotExist.unity", "-wcOutput", out / "invalid-reports"], 2)
    bad_log = (out / "invalid.log").read_text(encoding="utf-8", errors="replace")
    check("WorldCheck could not complete:" in bad_log and not (out / "invalid-reports").exists(),
          "Invalid-input case did not reach the expected no-report error path")
    digest = hashlib.sha256(package.read_bytes()).hexdigest()
    summary = dict(environment=identity, package_sha256=digest, editmode_passed=count,
                   scan_findings=scans, invalid_input_exit=2, inspector_gui="manual, not run")
    write_json(out / "summary.json", summary)
    print(f"PASS: {count} EditMode cases; red/green/invalid batch controls. See {out / 'summary.json'}")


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
        print("NOT VERIFIED: " + str(exc), file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
