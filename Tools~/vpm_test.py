"""Exercise the public VPM CLI. Uses temporary output; no network or Unity required."""
import hashlib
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

    def run_cli(self, action, out=None, url=BASE, ok=True):
        result = subprocess.run([sys.executable, str(HERE / "vpm.py"), action, str(out or self.out),
                                 "--base-url", url], capture_output=True, text=True)
        self.assertEqual(result.returncode == 0, ok, result.stderr + result.stdout)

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
        self.assertIn("-preview.", version)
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
        path = self.out / "index.json"
        data = json.loads(path.read_bytes())
        record = next(iter(next(iter(data["packages"].values()))["versions"].values()))
        record["zipSHA256"] = hashlib.sha256(asset.read_bytes()).hexdigest()
        path.write_text(json.dumps(data))
        self.run_cli("verify", ok=False)

    def test_reject_invalid_base(self):
        self.run_cli("build", url="http://example.invalid", ok=False)
        self.run_cli("build", url="not-a-url", ok=False)


if __name__ == "__main__":
    unittest.main()
