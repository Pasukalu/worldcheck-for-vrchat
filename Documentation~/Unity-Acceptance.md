# Real Unity acceptance / Unity 实机验收

Use this procedure **before claiming Unity compatibility**. It exercises the delivered UPM tarball in a disposable copy of a stock Worlds template. A pure-C# run, the runner's own tests, a successful import, or a zero Unity exit code alone is not an acceptance result.

## One-time prerequisites

- A legitimately installed and activated Unity Editor. The reference is [VRChat’s supported editor, 2022.3.22f1](https://creators.vrchat.com/sdk/upgrade/current-unity-version/), with [Worlds and Base SDK 3.10.7](https://creators.vrchat.com/releases/release-3-10-7/). China **2022.3.22f1c1** is a separate compatibility observation, **not** an official-version pass. Set the exact actual version on the command line and label results separately.
- Create a **new, blank Worlds project** in Creator Companion, not an avatar project or a copy of a world. In Manage Project, install the desired SDK version; open once to let packages resolve **and finish official SDK/Udon initialization**, including compilation of the editor SDK, then close it. [Official Worlds setup](https://creators.vrchat.com/worlds/creating-your-first-world/). On a platform without VCC, prepare a fresh template with the [official VPM CLI](https://vcc.docs.vrchat.com/vpm/cli/) or copy an unmodified, resolved blank template. The script expects the installed official packages in its Packages directory. Do not pass a personal map or a template containing credentials or custom third-party packages.
- Git, Python 3.9+ and a clean WorldCheck checkout (clone the repository rather than using an extracted release archive; the acceptance tools are checkout-only). The host may need internet access for Unity Package Manager's ordinary dependencies, including Unity Test Framework 1.1.33 if no test framework is already set. No license or login credentials are accepted by the runner.

## Run (outside your map)

From the checkout root, first produce the package in a new folder **outside** the checkout. Use a fresh run directory each time; the runner refuses to reuse prior evidence. The generated package version is in package.json. Paths below are examples.

**Windows quick start / 推荐（PowerShell，无需更改脚本执行策略）**

从仓库根目录运行下面一条命令，将模板和编辑器路径改为你的实际路径。默认仍在系统临时目录运行；若 SDK 包含很深的目录，建议直接指定短路径的现有可写目录；终端第一行给出独立结果目录。下面是中国版兼容性检查，使用国际版时删掉 --editor-version 2022.3.22f1c1；将 --work-root 改为实际存在且可写的短目录，或者省略以保留默认行为。

~~~powershell
py -3 'Tools~/acceptance/start.py' --template 'D:\VCC\BlankWorld' --unity 'D:\UnityChina\Editor\Unity.exe' --editor-version 2022.3.22f1c1 --work-root 'D:\'
~~~

**Windows 深路径恢复 / deep SDK paths**

When copying the official Worlds SDK (for example, deeply nested ClientSim assets), Windows may report WinError 3 (path not found) or 206 (name too long), even if the source files exist. First check the source path; if the destination is too long, choose a writable, already-existing short folder or drive root such as `D:\` with **--work-root**. The launcher creates a new short-named wcqa-* directory under it and leaves every previous run untouched. If the source itself is too deep, create a fresh blank Worlds template at a shorter path. This recovery only shortens the staged project and evidence paths; it does not change Windows' long-path policy, TEMP environment, SDK files, or Unity's own cache locations. For failures after the copy stage, inspect the Unity step log. When calling run.py directly, choose a fresh short output path instead.

**Windows / PowerShell (explicit output paths)**

~~~powershell
$work = Join-Path $env:TEMP ("worldcheck-" + [guid]::NewGuid())
py -3 'Tools~/pack.py' "$work/packages"
if ($LASTEXITCODE -ne 0) { throw "Packaging failed" }
$tgz = (Get-ChildItem "$work/packages" -Filter '*.tgz' -File).FullName
py -3 'Tools~/acceptance/run.py' --template 'D:\VCC\BlankWorld' --unity 'C:\Program Files\Unity\Hub\Editor\2022.3.22f1\Editor\Unity.exe' --package "$tgz" --output "$work/run"
if ($LASTEXITCODE -ne 0) { throw "Not verified: inspect the newest run log" }
~~~

For a local China editor, substitute its Unity.exe path and append **--editor-version 2022.3.22f1c1**. Do not rename the executable or edit ProjectVersion.txt to disguise a difference.

**macOS / Linux**

~~~sh
work="$(mktemp -d)" || exit 1
python3 'Tools~/pack.py' "$work/packages" || exit 1
# On Linux, use the path to Editor/Unity instead.
unity='/Applications/Unity/Hub/Editor/2022.3.22f1/Unity.app/Contents/MacOS/Unity'
python3 'Tools~/acceptance/run.py' --unity "$unity" --template '/path/to/BlankWorld' \
  --package "$work/packages/"*.tgz --output "$work/run"
~~~

On all platforms, 0 means the complete automated sequence passed, 1 means not verified. Use --timeout SECONDS to change the per-invocation time limit (default 1800). Unity exit codes inside the runner are intentionally different. When Unity fails early, inspect the per-step log rather than changing expected results or adding -quit to -runTests.

## If SDK packages resolve but the Editor template is not initialized

The official Worlds SDK 3.10.7 editor assembly requires the `UDON` scripting define for the active build target. An isolated template assembled from package files alone may lack it. Prefer a VCC-created blank Worlds project, finish SDK initialization in the installed Editor, and verify its active target before closing. A resolved Packages folder by itself is insufficient.

For advanced manual setup of a **disposable blank Worlds template only**, the installed SDK 3.10.7 exposes its own initialization entry point, `VRC.Editor.EnvConfig.SetActiveSDKDefines()`. Let the SDK set the official project-specific symbols; do not guess or copy a list of symbols from another project. For example, on Windows (substitute actual paths):

```powershell
& 'D:\Unity\2022.3.22f1\Editor\Unity.exe' -batchmode -nographics -projectPath 'D:\VCC\BlankWorld' -executeMethod VRC.Editor.EnvConfig.SetActiveSDKDefines -quit -logFile 'D:\worldcheck-template-init.log'
```

Then allow the Editor to finish compilation/initialization in that blank template, close it, and run acceptance in a fresh work directory. Never use that template-setup command on a personal world as part of this procedure. WorldCheck's runner only diagnoses the verified missing define; it never changes scripting defines, SDK package files or the original template.

## What it actually does

1. Copies only **Packages** and **ProjectSettings** from the specified blank template into a new project. Does not copy Assets, Library, UserSettings or existing scenes. Rejects linked package/settings paths and external file: dependencies in the template manifest. Installs the given tgz by local file dependency and adds com.pasukalu.worldcheck to testables in the **copy**. Does not modify the blank template. Unity/VPM packages stay local: do not upload or redistribute the run directory.
2. Loads the real SDK and generates two tiny, saved local-only scenes in the copy. Checks the **running** editor and resolved SDK/package versions, not just template metadata. Restarts the Editor to verify that the Worlds SDK scene-template pipeline resolves and a normal save of an isolated synthetic scene succeeds. For SDK 3.10.7, a missing active-target UDON define stops immediately with setup guidance. Only a still-importing MonoScript class with no such missing-define diagnosis may trigger one extra restart; persistent or unrelated failures stop before tests. No logs are muted.
3. Runs the full **Pasukalu.WorldCheck.Editor.Tests** assembly (no filter). Checks fresh NUnit XML for all 25 named baseline/hardening/usability cases, any additional cases, no skips/failures and no other assembly's tests. The launcher passes a dedicated batch-only fixture flag: only in the prepared disposable project, with no dirty scenes, fixtures reopen the saved synthetic Green scene if an untitled scene appears on startup. Multi-scene tests use saved copies of synthetic scenes rather than attempting additive creation beside an untitled scene. Only fixture-owned scenes are changed; pre-existing edited scenes are not closed or saved. See [Unity Test Framework command-line options](https://docs.unity3d.com/Packages/com.unity.test-framework@1.1/manual/reference-command-line.html).
4. Executes the public **WorldCheck.Editor.Batch.Run** entry point on each scene. Missing descriptor and missing render mesh → exit 1, WC001 and WC010; a descriptor over solid ground with no broken renderer → exit 0, neither finding. Each run must write exactly one matching JSON + HTML report, including the installed package version, scene, profile, count, blocker summary, ordered rule/severity/message/path fields, inventory and settings. Non-finite JSON values are rejected. A nonexistent scene must reach the package, exit 2 and create no report. These are scene-level red/green controls, not a runtime or GPU benchmark.
5. Only after all checks pass, writes **summary.json**, with actual versions, package SHA-256, test count and rule IDs. editmode.xml is the NUnit evidence; prepare/ready/editmode/red/green/invalid each have an independent log (and ready-retry if used). Failure leaves evidence in place and no success summary. Review logs for private paths or machine details before sharing. No external service, build, upload or hardware test is invoked by this runner.

## Manual inspector smoke (not part of the automatic PASS)

Open only the generated project directory in the same editor. Open Assets/WorldCheckRed.unity → **Tools → WorldCheck → World Inspector** → scan; filter **WC010** and click the result's locate button. It should select **SyntheticEmptyRenderer**. Open WorldCheckGreen.unity, rescan, clear the filter and confirm WC001 and WC010 are both gone. Export to a fresh local folder; confirm HTML displays the correct scene. Record editor/SDK version and actual outcome separately. Do not publish a scene. This covers authoring interaction, **not** Render/ClientSim, headset, SDK Build & Test, or two-client networking.

For changes to this runner, run the standard-library host regression suite: **python3 -B Tools~/acceptance/test_runner.py**. It uses a simulated launcher specifically to check rejection paths: it does not claim to run Unity.
