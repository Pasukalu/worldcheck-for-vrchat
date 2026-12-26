#!/usr/bin/env python3
"""Host checks only: no Unity, VRChat SDK, credentials, service, or real worlds.

Run from a Git checkout with Python 3.9+ and an installed .NET SDK.
CI selects SDK 10; --sdk-major 8 can reproduce with the tested .NET 8 SDK.
No NuGet dependencies are installed by these fixtures.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[2]
TOOLS = ROOT / "Tools~"


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def run(cmd, **kwargs):
    command = list(map(str, cmd))
    print(">", subprocess.list2cmdline(command), flush=True)
    subprocess.run(command, check=True, **kwargs)


def python(*args, **kwargs):
    run([sys.executable, "-B", *args], cwd=ROOT, **kwargs)


def regression_and_pack(work):
    python(TOOLS / "acceptance" / "test_runner.py")
    python(TOOLS / "vpm_test.py")
    python(TOOLS / "acceptance" / "start.py", "--help")
    outputs = [work / "first pack", work / "second pack"]
    for out in outputs:
        python(TOOLS / "pack.py", out)

    names = sorted(p.name for p in outputs[0].iterdir())
    require(len(names) == 2 and {Path(n).suffix for n in names} == {".zip", ".tgz"},
            "Expected one ZIP and one TGZ")
    for name in names:
        require((outputs[0] / name).read_bytes() == (outputs[1] / name).read_bytes(),
                "Repeated archives differ: " + name)

    zpath, = outputs[0].glob("*.zip")
    tpath, = outputs[0].glob("*.tgz")
    with zipfile.ZipFile(zpath) as z, tarfile.open(tpath, "r:gz") as t:
        all_names = z.namelist()
        require(len(all_names) == len(set(all_names)), "Duplicate ZIP path")
        files = {n: z.read(n) for n in all_names}
        members = t.getmembers()
        require(all(m.isfile() and m.name.startswith("package/") for m in members),
                "Unexpected tar entry")
        tnames = [m.name[8:] for m in members]
        require(len(tnames) == len(set(tnames)), "Duplicate tar path")
        require(files == {n: t.extractfile("package/" + n).read() for n in tnames},
                "ZIP and TGZ must contain identical package files")
    for name, data in files.items():
        require(not name.startswith((".", "Assets/", "Library/", "UserSettings/", "Tools~/acceptance/"))
                and Path(name).suffix.lower() not in {".dll", ".unity", ".ulf", ".unitylicense"},
                "Unexpected packaged path: " + name)
        require((ROOT / name).read_bytes() == data, "Archive does not match checkout: " + name)
    tests = sorted((ROOT / "Tests" / "Editor").glob("*.cs"))
    methods = set()
    for test in tests:
        path = test.relative_to(ROOT).as_posix()
        require(path in files and path + ".meta" in files, "Missing EditMode test or metadata: " + path)
        methods.update(re.findall(r"\[Test\]\s+public void (\w+)", test.read_text(encoding="utf-8-sig")))
    sys.path.insert(0, str(TOOLS / "acceptance"))
    import run as acceptance
    require(acceptance.BASELINE == methods, "Update the acceptance baseline to match every named packaged EditMode fixture")
    guids = [re.search(r"^guid: ([0-9a-f]{32})$", data.decode(), re.MULTILINE).group(1)
             for path, data in files.items() if path.endswith(".meta")]
    require(len(guids) == len(set(guids)), "Duplicate Unity GUID")
    print(f"{len(files)} package files; {len(methods)} named Editor cases (source only); deterministic local archive pair")
    return sorted(methods), hashlib.sha256(tpath.read_bytes()).hexdigest()


def select_sdk(work, major):
    listed = subprocess.check_output(["dotnet", "--list-sdks"], text=True)
    # Pin the installed stable patch for this test's restore/build/run invocations.
    versions = [tuple(map(int, m.groups()))
                for m in re.finditer(r"^(\d+)\.(\d+)\.(\d+) \[", listed, re.MULTILINE)
                if int(m.group(1)) == major]
    require(versions, f"Install a stable .NET {major} SDK")
    sdk = ".".join(map(str, max(versions)))
    (work / "global.json").write_text(json.dumps(
        {"sdk": {"version": sdk, "rollForward": "disable"}}), encoding="utf-8")
    # The target frameworks are supplied by the SDK; all C# sources are local.
    # Clearing package sources prevents an accidental network restore.
    (work / "NuGet.Config").write_text(
        '<?xml version="1.0" encoding="utf-8"?><configuration><packageSources><clear /></packageSources></configuration>',
        encoding="utf-8")
    actual = subprocess.check_output(["dotnet", "--version"], cwd=work, text=True).strip()
    require(actual == sdk, f"SDK resolution did not honor global.json: {actual}")
    print("Using .NET SDK " + sdk)
    return f"net{major}.0"


def build(work, name, sources, tfm):
    project_dir = work / name
    project_dir.mkdir()
    for source in sources:
        shutil.copyfile(source, project_dir / source.name)
    project = project_dir / (name + ".csproj")
    project.write_text(
        f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        f'<TargetFramework>{tfm}</TargetFramework><LangVersion>8.0</LangVersion>'
        f'</PropertyGroup></Project>', encoding="utf-8")
    out = project_dir / "compiled"
    run(["dotnet", "restore", project, "--configfile", work / "NuGet.Config", "--disable-build-servers"], cwd=work)
    run(["dotnet", "build", project, "--no-restore", "--configuration", "Release", "--output", out, "--disable-build-servers"],
        cwd=work)
    return out


def check_core(work, tfm):
    sources = [ROOT / "Editor" / name for name in ("Model.cs", "Output.cs", "ReportJson.cs")]
    sources.append(TOOLS / "CoreFixture.cs")
    output = build(work, "CoreFixture", sources, tfm)
    evidence = work / "core reports"
    run(["dotnet", output / "CoreFixture.dll", evidence], cwd=work)
    python(TOOLS / "report-smoke.py", evidence)


def check_wrapper(work, tfm, methods, expected_digest):
    fake = build(work, "FakeEditor", [Path(__file__).with_name("FakeEditor.cs"),
        *[ROOT / "Editor" / name for name in ("Model.cs", "Output.cs", "ReportJson.cs")]], tfm)
    editor = fake / ("FakeEditor.exe" if os.name == "nt" else "FakeEditor")
    require(editor.is_file(), "Missing simulated Editor launcher")

    # The test harness's template is local synthetic metadata, never an SDK download.
    # Spaces and Unicode in these paths exercise actual argument forwarding.
    template = work / "空白 project"
    (template / "Assets").mkdir(parents=True)
    (template / "ProjectSettings").mkdir()
    for name in ("com.vrchat.worlds", "com.vrchat.base"):
        package = template / "Packages" / name
        package.mkdir(parents=True)
        (package / "package.json").write_text(
            json.dumps({"name": name, "version": "3.10.7"}), encoding="utf-8")
    (template / "Packages" / "manifest.json").write_text('{"dependencies":{}}', encoding="utf-8")

    package_version = json.loads((ROOT / "package.json").read_text(encoding="utf-8"))["version"]
    fixture = work / "simulated test methods.json"
    fixture.write_text(json.dumps({"methods": methods, "packageVersion": package_version}), encoding="utf-8")
    temp = work / "wrapper artifacts"
    temp.mkdir()
    env = dict(os.environ, TMPDIR=str(temp), TEMP=str(temp), TMP=str(temp),
               WC_HOST_FAKE_FIXTURE=str(fixture))
    # A local unpacked SDK need not live under the system dotnet path.
    env.setdefault("DOTNET_ROOT", str(Path(shutil.which("dotnet")).resolve().parent))
    env.pop("WC_HOST_FAKE_OMIT", None)
    cmd = [sys.executable, "-B", str(TOOLS / "acceptance" / "start.py"),
           "--unity", str(editor), "--template", str(template), "--editor-version", "2022.3.22f1",
           "--timeout", "90"]
    run(cmd, cwd=ROOT, env=env)
    evidence, = temp.glob("worldcheck-acceptance-*/run/summary.json")
    summary = json.loads(evidence.read_text(encoding="utf-8"))
    require(summary["readiness"]["syntheticSave"] is True and summary["readiness_attempts"] == 1,
            "Wrapper did not verify simulated scene-template readiness")
    require(summary["editmode_passed"] == len(methods) and summary["package_sha256"] == expected_digest,
            "Wrapper did not exercise the expected cases and archive")
    require("WC001" in summary["scan_findings"]["red"] and "WC010" in summary["scan_findings"]["red"]
            and "WC001" not in summary["scan_findings"]["green"] and summary["invalid_input_exit"] == 2,
            "Wrapper lost the red/green/invalid controls")

    # The real start.py process must propagate failure when the fake launcher omits
    # a required test. A successful shell command alone is not enough.
    import run as acceptance
    env["WC_HOST_FAKE_OMIT"] = sorted(acceptance.BASELINE)[0]
    result = subprocess.run(cmd, cwd=ROOT, env=env, timeout=120, capture_output=True,
                            encoding="utf-8", errors="replace")
    print(result.stdout + result.stderr)
    require(result.returncode == 1 and "Missing baseline tests:" in result.stderr
            and env["WC_HOST_FAKE_OMIT"] in result.stderr,
            "Wrapper masked missing-test failure or failed for an unrelated reason")
    require(list(temp.glob("worldcheck-acceptance-*/run/summary.json")) == [evidence],
            "Failed wrapper run may not produce a success summary")
    print("Full start.py subprocess positive/negative controls passed (SIMULATED EDITOR, NOT UNITY)")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--sdk-major", type=int, default=10, choices=(8, 10))
    ap.add_argument("--python-only", action="store_true",
                    help="Run packaging/VPM/runner tests only; NOT the CI gate")
    args = ap.parse_args()
    with tempfile.TemporaryDirectory(prefix="worldcheck-host-") as directory:
        work = Path(directory).resolve()
        methods, digest = regression_and_pack(work)
        if args.python_only:
            print("Python-only checks passed; no .NET or process-level wrapper smoke")
            return
        tfm = select_sdk(work, args.sdk_major)
        check_core(work, tfm)
        check_wrapper(work, tfm, methods, digest)
    print("Host verification passed. Unity and hardware compatibility remain UNTESTED.")


if __name__ == "__main__":
    main()
