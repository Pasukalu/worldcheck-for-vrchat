# WorldCheck for VRChat: contribution guide

This is an Editor-only Unity package, not a standalone application or a VRChat client modification. Keep the package root directly importable in a supported Worlds project. The current release candidate targets Unity 2022.3 with VRChat Worlds SDK 3.x (official SDK 3.10.7 public metadata was checked when this baseline was made).

## Responsibilities
- Keep scene scanning read-only; never add telemetry, upload worlds, import new SDK services automatically, or repair assets behind the user's back.
- Use documented Unity and public VRChat SDK interfaces only. Do not claim unsupported SDK members are evidence of an invalid world.
- Preserve stable WCxxx rule IDs and JSON schema unless a migration is explicitly documented. Performance profiles are configurable author recommendations, not platform upload limits or frame-rate measurements. Editor-only build gate is off by default, must not affect avatars, and must fail open when the active authoring scene is ambiguous or an inspection fails.
- All generated object names, paths and scene data in examples/tests must be synthetic. Reports may contain private local hierarchy details.
- No third-party SDK DLLs, Unity binaries, proprietary world assets, account data or Unity licenses belong in this repository. Avoid changes to the owner's other repositories.
- Preserve existing .meta GUIDs and avoid committing Unity-generated project state.

## Build and verify
1. Run `sh Tools~/test-core.sh` with .NET SDK (6+) or Mono and Python 3. This compiles the actual Unity-independent model and writes/validates real reports.
2. Run `python3 Tools~/pack.py /path/to/output` to recreate the local ZIP and UPM TGZ outside the clean Git checkout (Python 3.9+). Run the local preview builder tests in Tools~/vpm_test.py; no online listing or release is published.
3. In a disposable VCC Worlds project using the officially supported Unity release, install the package and run the 25 EditMode fixtures in Tests/Editor. See Documentation~/Unity-Acceptance.md for isolated execution from a Git checkout. Use Tools~/acceptance/test_runner.py to test orchestration with a simulated Editor; that is not a Unity test.
4. Test the inspector, batch command and build callback in Unity; then confirm runtime spawn, station and Udon interactions in ClientSim/local clients and profile the target device. Never portray the host-only fixture as actual Unity/VRChat execution.

Baseline executed: 180 pure-core assertions, two real report exports, C#8 source syntax check, independently cold-extracted packages, threshold mutation negative control. The integrated preview reran 231 pure-core assertions in both the checkout and cold-extracted package, independently validated the two reports, parsed 11 C# sources (syntax-only), and passed the VPM (4 tests) and simulated-Editor acceptance-runner (11 tests) suites. The hardening integration passed 242 core assertions, including the cold-extracted UPM package, 12 VPM regression tests, 18 acceptance-runner tests, and positive/negative start.py subprocess controls with a simulated .NET Editor (all 22 named cases represented, not executed by Unity). Roslyn syntax-only parsing passed for 12 C# sources, and the two archive formats matched 48 package files. The exact efffdd4 hardening snapshot later passed real Windows China Editor 2022.3.22f1c1 with Base/Worlds 3.10.7: readiness, 22/22 EditMode cases, and the full Batch red/green/invalid acceptance. See Documentation~/Verification.md for the artifact and XML hashes. The later exact 2c95b45 snapshot (package 0.1.0) did pass real incremental recompilation and 25/25 EditMode cases with Batch red/green/invalid controls on the same China Editor/SDK combination. Its three-platform host CI also passed. The separately versioned 0.2.0-preview.1 candidate has not had its own real Unity run. GUI, ClientSim, actual SDK Build & Test, networking and headset checks have not run.

## Recommended next task
Run fresh authoring acceptance of the exact 0.2.0-preview.1 archive, ideally also with the official international Unity 2022.3.22f1 Worlds SDK installation, before making a release compatibility claim or adding rules. Preserve the working pure-core and packaging regression coverage. Resolve genuine compiler/API issues in a focused branch, with a minimal reproduction and specific tests. Keep documentation honest about what was verified.

English commit summaries should describe the actual change. AI assistance is permitted, but do not hide material test limitations or imply a human performed a test that did not happen.
