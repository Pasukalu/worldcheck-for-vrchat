# WorldCheck for VRChat · 0.2.0-preview.1 prerelease candidate

[中文](../README.md) · [Changelog](../CHANGELOG.md) · [Read a sample report without Unity](Read-a-report.md)

Changed a VRChat world and want to catch missing setup before putting on your headset? Scan the **active Unity scene**, jump from a finding to its object, then rescan after an edit. This Editor-only tool neither repairs nor uploads your scene. No account, telemetry or external API is involved.

## Install in a Worlds project

Start with a working VRChat Worlds SDK 3.x project; for a new project, use [Creator Companion](https://vcc.docs.vrchat.com/) and the [Unity version supported by VRChat](https://creators.vrchat.com/sdk/upgrade/current-unity-version/). This build targets Unity 2022.3. A disposable project is ideal for the walkthrough.

1. On GitHub, select the `release/0.2.0-preview.1` candidate branch, then choose **Code → Download ZIP**. Extract it to a folder **outside** your Unity project.
2. In Unity, choose **Window → Package Manager → + → Add package from disk**. Select the extracted `package.json` next to `Editor/`. [Unity loads the package from that folder](https://docs.unity3d.com/2022.3/Documentation/Manual/upm-ui-local.html), so leave it in place. If you already have a WorldCheck `.tgz` built from this repository, use **Add package from tarball** instead. Install only once.
3. Wait for compilation. No WorldCheck menu? First check the Unity Console for compile errors, confirm the Worlds SDK is installed, and verify that the selected package is `com.pasukalu.worldcheck`.

For developers: [prepare a local VCC preview](Distribution.md) (not a published listing) or [run the isolated Unity acceptance workflow](Unity-Acceptance.md) from a Git checkout. The exact new candidate archive still needs its own real Unity acceptance; earlier 0.1.0 evidence is recorded separately.

## A three-minute first scan (after installation)

1. Save any existing untitled scenes yourself, or close them manually if disposable. Exit Prefab Mode. In Edit mode choose **Tools → WorldCheck → Open unsaved demo scene**. This explicitly creates an additive scene, makes it active and opens the inspector; your other scenes stay open. Select **PC / PCVR**, leave the optional build gate off, and click **Scan active scene**.
2. Filter for **WC010** and click **定位** (locate). The selected Hierarchy object should be **Demo_EmptyMesh**, a renderer with no mesh. Delete just this placeholder **in the demo** and scan again. **WC010 should disappear**. Clear the filter: **WC001 should remain**, because the demo has no World Descriptor. This is an intentional teaching scene, not a passing world.
3. Use the **Export full report / HTML + JSON** button to choose a local folder. Open the new `WorldCheck-…/report.html`. Discard **only the demo scene** without saving. Switch to your own scene, open **Tools → WorldCheck → World Inspector**, confirm the active scene and rescan. Use PC for a PC world streamed to a headset; use Android for standalone Android. The profile changes budgets, not build targets or import settings. Rescan after scene or budget changes; filtering and paging never remove entries from the exported full report.

Each export contains the full scan, not just the filtered rows, and goes into a new directory. Read the HTML yourself or pass the JSON to a script. Both can contain scene names, hierarchy paths and component details: check them before sharing.

## Which tool should I use?

- **Play, build or publish a world:** use the [official VRChat SDK workflow](https://creators.vrchat.com/worlds/creating-your-first-world/). A WorldCheck report is not upload approval or a performance test.
- **Inspect past Windows/Android build statistics or edit texture import settings in bulk:** [VRWorld Toolkit](https://github.com/oneVR/VRWorldToolkit#main-features) offers these authoring features as well as scene diagnostics.
- **Hand a reviewer a repeatable preflight:** WorldCheck records the active scene with stable rule IDs and local HTML/JSON. Use its batch exit status in CI if needed. It does not require you to enable a build gate.

## Automation and limits

Run a licensed Unity Editor in batch mode with `-executeMethod WorldCheck.Editor.Batch.Run -wcScene "Assets/Scenes/World.unity" -wcPlatform PC -wcOutput "/tmp/results"` and optional `-wcConfig "/path/to/profile.json"`. Exit **0** means a completed scan without blockers (warnings are possible), **1** means a completed scan with WC001/WC002, and **2** means the scan could not complete. Verify a fresh report exists: a licensing or compile failure before the entry point can use Unity's own exit code. The optional SDK build gate defaults to off and applies only to world builds. An enabled gate can block only WC001/WC002 in a single unambiguous loaded authoring scene; additive scenes, Prefab Mode, preview scenes and unsuccessful scans are left to the SDK validation (fail open).

A ground probe does not prove that a player can stand up or leave a seat. Triangle inventory counts mesh instances and all LODs, not what was on screen. See [rules and budgets](Rules.md) and [verification evidence](Verification.md). The original 0.1.0 baseline validated the independent core. The exact efffdd4 hardening snapshot later passed 22 EditMode cases and real Batch acceptance on Windows China Editor 2022.3.22f1c1 with Worlds/Base 3.10.7. The exact later 2c95b45 snapshot (still package 0.1.0) passed 25 EditMode cases and Batch red/green/invalid controls after incremental recompilation in the already initialized isolated Windows China project. Neither result is a Unity run of this newly versioned 0.2.0-preview.1 package. No official international Editor, actual client, SDK upload or headset pass is claimed. Use SDK Build & Test, two clients for synchronization, and the target device for frame time and controls.

WorldCheck is an independent community tool, not an official VRChat product. It ships no third-party world assets or SDK binaries.
