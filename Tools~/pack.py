"""Build reproducible package archives from an explicitly scoped Git checkout."""
import argparse
from contextlib import contextmanager
import gzip
import hashlib
import io
import json
import os
from pathlib import Path, PurePosixPath, PureWindowsPath
import re
import subprocess
import tarfile
import tempfile
import unicodedata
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
    if path.as_posix() in ROOT_FILES or path.as_posix() == 'CHANGELOG.md' or path.as_posix() in ("Editor", "Tests", "Tests/Editor"):
        return True
    if path.parent == PurePosixPath("Documentation~"):
        return path.name in DOCS
    if path.parent == PurePosixPath("Tools~"):
        return path.name in TOOLS
    if path.parts[:1] == ("Editor",) or path.parts[:2] == ("Tests", "Editor"):
        return path.suffix in {".cs", ".asmdef"} or (name.endswith(".meta") and not path.suffix)
    return False


def validate_names(names):
    seen = {}
    for name in names:
        parts = name.split("/")
        for part in parts:
            if (not part or part.startswith(".") or part[-1] in ". "
                    or any(c in '\\:*?"<>|' or ord(c) < 32 for c in part)
                    or PureWindowsPath(part).is_reserved()):
                raise ValueError(f"Non-portable package path: {name}")
        for i in range(1, len(parts) + 1):
            path = "/".join(parts[:i])
            key = unicodedata.normalize("NFC", path).casefold()
            if seen.setdefault(key, path) != path:
                raise ValueError(f"Case or Unicode normalization conflict: {seen[key]} and {path}")


def git(*args):
    return subprocess.check_output(["git", "-C", str(ROOT), *args])


def package_files():
    if not (ROOT / ".git").exists():
        raise ValueError("Build from a Git checkout so untracked content cannot enter the package.")
    records = git("ls-files", "--stage", "-z").decode("utf-8").split("\0")
    selected = {}
    for record in filter(None, records):
        attrs, name = record.split("\t", 1)
        if not is_package_path(name):
            continue
        mode, blob, stage = attrs.split()
        if mode not in ("100644", "100755") or stage != "0":
            raise ValueError(f"Expected a staged regular package file: {name}")
        selected[name] = blob
    validate_names(selected)
    unstaged = set(git("diff", "--no-ext-diff", "--name-only", "-z").decode("utf-8").split("\0"))
    # The staged snapshot is canonical across line-ending and checkout filters.
    # Never silently ship an unstaged report, or make a preview from stale index content.
    dirty = unstaged.intersection(selected)
    if dirty:
        raise ValueError("Unstaged package files; review and stage intended changes first: "
                         + ", ".join(sorted(dirty)))
    result = {name: git("cat-file", "blob", blob) for name, blob in selected.items()}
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


def read_json(data):
    def pairs(items):
        result = {}
        for key, value in items:
            if key in result:
                raise ValueError(f"Duplicate JSON property: {key}")
            result[key] = value
        return result
    return json.loads(data, object_pairs_hook=pairs)


def package_version(manifest):
    version = manifest["version"]
    if not isinstance(version, str) or not re.fullmatch(
            r"(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?"
            r"(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?", version):
        raise ValueError("Expected a safe Semantic Version in package.json.")
    return version


def check_destination(path):
    if path.is_symlink() or (path.exists() and not path.is_file()):
        raise ValueError(f"Output must be a regular file or not exist: {path}")


@contextmanager
def atomic_output(path):
    # Replace the directory entry rather than opening an old artifact for writing.
    # Even an existing hard link cannot be used to overwrite its other target.
    check_destination(path)
    fd, temp_name = tempfile.mkstemp(prefix="." + path.name + ".", dir=path.parent)
    os.close(fd)
    temp = Path(temp_name)
    try:
        yield temp
        check_destination(path)
        temp.replace(path)
    finally:
        temp.unlink(missing_ok=True)


def write_zip(path, files):
    with atomic_output(path) as temp, zipfile.ZipFile(temp, "w") as archive:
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
    version = package_version(read_json(files["package.json"]))
    zip_path = out / f"WorldCheck-for-VRChat-{version}.zip"
    tgz_path = out / f"com.pasukalu.worldcheck-{version}.tgz"
    for path in (zip_path, tgz_path):
        check_destination(path)
    write_zip(zip_path, files)
    with atomic_output(tgz_path) as temp, temp.open("wb") as dst, gzip.GzipFile(filename="", mode="wb", fileobj=dst, mtime=0) as gz:
        with tarfile.open(mode="w", fileobj=gz) as archive:
            for name, data in sorted(files.items()):
                entry = tarfile.TarInfo("package/" + name)
                entry.size = len(data)
                entry.mode = 0o755 if name.endswith(".sh") else 0o644
                archive.addfile(entry, io.BytesIO(data))
    for path in (zip_path, tgz_path):
        print(hashlib.sha256(path.read_bytes()).hexdigest(), path.name)


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError, subprocess.CalledProcessError) as exc:
        raise SystemExit(f"Packaging failed: {exc}") from exc
