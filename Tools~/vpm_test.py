"""Exercise the public VPM CLI. Uses temporary output; no network or Unity required."""
import hashlib
import os
import shutil
import stat
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile

HERE = Path(__file__).resolve().parent
BASE = "http://127.0.0.1:8765"


class PreviewTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.out = Path(temp.name) / "preview"

    def run_cli(self, action, out=None, url=BASE, ok=True, scripts=HERE, preview=None):
        cmd = [sys.executable, str(scripts / "vpm.py"), action, str(out or self.out), "--base-url", url]
        if preview is not None:
            cmd.extend(("--preview", str(preview)))
        result = subprocess.run(cmd, capture_output=True, text=True)
        self.assertEqual(result.returncode == 0, ok, result.stderr + result.stdout)

    def checkout(self):
        # Never alter the maintainer's checkout to reproduce dirty-source behavior.
        checkout = self.out.parent / "checkout"
        subprocess.run(["git", "clone", "--quiet", "--no-local", str(HERE.parent),
                        str(checkout)], check=True)
        scripts = checkout / "Tools~"
        for name in ("pack.py", "vpm.py", "vpm_test.py"):
            shutil.copyfile(HERE / name, scripts / name)
        subprocess.run(["git", "-C", str(checkout), "add", "Tools~"], check=True)
        return checkout

    def rehash_index(self, asset):
        path = self.out / "index.json"
        data = json.loads(path.read_bytes())
        record = next(iter(next(iter(data["packages"].values()))["versions"].values()))
        record["zipSHA256"] = hashlib.sha256(asset.read_bytes()).hexdigest()
        path.write_text(json.dumps(data), encoding="utf-8")

    def test_reproducible_preview(self):
        self.run_cli("build")
        second = self.out.parent / "second"
        self.run_cli("build", second)
        outputs = sorted(p.name for p in self.out.iterdir())
        self.assertEqual(len(outputs), 2)
        for name in outputs:
            self.assertEqual((self.out / name).read_bytes(), (second / name).read_bytes())
        index = json.loads((self.out / "index.json").read_bytes())
        name, data = next(iter(index["packages"].items()))
        version, record = next(iter(data["versions"].items()))
        source_version = json.loads((HERE.parent / "package.json").read_bytes())["version"]
        self.assertEqual(version, source_version if "-preview." in source_version else source_version + "-preview.1")
        self.assertEqual(index["url"], BASE + "/index.json")
        archive = self.out / record["url"].rsplit("/", 1)[1]
        self.assertEqual(record["zipSHA256"], hashlib.sha256(archive.read_bytes()).hexdigest())
        with zipfile.ZipFile(archive) as z:
            pkg = json.loads(z.read("package.json"))
            self.assertEqual((pkg["name"], pkg["version"], pkg["url"]), (name, version, record["url"]))
            self.assertIn("com.vrchat.worlds", pkg["vpmDependencies"])
            self.assertNotIn("zipSHA256", pkg)
            self.assertFalse(any(p.lower().endswith((".dll", ".unity", ".unitypackage", ".ulf"))
                                 or p.startswith((".git", "Library/", "Assets/")) for p in z.namelist()))
        self.run_cli("verify")
        self.run_cli("build", ok=False)

    def test_changed_listing_fails(self):
        self.run_cli("build")
        p = self.out / "index.json"
        data = json.loads(p.read_bytes())
        data["packages"] = {}
        p.write_text(json.dumps(data))
        self.run_cli("verify", ok=False)

    def test_changed_archive_fails_even_with_updated_hash(self):
        self.run_cli("build")
        asset, = self.out.glob("*.zip")
        with zipfile.ZipFile(asset, "a") as z:
            z.writestr("unexpected.txt", "synthetic test")
        self.rehash_index(asset)
        self.run_cli("verify", ok=False)

    def test_non_regular_archive_entry_fails(self):
        self.run_cli("build")
        asset, = self.out.glob("*.zip")
        updated = asset.with_suffix(".tmp")
        with zipfile.ZipFile(asset) as original, zipfile.ZipFile(updated, "w") as new:
            for info in original.infolist():
                data = original.read(info)
                if info.filename == "README.md":
                    # Same path and bytes but an invalid type for a distribution file.
                    info.external_attr = (stat.S_IFLNK | 0o777) << 16
                new.writestr(info, data)
        updated.replace(asset)
        self.rehash_index(asset)
        self.run_cli("verify", ok=False)

    def test_duplicate_index_key_fails(self):
        self.run_cli("build")
        index = self.out / "index.json"
        data = index.read_text(encoding="utf-8")
        index.write_text(data.replace("{", '{"name":"synthetic duplicate",', 1),
                         encoding="utf-8")
        self.run_cli("verify", ok=False)

    def test_dirty_tracked_package_file_is_not_published(self):
        checkout = self.checkout()
        path = checkout / "Documentation~" / "Sample-report.html"
        with path.open("ab") as f:
            f.write(b"<!-- synthetic private draft -->")
        self.run_cli("build", scripts=checkout/"Tools~", ok=False)
        self.assertFalse(list(self.out.glob("*.zip")))

    def test_untracked_source_and_private_scene_are_not_published(self):
        checkout = self.checkout()
        (checkout / "Editor" / "Untracked.cs").write_text("// synthetic untracked source")
        assets = checkout / "Assets"
        assets.mkdir()
        (assets / "private.unity").write_text("synthetic scene")
        self.run_cli("build", scripts=checkout/"Tools~")
        asset, = self.out.glob("*.zip")
        with zipfile.ZipFile(asset) as archive:
            self.assertNotIn("Editor/Untracked.cs", archive.namelist())
            self.assertNotIn("Assets/private.unity", archive.namelist())

    @unittest.skipUnless(os.name == "posix", "case-collision fixture requires a case-sensitive filesystem")
    def test_nonportable_case_conflict_fails(self):
        checkout = self.checkout()
        low, high = checkout/"Editor"/"example.cs", checkout/"Editor"/"Example.cs"
        low.write_text("// synthetic lowercase")
        if high.exists():
            self.skipTest("case-insensitive filesystem")
        high.write_text("// synthetic uppercase")
        for number, path in enumerate((low, high), 1):
            path.with_suffix(".cs.meta").write_text(f"guid: {number:032x}\n")
        subprocess.run(["git", "-C", str(checkout), "add", "Editor"], check=True)
        self.run_cli("build", scripts=checkout/"Tools~", ok=False)

    @unittest.skipUnless(os.name == "posix", "requires ordinary symlink support")
    def test_manual_pack_does_not_follow_existing_output_symlink(self):
        self.out.mkdir()
        target = self.out.parent / "sentinel.txt"
        original = b"synthetic output target should not change"
        target.write_bytes(original)
        version = json.loads((HERE.parent / "package.json").read_bytes())["version"]
        zip_path = self.out / f"WorldCheck-for-VRChat-{version}.zip"
        zip_path.symlink_to(target)
        result = subprocess.run([sys.executable, str(HERE / "pack.py"), str(self.out)],
                                capture_output=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(target.read_bytes(), original)

    def test_distinct_preview_versions_and_encoded_https_base(self):
        base = "https://example.invalid/World%20Check/"
        self.run_cli("build", url=base)
        original = {p.name: p.read_bytes() for p in self.out.iterdir()}
        source_record, = next(iter(json.loads(original["index.json"])["packages"].values()))["versions"]
        source_num = int(source_record.rsplit(".", 1)[1])
        next_preview = self.out.parent / "next"
        self.run_cli("build", out=next_preview, url=base, preview=source_num + 1)
        index = json.loads((next_preview/"index.json").read_bytes())
        record, = next(iter(index["packages"].values()))["versions"].values()
        self.assertTrue(record["version"].endswith(f"-preview.{source_num + 1}"))
        self.assertEqual(record["url"], base + f'com.pasukalu.worldcheck-{record["version"]}.zip')
        self.run_cli("verify", out=next_preview, url=base, preview=source_num + 1)
        self.run_cli("verify", out=next_preview, url=base, preview=source_num, ok=False)
        self.run_cli("verify", url=base)
        self.assertEqual({p.name: p.read_bytes() for p in self.out.iterdir()}, original)

    def test_explicit_preview_source_keeps_number_by_default(self):
        checkout = self.checkout()
        manifest = checkout / "package.json"
        data = json.loads(manifest.read_bytes())
        data["version"] = "0.2.0-preview.7"
        manifest.write_text(json.dumps(data), encoding="utf-8")
        subprocess.run(["git", "-C", str(checkout), "add", "package.json"], check=True)
        scripts = checkout / "Tools~"
        self.run_cli("build", scripts=scripts)
        self.assertTrue((self.out / "com.pasukalu.worldcheck-0.2.0-preview.7.zip").is_file())
        self.run_cli("verify", scripts=scripts)
        self.run_cli("build", self.out.parent / "old", scripts=scripts, preview=6, ok=False)
        self.run_cli("build", self.out.parent / "new", scripts=scripts, preview=8)
        self.run_cli("verify", self.out.parent / "new", scripts=scripts, preview=8)
        data["version"] = "0.1.0"
        manifest.write_text(json.dumps(data), encoding="utf-8")
        subprocess.run(["git", "-C", str(checkout), "add", "package.json"], check=True)
        self.run_cli("build", self.out.parent / "legacy", scripts=scripts)
        self.assertTrue((self.out.parent / "legacy" / "com.pasukalu.worldcheck-0.1.0-preview.1.zip").is_file())

    @unittest.skipUnless(os.name == "posix", "requires ordinary hard-link support")
    def test_manual_pack_replaces_artifact_without_modifying_hardlink_target(self):
        self.out.mkdir()
        target = self.out.parent / "sentinel.txt"
        original = b"synthetic original bytes"
        target.write_bytes(original)
        version = json.loads((HERE.parent / "package.json").read_bytes())["version"]
        artifact = self.out / f"WorldCheck-for-VRChat-{version}.zip"
        os.link(target, artifact)
        subprocess.run([sys.executable, str(HERE / "pack.py"), str(self.out)],
                       check=True, capture_output=True)
        self.assertEqual(target.read_bytes(), original)
        with zipfile.ZipFile(artifact) as archive:
            self.assertIn("package.json", archive.namelist())

    def test_reject_invalid_base(self):
        urls = ["http://example.invalid", "not-a-url",
                "https://example.invalid:invalid", "https://example.invalid:70000",
                "https://example.invalid/with space", "https://example.invalid/with\ttab",
                "https://example.invalid/dir?", "https://example.invalid/dir#",
                "http://[::1]suffix", "https://example.invalid/a/../b",
                "https://example.invalid/a%2fb", "https://example.invalid/a/%zz"]
        for index, url in enumerate(urls):
            with self.subTest(url=url):
                self.run_cli("build", out=self.out.parent/f"bad-{index}", url=url, ok=False)


if __name__ == "__main__":
    unittest.main()
