"""Prepare or verify a local WorldCheck VPM preview. No upload or network access."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import stat
import subprocess
from urllib.parse import unquote, urlsplit
import zipfile

import pack

REPO_ID = "com.pasukalu.worldcheck.preview"
PACKAGE_ID = "com.pasukalu.worldcheck"


def base_url(value):
    if (any(ord(c) <= 32 or ord(c) >= 127 for c in value)
            or any(c in value for c in "\\?#")
            or re.search(r"%(?![A-Fa-f0-9]{2})", value)):
        raise ValueError("Supply an encoded URL without control characters, spaces, query or fragment.")
    base = value.rstrip("/")
    uri = urlsplit(base)
    local = uri.hostname in ("127.0.0.1", "localhost", "::1")
    if (not uri.hostname or not re.fullmatch(
            r"(?:[A-Za-z0-9._-]+|\[[0-9A-Fa-f:.]+\])(?::[0-9]+)?", uri.netloc)
            or (uri.scheme != "https" and not (local and uri.scheme == "http"))
            or uri.username is not None or uri.password is not None
            or uri.netloc.endswith(":") or uri.port == 0):
        raise ValueError("Supply an HTTPS directory URL (HTTP is allowed only on localhost).")
    # Avoid ambiguous path normalization; URL consumers must resolve the same directory.
    if any(part in (".", "..") or "/" in part or "\\" in part or any(ord(c) < 32 for c in part)
           for part in map(unquote, uri.path.split("/"))):
        raise ValueError("Supply an unambiguous directory path without dot or encoded separator segments.")
    return base


def preview_version(source_version, number):
    match = re.fullmatch(r"((?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){2})(?:-preview\.([1-9][0-9]*))?",
                         source_version)
    if not match:
        raise ValueError("Expected a numeric WorldCheck version or a -preview.N source version.")
    minimum = int(match.group(2) or 1)
    number = minimum if number is None else number
    if number < minimum:
        raise ValueError("Preview number must be positive and not precede the source preview.")
    return f"{match.group(1)}-preview.{number}"


def prepare(base, number):
    base = base_url(base)
    files = pack.package_files()
    manifest = pack.read_json(files["package.json"])
    if manifest["name"] != PACKAGE_ID:
        raise ValueError("Expected the WorldCheck package.")
    version = preview_version(pack.package_version(manifest), number)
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
    index = out / "index.json"
    for path in (asset, index):
        if path.is_symlink() or not path.is_file():
            raise ValueError(f"Expected a regular preview file: {path}")
    sha = hashlib.sha256(asset.read_bytes()).hexdigest()
    if pack.read_json(index.read_bytes()) != listing(base, manifest, sha):
        raise ValueError("VPM index metadata or zipSHA256 does not match.")
    with zipfile.ZipFile(asset) as archive:
        names = archive.namelist()
        if len(names) != len(files) or set(names) != set(files):
            raise ValueError("ZIP file set differs from the public package set.")
        for info in archive.infolist():
            path = info.filename
            if (info.orig_filename != path or info.create_system != 3
                    or stat.S_IFMT(info.external_attr >> 16) != stat.S_IFREG or info.is_dir()):
                raise ValueError(f"Not an ordinary generated ZIP file entry: {path}")
            if archive.read(info) != files[path]:
                raise ValueError(f"ZIP contents differ from source: {path}")
    return name, sha


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "verify"))
    parser.add_argument("directory", type=Path)
    parser.add_argument("--base-url", required=True,
                        help="Directory that will serve index.json and the ZIP; nothing is published.")
    parser.add_argument("--preview", type=int,
                        help="Preview number (default: source preview number, otherwise 1).")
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
            with pack.atomic_output(out / "index.json") as index:
                index.write_bytes(json_bytes(listing(args.base_url, manifest, sha)))
        name, sha = verify(out, args.base_url, args.preview)
    except (ValueError, OSError, KeyError, subprocess.CalledProcessError, zipfile.BadZipFile) as exc:
        parser.exit(1, f"VPM preview failed: {exc}\n")
    print(f"Verified {name}: {sha}")


if __name__ == "__main__":
    main()
