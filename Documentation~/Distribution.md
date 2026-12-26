# Test a local VCC preview

This is **release preparation, not a published VCC repository or a verified Unity release**. The source package keeps its existing version. The VPM builder creates a separate SemVer prerelease (for example, `0.1.0-preview.1`) in the ZIP and listing only. A metadata check, SHA-256 match or successful CLI install does not replace a Unity Editor import, EditMode run or headset test.

## Create a local listing

Use a clean **Git checkout** with Git and Python 3.9+. From the checkout root (use `py -3` instead of `python3` on Windows if necessary):

```sh
python3 Tools~/vpm_test.py
python3 Tools~/vpm.py build ../worldcheck-preview --base-url http://127.0.0.1:8765
python3 Tools~/vpm.py verify ../worldcheck-preview --base-url http://127.0.0.1:8765
python3 -m http.server 8765 --bind 127.0.0.1 --directory ../worldcheck-preview
```

The build directory must be empty (or not exist), outside the checkout. Only the index and a versioned ZIP belong in it. Leave the server running during installation; it listens only on this computer. The download URL inside the ZIP and the listing both use the provided base URL. To prepare files for a different host, **rebuild** with its HTTPS directory URL, not the URL of `index.json`. No step uploads anything. Use a new `--preview N` number for changes a tester should receive: never replace an installed version with different contents. This is deliberately a **single-version preview listing**, not a production multi-version feed.

## Review in VCC

1. In a disposable **Worlds** project, remove any existing manual copy of WorldCheck first. Do not use an avatar project or a private production world.
2. In VCC **Settings → Packages**, enable **Show Pre-Release Packages**. Choose **Add Repository**, enter `http://127.0.0.1:8765/index.json`, and inspect the package identity before accepting.
3. In **Manage Project**, select `WorldCheck for VRChat` (`com.pasukalu.worldcheck`) and the generated preview version. Open Unity, check for compilation errors, and use **Tools → WorldCheck → World Inspector**. Follow [the acceptance checklist](Verification.md) and the [independent Unity acceptance runner](Unity-Acceptance.md) for tests that cannot run in the packager.
4. To stop testing, remove the package via VCC, remove the local repository from Settings, and stop the server with Ctrl+C. If VCC cannot reach loopback, use the documented manual ZIP/UPM install in [the README](../README.md) instead; this project does not provide a public listing URL.

## What is verified

- The ZIP has its package manifest at the root; there is no `package/` wrapper. Each version record mirrors the ZIP manifest, with the SHA-256 added **only in the listing**. This digest is independently recomputed locally; do not assume every VCC version enforces it.
- Common packaging selects Git-tracked files from the public Editor/test source and documentation/tool allowlists. Untracked files, build products, SDK DLLs and private scene formats are not collected. Intentional new distributable documents/assets may need an explicit allowlist update. New tracked source must carry its Unity metadata.
- The test command builds twice, compares both artifacts byte-for-byte, and rejects edited listing or archive contents. To rebuild the ordinary manual ZIP and UPM tarball without preview metadata, run `python3 Tools~/pack.py ../worldcheck-manual`. Source downloads can still be installed manually; the release scripts require a Git checkout.

Official references: [VRChat repository format](https://vcc.docs.vrchat.com/vpm/repos/), [VPM package manifests and prerelease settings](https://vcc.docs.vrchat.com/vpm/packages/), [adding community repositories](https://vcc.docs.vrchat.com/guides/community-repositories/).
