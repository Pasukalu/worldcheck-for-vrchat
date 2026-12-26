"""Build reproducible package archives from an explicitly scoped Git checkout."""
import argparse
import gzip
import hashlib
import io
import json
from pathlib import Path, PurePosixPath
import subprocess
import tarfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
ROOT_FILES = {"AGENTS.md", "LICENSE", "README.md", "package.json"}
DOCS = {"English.md", "QA-matrix.md", "Rules.md", "Sample-report.html",
        "Verification.md", "Read-a-report.md", "android-budget.json", "Distribution.md",
        "Unity-Acceptance.md"}
TOOLS = {"CoreFixture.cs", "pack.py", "report-smoke.py", "test-core.sh",
         "vpm.py", "vpm_test.py"}


def is_package_path(name):
    # This is a distributable Unity package, not a backup of a project.
    path = PurePosixPath(name.removesuffix(".meta"))
    if path.as_posix() in ROOT_FILES or path.as_posix() in ("Editor", "Tests", "Tests/Editor"):
        return True
    if path.parent == PurePosixPath("Documentation~"):
        return path.name in DOCS
    if path.parent == PurePosixPath("Tools~"):
        return path.name in TOOLS
    if path.parts[:1] == ("Editor",) or path.parts[:2] == ("Tests", "Editor"):
        return path.suffix in {".cs", ".asmdef"} or (name.endswith(".meta") and not path.suffix)
    return False


def package_files():
    if not (ROOT / ".git").exists():
        raise ValueError("Build from a Git checkout so untracked content cannot enter the package.")
    names = subprocess.check_output(
        ["git", "-C", str(ROOT), "ls-files", "-z"]).decode("utf-8").split("\0")
    result = {}
    for name in filter(is_package_path, filter(None, names)):
        p = ROOT / name
        if p.resolve() != p or not p.is_file():
            raise ValueError(f"Not a regular package file: {name}")
        result[name] = p.read_bytes()
    for name in ROOT_FILES:
        if name not in result:
            raise ValueError(f"Missing tracked package file: {name}")
    for name in result:
        if name.endswith(".meta") or any(x.endswith("~") for x in PurePosixPath(name).parts):
            continue
        if name + ".meta" not in result:
            raise ValueError(f"Missing tracked Unity metadata for {name}")
        for parent in PurePosixPath(name).parents:
            if parent != PurePosixPath(".") and str(parent) + ".meta" not in result:
                raise ValueError(f"Missing tracked Unity folder metadata for {parent}")
    return result


def write_zip(path, files):
    with zipfile.ZipFile(path, "w") as archive:
        for name, data in sorted(files.items()):
            entry = zipfile.ZipInfo(name, date_time=(2020, 1, 1, 0, 0, 0))
            entry.compress_type = zipfile.ZIP_DEFLATED
            entry.create_system = 3
            entry.external_attr = (0o100755 if name.endswith(".sh") else 0o100644) << 16
            archive.writestr(entry, data)


def output_dir(destination):
    out = destination.resolve()
    if out == ROOT or ROOT in out.parents:
        raise ValueError("Choose an output directory outside the package.")
    out.mkdir(parents=True, exist_ok=True)
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("destination", type=Path)
    out = output_dir(ap.parse_args().destination)
    files = package_files()
    version = json.loads(files["package.json"])["version"]
    zip_path = out / f"WorldCheck-for-VRChat-{version}.zip"
    tgz_path = out / f"com.pasukalu.worldcheck-{version}.tgz"
    write_zip(zip_path, files)
    with tgz_path.open("wb") as dst, gzip.GzipFile(filename="", mode="wb", fileobj=dst, mtime=0) as gz:
        with tarfile.open(mode="w", fileobj=gz) as archive:
            for name, data in sorted(files.items()):
                entry = tarfile.TarInfo("package/" + name)
                entry.size = len(data)
                entry.mode = 0o755 if name.endswith(".sh") else 0o644
                archive.addfile(entry, io.BytesIO(data))
    for path in (zip_path, tgz_path):
        print(hashlib.sha256(path.read_bytes()).hexdigest(), path.name)


if __name__ == "__main__":
    main()
