# 验收与复现 / Verification

This package has three different verification layers. A successful lower layer is **not** evidence that the higher layer ran.

## Version 1.5.0

The 35 WorldCheck cases include six hierarchy tests. They cover empty scenes and leaves, nested totals with geometry on the parent, all six metrics and JSON equivalence, ranking same-name siblings beyond ten rows, exclusions, and stale targets after scene changes or reparenting.

For an interactive check, parent a Quad and a Cube under an empty object. Scan, select the parent and use the hierarchy panel to jump to it. Expect 14 triangles with zero on the parent, the Cube first with 12 and the Quad second with 2. Check selection, navigate back to the scene root and repeat with another metric. Runtime visibility and frame cost require separate measurements.

## Version 1.4.0

The WorldCheck suite now contains 29 cases. Six resource usage tests cover totals beyond the hotspot limit, repeated slots and shared textures, disabled and excluded objects, scene and asset selection, rescanning after material replacement, and mesh changes. They check target lists and report equivalence. Interactive clicks and rendering performance require separate verification.

For a manual check, assign the same material to two active objects. Scan, expand Resource usage, select Materials and enable the shared-only filter. Select the users of the matching row and verify both objects are selected. Replace one material, select again and verify only the remaining user is selected. Rescan and confirm the row leaves the shared-only list.

## Version 1.3.0

On Windows, Unity 2022.3.22f1c1 with Worlds SDK 3.10.7 and Test Framework 1.4.6 passed all 23 WorldCheck EditMode cases with exit 0 and no skips. The five new cases cover bounded per-instance rankings, mixed mesh topology, texture identity and report equivalence, light priority, and excluded subtrees. The standalone core passed 180 assertions and two export checks. These tests do not exercise interactive mouse clicks or measure rendering performance.

The first full-project run passed 224 of 225 cases with no skips. The SDK test GraphNodeTests.CheckHelpUrlsForNodes("System") returned ConnectionError for the Microsoft System.Array documentation link. The same URL returned HTTP 200 in 1.46 seconds outside Unity. The SDK uses a one-second request timeout. No SDK code or tests were changed.

## Version 1.2.0

Unity 2022.3.22f1c1 on Windows with Worlds SDK 3.10.7 and Unity Test Framework 1.4.6 passed all **18 WorldCheck EditMode cases** with exit 0 and no skips. Two new cases check per-rule changes across scans, including renamed and reordered objects, removed findings and incompatible settings. The independent core passed 180 assertions and two report export checks. The project-wide SDK results below belong to the previous release.

## Version 1.1.0

On Windows, a disposable VCC World template loaded the package with Unity **2022.3.22f1c1** (China build c3cbd310e76e) and VRChat Base + Worlds **3.10.7**. With Unity Test Framework 1.1.33, all 13 original WorldCheck EditMode tests passed after repairing the scene setup. Version 1.1.0 adds three tests covering combined filtering, safe selection and the untitled-scene guard. All **16 WorldCheck tests passed with zero skips**. Mono also passed 180 core assertions and Python validated two real report exports.

The initial batch run failed all 13 tests because Unity disallows creating another additive scene while an untitled scene is open. Batch setup now replaces the startup layout containing untitled scenes with a new empty test scene, saves it under a unique temporary path and removes it after the suite. The two-scene physics test also saves its own empty fixture before opening the second scene. Use a dedicated disposable project for batch runs. Interactive runs require a saved scene.

A separate project-wide run with graphics and Unity Test Framework 1.4.6 passed 217/218 with zero skips. All 16 WorldCheck and 7 SDK Base tests passed. The Worlds SDK GraphNodeTests.CheckHelpUrlsForNodes("System") test exceeded the 180-second test timeout on the final run. An earlier run hit its one-second HTTP timeout requesting Microsoft documentation. A previous run also failed the randomized SDK VRCJsonTests.GenerateGarbage case, which passed on retry. Framework 1.1.33 rejected the asynchronous link test before execution. No SDK tests were edited.

An external batch harness opened the demo window, observed WC010, removed the empty renderer object, added a descriptor and confirmed WC010 and WC001 were absent. Direct callback calls verified the default gate, enabled single/duplicate descriptor cases and Avatar bypass. The PC batch entry point exported HTML and JSON from a synthetic saved scene with exit 0. Interactive clicks, SDK Build & Test, ClientSim, multiplayer and headset behavior remain unverified. A separate Unity 2022.3.62f2c1 attempt repeatedly logged UdonSharp drawer errors and produced no test XML.

## 1. Cross-platform core (no Unity or VRChat)

Requires .NET SDK 6+ (or Mono) and Python 3. From an extracted package run:

```sh
sh Tools~/test-core.sh
```

Compiles **the actual** Model.cs, ReportJson.cs and Output.cs plus a fixture to a fresh directory. Covers both profiles for every numeric budget at and above its boundary, blocker eligibility for each rule, warning filters, validation, sorting and non-overwriting report export. Runs the real file writer twice with non-ASCII, HTML-sensitive text, quotes and a newline; Python parses JSON and HTML independently and checks the ephemeral Unity instance ID never appears. Requires no Unity stubs.

This does not instantiate Unity objects, test serialized object resolution, simulate physics, or certify SDK binary compatibility. The rule registry's per-ID checks are not full end-to-end coverage of every Unity observation.

## 2. Unity Editor and Worlds SDK

Use a disposable Worlds 3.x project and the officially supported Unity editor. Save or close all untitled scenes, install the package as in README, and select **Tools → WorldCheck → Open unsaved demo scene**. Verify the named findings and click-to-select. For the automated EditMode fixtures, enable Unity Test Framework in the project and add the package as a testable in the project's `Packages/manifest.json` (merge into the existing JSON, do not replace it):

```json
"testables": ["com.pasukalu.worldcheck"]
```

Open **Window → General → Test Runner → EditMode** and run **Pasukalu.WorldCheck.Editor.Tests**. Test sources are in `Tests/Editor`. The SDK-dependent tests explicitly skip if their public types cannot be found; **record skips separately**. Most tests use unsaved additive scenes. The two broken-reference fixtures create isolated Assets/__WorldCheckQa_<random> assets in a disposable project, delete only those fixtures, and restore the previous active scene. Do not run authoring tests in a production map project.

For a fresh project, finish the first import separately with Unity -batchmode -quit -projectPath "/work/MyWorld" before launching the runner. Combining first import with the test run produced "Test tree is not available for PrebuildSetupTask" on one clean ZIP install. A subsequent run passed all 16 cases. For an automated runner, use the same supported Unity with `-batchmode -projectPath "/work/MyWorld" -runTests -testPlatform EditMode -assemblyNames Pasukalu.WorldCheck.Editor.Tests -testResults "/work/WorldCheck-results.xml" -logFile -`. Check both runtime exit state and XML. For version 1.5.0 require exit 0, 35 passing cases and zero failed, skipped or inconclusive cases. Remove the assembly filter to include the SDK’s own tests and omit -nographics for its graphics-dependent checks.

**Manual negative control**: in the isolated demo, remove the demo empty mesh renderer, rerun and ensure WC010 disappears; add one active Worlds descriptor and ensure WC001 disappears. Candidate warnings are not success criteria for a rendered world.

**SDK gate**: leave default off, ask SDK to Build & Test a local world; WorldCheck must not cancel it. Explicitly enable in the inspector and test a scene with two active descriptors: WorldCheck should refuse the scene request. Do not upload. Disable again after testing. Test an Avatar project only if otherwise needed: this package is intended for a Worlds project and does not participate in Avatar requests.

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

`python3 Tools~/pack.py /path/outside/the/package` creates both a flat VPM ZIP and a UPM tarball with identical payloads (the tarball uses a leading `package/` directory). Output excludes dotfiles and symbolic links. Unity asset GUIDs and archive metadata are deterministic. ZIP timestamps encode file content fingerprints, not release dates. For the upgrade regression, import the 1.4.0 ZIP (29 cases), close Unity, replace the embedded package with the 1.5.0 ZIP preserving timestamps, and require 35 passing cases on the next run without clearing Library. Only WorldCheck source, metadata, tests, and handbooks are included; Unity, the VRChat SDK and any licensed world assets are **not** redistributed.

