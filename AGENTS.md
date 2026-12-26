# WorldCheck for VRChat: contribution guide

This is an Editor-only Unity package, not a standalone application or a VRChat client modification. Keep the package root directly importable in a supported Worlds project. The current release candidate targets Unity 2022.3 with VRChat Worlds SDK 3.x (official SDK 3.10.7 public metadata was checked when this baseline was made).

## Responsibilities
- Keep scene scanning read-only; never add telemetry, upload worlds, import new SDK services automatically, or repair assets behind the user's back.
- Use documented Unity and public VRChat SDK interfaces only. Do not claim unsupported SDK members are evidence of an invalid world.
- Preserve stable WCxxx rule IDs and JSON schema unless a migration is explicitly documented. Performance profiles are configurable author recommendations, not platform upload limits or frame-rate measurements. Editor-only build gate is off by default and must not affect avatars.
- All generated object names, paths and scene data in examples/tests must be synthetic. Reports may contain private local hierarchy details.
- No third-party SDK DLLs, Unity binaries, proprietary world assets, account data or Unity licenses belong in this repository. Avoid changes to the owner's other repositories.
- Preserve existing .meta GUIDs and avoid committing Unity-generated project state.

## Build and verify
1. Run `sh Tools~/test-core.sh` with .NET SDK (6+) or Mono and Python 3. This compiles the actual Unity-independent model and writes/validates real reports.
2. Run `python3 Tools~/pack.py /path/to/output` to recreate the local ZIP and UPM TGZ outside the checkout.
3. In a disposable VCC Worlds project using the officially supported Unity release, install the package and run the 13 EditMode fixtures in Tests/Editor. See Documentation~/Verification.md for steps and testable registration.
4. Test the inspector, batch command and build callback in Unity; then confirm runtime spawn, station and Udon interactions in ClientSim/local clients and profile the target device. Never portray the host-only fixture as actual Unity/VRChat execution.

Baseline executed: 180 pure-core assertions, two real report exports, C#8 source syntax check, independently cold-extracted packages, threshold mutation negative control. Unity compile/import, EditMode, ClientSim, network and headset tests have not run yet.

## Recommended next task
Establish an actual Unity 2022.3 Worlds SDK installation and authoring smoke test before adding rules. Preserve the working pure-core and packaging regression coverage. Resolve genuine compiler/API issues in a focused branch, with a minimal reproduction and specific tests. Keep documentation honest about what was verified.

English commit summaries should describe the actual change. AI assistance is permitted, but do not hide material test limitations or imply a human performed a test that did not happen.
