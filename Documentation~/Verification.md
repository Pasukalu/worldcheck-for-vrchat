# 验收与复现 / Verification

This package has three different verification layers. A successful lower layer is **not** evidence that the higher layer ran.

## Evidence for this build

On a Linux cloud host, Microsoft .NET SDK 8.0.408 compiled the original core and file writers: **180 assertions passed**, and a separate Python parser accepted two real HTML/JSON report exports. Roslyn parsed all nine C# files under C# 8 (zero syntax errors; no Unity symbol binding). For the integrated preview, the same SDK reran **231 core assertions** and the report checks successfully from both the checkout and the cold-extracted package. A C# 8 syntax-only parse checked 11 sources, including the acceptance fixture; the VPM builder's 4 tests and the acceptance orchestration's 11 simulated-Editor tests passed. Two independently built ZIP/TGZ pairs were byte-identical within each format, matched file-for-file across formats (48 package files and 18 unique Unity GUIDs), and contained all seventeen Unity EditMode cases. The hardening integration extended this to **242 core assertions** (checkout and cold-extracted UPM), strict HTML/JSON checks, C#8 syntax parsing of 12 sources, 12/12 VPM regression tests and 18/18 acceptance-runner tests. The complete start.py subprocess exercised positive and missing-test negative controls through a simulated .NET Editor, representing every one of the 22 named EditMode cases, not running them. Both archive formats matched 48 staged package files and were deterministic. **The Linux cloud host did not execute Unity tests.** Unity Editor was not installed there; the official Linux 2022.3.22f1 download timed out.

An independently run **Windows authoring acceptance** did subsequently pass for the exact hardening snapshot [efffdd4cc0f91c14caf6653ad576cf09f528967e](https://github.com/Pasukalu/worldcheck-for-vrchat/commit/efffdd4cc0f91c14caf6653ad576cf09f528967e), using the China Editor **2022.3.22f1c1**, Worlds and Base SDK **3.10.7**, and WorldCheck package **0.1.0**. The isolated blank template was first initialized with the SDK's own `VRC.Editor.EnvConfig.SetActiveSDKDefines()` entry point; official SDK package files remained byte-identical. The accepted TGZ SHA-256 was `39c287181a9d8d59262d1d3551541b3936f454f9251a4bdfa746e3d8b6480a3f`. Prepare and first Ready completed with exit 0, including a real synthetic save. **22/22 EditMode tests passed with no failures or skips**; NUnit XML SHA-256: `7369211dc8a1275b01e9bcd7fa4598492529b2147444c5e5806faa5759fcacbc`. The real Batch entry point returned 1 for Red (WC001/WC009/WC010; only WC001 blocking), 0 for Green (zero findings), and 2 for an invalid scene (no report). The HTML/JSON semantic and strict number checks passed. The overall runner exited 0.

This evidence applies to that exact commit/artifact and the stated China Editor version; it is not an official international Unity 2022.3.22f1 compatibility claim.

The subsequent usability snapshot [2c95b45696886d61a421c41811a2799bab530de1](https://github.com/Pasukalu/worldcheck-for-vrchat/commit/2c95b45696886d61a421c41811a2799bab530de1), also package **0.1.0**, passed real Windows China Editor 2022.3.22f1c1 / Base and Worlds SDK 3.10.7 **incremental recompilation and acceptance** in the already initialized isolated project. All **25/25 EditMode tests passed**; the Batch entry point produced Red exit 1, Green exit 0 and invalid input exit 2 with matching HTML/JSON checks. The accepted TGZ SHA-256 was `3ca6e8cf012426bd1de52a0b59af00f323314365e8b17c8f825fd036ee8e4d5d`; the actual NUnit XML SHA-256 was `9b126a79d7bdac40f6c6e1c632ef3bc6bed2892e468cc6f63e1cf191b4be72dc`. These identify the original acceptance evidence; the raw local XML/logs are not published here. The independently cold-tested baseline above is separate evidence. The exact 2c95b45 snapshot also passed [three-platform host CI](https://github.com/Pasukalu/worldcheck-for-vrchat/actions/runs/52023815768) on Linux, macOS and Windows (host-only, not Unity).

**0.2.0-preview.1 is a separately prepared candidate.** Its version, documentation and distribution support have changed; the older package hashes and real Unity acceptance results do not describe this newly generated archive. It must have its own fresh Unity acceptance before making a candidate-release compatibility claim. GUI interaction, actual SDK Build & Test/upload, ClientSim, two-client synchronization and headset behavior remain unverified. See [independent QA matrix](QA-matrix.md).

## 1. Cross-platform core (no Unity or VRChat)

Requires .NET SDK 6+ (or Mono) and Python 3. From an extracted package run:

```sh
sh Tools~/test-core.sh
```

Compiles **the actual** Model.cs, ReportJson.cs and Output.cs plus a fixture to a fresh directory. Covers both profiles for every numeric budget at and above its boundary, blocker eligibility for each rule, warning filters, validation, sorting, recomputation without duplicate warnings, strict numeric JSON encoding and non-overwriting report export. Runs the real file writer twice with non-ASCII, HTML-sensitive text, quotes and a newline; Python parses JSON and HTML independently, matches inventory/settings and checks the ephemeral Unity instance ID never appears. Requires no Unity stubs.

This does not instantiate Unity objects, test serialized object resolution, simulate physics, or certify SDK binary compatibility. The rule registry's per-ID checks are not full end-to-end coverage of every Unity observation.

## 2. Unity Editor and Worlds SDK (provided for the owner; not run in the delivery cloud)

Use a disposable Worlds 3.x project and the officially supported Unity editor. Install the package as in README, and select **Tools → WorldCheck → Open unsaved demo scene**. Verify the named findings and click-to-select. For the automated EditMode fixtures, enable Unity Test Framework in the project and add the package as a testable in the project's `Packages/manifest.json` (merge into the existing JSON, do not replace it):

```json
"testables": ["com.pasukalu.worldcheck"]
```

Open **Window → General → Test Runner → EditMode** and run **Pasukalu.WorldCheck.Editor.Tests**. Test sources are in `Tests/Editor`. The SDK-dependent tests explicitly skip if their public types cannot be found; the direct gate callback test also requires a saved, clean scene in Main Stage; **record skips separately**. Use saved scenes in an isolated project for direct tests. Most tests use temporary saved additive scenes; the automated runner copies its own synthetic scene assets to unique fixture folders so an untitled scene never blocks an additive open. The two broken-reference fixtures create isolated Assets/__WorldCheckQa_<random> assets in a disposable project, delete only those fixtures, and restore the previous active scene. Do not run authoring tests in a production map project.

For the reproducible disposable project, use the [Unity acceptance runner](Unity-Acceptance.md) from a Git checkout. To run the suite directly, use the same supported Unity with `-batchmode -projectPath "/work/MyWorld" -runTests -testPlatform EditMode -assemblyNames Pasukalu.WorldCheck.Editor.Tests -testResults "/work/WorldCheck-results.xml" -logFile -`. Check both runtime exit state and XML. Empty results or compilation failure are not a pass.

**Manual negative control**: in the isolated demo, remove the demo empty mesh renderer, rerun and ensure WC010 disappears; add one active Worlds descriptor and ensure WC001 disappears. Candidate warnings are not success criteria for a rendered world.

**SDK gate**: leave default off, ask SDK to Build & Test a local world; WorldCheck must not cancel it. Explicitly enable in the inspector and test a single loaded authoring scene with two active descriptors: WorldCheck should refuse the scene request. With multiple loaded scenes, Prefab Mode or a failed scan, the optional gate must allow the request to reach the SDK, not block the uncertain target. Do not upload. Disable again after testing. Test an Avatar project only if otherwise needed: this package is intended for a Worlds project and does not participate in Avatar requests.

## 3. VRChat & hardware (not run)

ClientSim is helpful for initial spawn/interaction checks. In a local Build & Test client, verify floor, hand/controller input and station dismount; with two instances verify ownership transfer, late-join state, object sync and any Udon ordering assumptions. Capture real frame time in the busiest rooms on target hardware. PCVR via PICO streaming and an Android standalone build are two different targets. No automated scanner result should be advertised as headset or multi-client verification.

## Upstream contract references

- [Supported Unity version](https://creators.vrchat.com/sdk/upgrade/current-unity-version/)
- [Creating your first world; default spawn](https://creators.vrchat.com/worlds/creating-your-first-world/)
- [Scene Descriptor](https://creators.vrchat.com/worlds/components/vrc_scenedescriptor/) and [Station](https://creators.vrchat.com/worlds/components/vrc_station/)
- [Build pipeline callbacks](https://creators.vrchat.com/sdk/build-pipeline-callbacks-and-interfaces/)
- [Unity 2022.3 Collider.Raycast](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Collider.Raycast.html)
- [Unity running EditMode tests on the command line](https://docs.unity3d.com/Packages/com.unity.test-framework@1.1/manual/reference-command-line.html)

## Reproducing the package

`python3 Tools~/pack.py /path/outside/the/package` creates both a flat VPM ZIP and a UPM tarball with identical payloads (the tarball uses a leading `package/` directory). Run from a clean Git checkout with Python 3.9+. Output is scoped to tracked, explicitly allowed package files (no symbolic links). Unity asset GUIDs and archive metadata are deterministic. See [local VCC preview preparation](Distribution.md); this is not a public VCC listing. Only WorldCheck source, metadata, tests, and handbooks are included; Unity, the VRChat SDK and any licensed world assets are **not** redistributed.

