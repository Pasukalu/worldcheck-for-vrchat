#!/usr/bin/env python3
"""Build the local WorldCheck tgz and run Unity acceptance in one command."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import tempfile


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--unity", required=True, type=Path, help="Actual Unity executable (not Unity Hub)")
    ap.add_argument("--template", required=True, type=Path, help="Closed, fresh VCC Worlds template")
    ap.add_argument("--editor-version", default="2022.3.22f1", help="Expected Application.unityVersion")
    ap.add_argument("--sdk", default="3.10.7", help="Expected Worlds and Base version")
    ap.add_argument("--timeout", type=int, default=1800, help="Max seconds per Editor invocation")
    a = ap.parse_args()
    if not a.unity.is_file() or not (a.template / "Packages" / "manifest.json").is_file():
        ap.error("Pass an installed Unity executable and a fresh, resolved VCC Worlds template")
    here = Path(__file__).resolve().parent
    repo = here.parents[1]
    if (repo / "Assets").exists() or (repo / "ProjectSettings").exists():
        ap.error("Run from the clean WorldCheck package checkout, not from a map project")
    version = json.loads((repo / "package.json").read_text(encoding="utf-8"))["version"]
    # The package builder refuses outputs inside the source tree. No existing evidence is reused.
    work = Path(tempfile.mkdtemp(prefix="worldcheck-acceptance-"))
    print(f"Acceptance working directory (kept): {work}", flush=True)
    pack = subprocess.run([sys.executable, str(here.parent / "pack.py"), str(work / "packages")])
    if pack.returncode:
        return pack.returncode
    tgz = work / "packages" / ("com.pasukalu.worldcheck-" + version + ".tgz")
    return subprocess.run([
        sys.executable, str(here / "run.py"), "--unity", str(a.unity), "--template", str(a.template),
        "--package", str(tgz), "--output", str(work / "run"), "--editor-version", a.editor_version,
        "--sdk", a.sdk, "--timeout", str(a.timeout),
    ]).returncode


if __name__ == "__main__":
    sys.exit(main())
