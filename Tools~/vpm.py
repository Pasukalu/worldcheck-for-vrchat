"""Prepare or verify a local WorldCheck VPM preview. No upload or network access."""
import argparse
import hashlib
import json
from pathlib import Path
import re
from urllib.parse import urlsplit
import zipfile

import pack

REPO_ID = "com.pasukalu.worldcheck.preview"
PACKAGE_ID = "com.pasukalu.worldcheck"


def base_url(value):
    base = value.rstrip("/")
    uri = urlsplit(base)
    local = uri.hostname in ("127.0.0.1", "localhost", "::1")
    if (not uri.hostname or (uri.scheme != "https" and not (local and uri.scheme == "http"))
            or uri.username is not None or uri.password is not None or uri.query or uri.fragment):
        raise ValueError("Supply an HTTPS directory URL (HTTP is allowed only on localhost).")
    return base


def prepare(base, number):
    base = base_url(base)
    if number < 1:
        raise ValueError("Preview number must be positive.")
    files = pack.package_files()
    manifest = json.loads(files["package.json"])
    if manifest["name"] != PACKAGE_ID or not re.fullmatch(r"(0|[1-9]\d*)(\.(0|[1-9]\d*)){2}", manifest["version"]):
        raise ValueError("Expected the WorldCheck package with a three-part numeric source version.")
    version = f"{manifest['version']}-preview.{number}"
    filename = f"{PACKAGE_ID}-{version}.zip"
    manifest.update(version=version, url=f"{base}/{filename}")
    if not manifest.get("author", {}).get("email") or not manifest.get("displayName"):
        raise ValueError("VPM requires displayName and a package author email.")
    if "zipSHA256" in manifest:
        raise ValueError("zipSHA256 belongs in the listing, not the ZIP.")
    files["package.json"] = json_bytes(manifest)
    return files, manifest, filename


def json_bytes(value):
    return (json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


def listing(base, manifest, sha):
    return {"name": "WorldCheck for VRChat (preview)", "id": REPO_ID,
            "url": base_url(base) + "/index.json", "author": manifest["author"]["name"],
            "packages": {PACKAGE_ID: {"versions": {
                manifest["version"]: dict(manifest, zipSHA256=sha)}}}}


def verify(out, base, number):
    files, manifest, name = prepare(base, number)
    asset = out / name
    sha = hashlib.sha256(asset.read_bytes()).hexdigest()
    if json.loads((out / "index.json").read_bytes()) != listing(base, manifest, sha):
        raise ValueError("VPM index metadata or zipSHA256 does not match.")
    with zipfile.ZipFile(asset) as archive:
        names = archive.namelist()
        if len(names) != len(files) or set(names) != set(files):
            raise ValueError("ZIP file set differs from the public package set.")
        for path, data in files.items():
            if archive.read(path) != data:
                raise ValueError(f"ZIP contents differ from source: {path}")
    return name, sha


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "verify"))
    parser.add_argument("directory", type=Path)
    parser.add_argument("--base-url", required=True,
                        help="Directory that will serve index.json and the ZIP; nothing is published.")
    parser.add_argument("--preview", type=int, default=1)
    args = parser.parse_args()
    try:
        out = args.directory.resolve()
        if args.command == "build":
            out = pack.output_dir(out)
            if any(out.iterdir()):
                raise ValueError("Build into an empty directory; do not overwrite old previews.")
            files, manifest, name = prepare(args.base_url, args.preview)
            pack.write_zip(out / name, files)
            sha = hashlib.sha256((out / name).read_bytes()).hexdigest()
            (out / "index.json").write_bytes(json_bytes(listing(args.base_url, manifest, sha)))
        name, sha = verify(out, args.base_url, args.preview)
    except (ValueError, OSError, KeyError, zipfile.BadZipFile) as exc:
        parser.exit(1, f"VPM preview failed: {exc}\n")
    print(f"Verified {name}: {sha}")


if __name__ == "__main__":
    main()
