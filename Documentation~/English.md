# WorldCheck for VRChat · review build 1.5.0

A read-only preflight for an active Unity scene in a VRChat Worlds project. It creates a local inventory, links findings to the hierarchy, and exports self-contained HTML and JSON without uploading your scene. It is independent of VRChat.

### Install and run

Use the Unity version recommended by [VRChat](https://creators.vrchat.com/sdk/upgrade/current-unity-version/) (2022.3.22f1 on the documentation checked) and an existing Worlds SDK 3.x project. Extract the ZIP so the manifest is at `Packages/com.pasukalu.worldcheck/package.json`, **or** select the TGZ via **Window → Package Manager → + → Add package from tarball**. Do not use both. The manifest includes VPM dependency metadata; there is no hosted VPM listing.

Open **Tools → WorldCheck → World Inspector**. Choose PC for desktop or PCVR streaming, Android for standalone Android. Click **Scan active scene**, combine a severity filter with a rule ID, path or message search, then use **定位** for one object or **选中匹配对象** for all distinct matching objects still in the active scene. Exports include all findings from the scan. Changing active scenes clears the results. Explicitly save preferences to persist them in this project on this machine. Profile selection does not change import settings or build target. Reports preserve names and hierarchy paths; review before sharing.

### Hierarchy analysis

Expand **层级分析 / Hierarchy** after scanning. Rank direct children by triangles, renderers, realtime and mixed lights, shadow-casting lights, configured particle capacity or audio sources. Each row includes all active descendants. Percentages use the current subtree total, including components on its parent object. The parent’s own amount is shown separately, so child shares may sum to less than 100%.

Use **展开** to drill down, **定位** to select a row in the Hierarchy, or **查看选中对象** to jump to the selected object. **上一级** and **全场景** return to the parent and scene root. Sibling indices distinguish duplicate names. The tree reflects the last scan, including all LODs. It does not infer spatial boundaries, visibility or frame cost. Rescan after edits.

### Resource usage

After scanning, expand **资源引用 / Resource usage**. Search by asset name or path, filter for resources shared by multiple objects, and page through ten rows at a time. Meshes rank by total triangles across active renderer instances, including all LODs. Materials and textures rank by distinct scene objects. Repeated slots and multiple materials referencing one texture on the same object count once. Assets with identical names remain separate.

Use **选中资源** to select the asset or **选中引用对象** to select its users. The counts reflect the last scan. Selection rechecks those objects and skips stale references. Rescan to pick up new users. Only direct material texture properties are included. Runtime assignments, property blocks and other scenes are outside this inventory. It stays in the window and does not change the report schema.

### Performance hotspots

Expand **性能热点** after scanning. Each tab lists up to ten candidates even when the scene is under budget. **定位对象** selects the scene object.

- Meshes rank active renderer instances by triangle count, including skinned meshes and all LODs. The percentage uses the full scene inventory.
- Textures rank unique directly referenced textures by longest edge. The row shows the first referencing renderer, material and property. **选中贴图** selects the texture. The budget marker uses the settings captured during the scan.
- Realtime and mixed lights list shadowed points first, then other shadow casters, then lights without shadows.

These priorities do not measure GPU time or texture memory. They stay in the window, independent of finding filters, exports and the build gate. Rescan after editing the scene.

### Compare scans

Scan again in the same active scene with unchanged settings to see the net count change per rule. For example, WC010 −2 means two fewer missing mesh findings. **查看当前结果** replaces the filters with that rule ID. A new issue can offset a resolved one, so unchanged counts do not establish object-level equivalence. The comparison stays in the window. Exports contain only the complete current scan.

### Demo

Save or close any untitled scenes first. **Tools → WorldCheck → Open unsaved demo scene** explicitly creates and activates a new, additive, unsaved scene. Scan for WC001 and WC010; discard only the demo scene after trying it. No scan edits the scene.

### Automation

Run Unity in batch mode on a licensed machine with `-executeMethod WorldCheck.Editor.Batch.Run -wcScene "Assets/Scenes/World.unity" -wcPlatform PC -wcOutput "/tmp/results"` and optional `-wcConfig "/path/to/profile.json"`. Exit 0 means no blocking findings, 1 means confirmed descriptor errors, 2 means the scan itself failed. Verify a fresh report exists: a licensing or compile error before the entry point may use Unity's own exit code. Native reports are written to new subdirectories. Only explicit SDK Scene builds are gated, and only when enabled. Avatar builds and runtime are unaffected.

### Interpretation

Two structural descriptor failures can block if enabled; remaining rules give local evidence, not a platform verdict. Triangle inventory includes each active mesh instance and all LODs. Texture metrics come from current material texture references; materials are unique objects, not draw calls. Probes test downward support only, not capsule clearance or moveability. Supported components are detected using public SDK type identities and public spawn/exit members; unfamiliar SDK layouts are not treated as proof of failure. See [rules](Rules.md) and [verification](Verification.md) for what is and is not tested. Confirm networking with two clients; verify performance and controls on your actual headset.

