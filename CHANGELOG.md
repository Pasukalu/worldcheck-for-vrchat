# Changelog

## 0.2.0-preview.1 — candidate, not published

This separately versioned candidate is based on the accepted 0.1.0 snapshot [2c95b45](https://github.com/Pasukalu/worldcheck-for-vrchat/commit/2c95b45696886d61a421c41811a2799bab530de1). No GitHub Release, tag or public VPM listing is created by this preparation.

### Changes since the original 0.1.0 review baseline

- Added a disposable unsaved demo, Chinese/English first-scan guidance and a synthetic report walkthrough.
- Improved inspector filtering, result pagination and object navigation; invalidate stale reports after scene or budget changes, and keep optional settings local to the project and machine.
- Refined static geometry and spawn-support checks, including text meshes, excluded render geometry and scene boundaries. Keep existing rule IDs and recompute budget warnings without duplicate stale entries.
- Hardened package creation and local VPM preview verification: staged Git blobs, deterministic archives, safe paths and output replacement, strict manifests and checksums.
- Added isolated Unity acceptance orchestration with positive and negative controls, more EditMode fixtures, and three-platform host-only CI.

The candidate version updates the package/report version metadata and supports a source manifest that already contains a VPM preview version; existing numeric manifests remain supported.

### Verification and limits

The exact older 0.1.0 hardening snapshot passed 22 real EditMode tests and a separate cold Batch acceptance. The exact 2c95b45 0.1.0 snapshot passed 25 real EditMode tests after incremental recompilation and red/green/invalid Batch checks on Windows China Editor 2022.3.22f1c1 with Worlds/Base SDK 3.10.7. Its Linux, Windows and macOS host CI also passed.

These findings do **not** certify the separately versioned 0.2.0-preview.1 archive. The candidate requires its own real Unity acceptance; there is no claim of international Editor, VCC GUI, runtime/ClientSim, actual upload, network or headset verification. See [verification evidence](Documentation~/Verification.md).

## 0.1.0 — original review baseline

Initial Editor-only static preflight with 31 stable rule IDs, PC/Android budgets, local JSON and HTML reports, optional world-build gate, batch entry point and source-level fixtures. Historical source and acceptance evidence remain available in Git history.
