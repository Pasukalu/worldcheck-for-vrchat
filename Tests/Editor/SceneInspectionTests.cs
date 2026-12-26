using System;
using System.Linq;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VRC.SDKBase.Editor.BuildPipeline;
using WorldCheck.Editor;

namespace WorldCheck.Verification
{
    // Test-only ownership of synthetic scenes. Unity 2022 requires a saved scene
    // before opening another additively. Never save or close a user's edited scene.
    internal static class FixtureScenes
    {
        private static bool IsAcceptance => Environment.GetCommandLineArgs().Contains("-wcAcceptanceGateFixture");
        private const string Green = "Assets/WorldCheckGreen.unity";
        private const string Red = "Assets/WorldCheckRed.unity";

        private static void RequirePreparedAcceptance()
        {
            Assert.That(Application.isBatchMode, Is.True);
            var marker = Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                "worldcheck-environment.json");
            Assert.That(File.Exists(marker), Is.True, "Disposable acceptance preparation must run first.");
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(Green), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(Red), Is.Not.Null);
        }

        internal static void PrepareAdditiveStage(bool forceAcceptanceSeed = false)
        {
            if (PrefabStageUtility.GetCurrentPrefabStage() != null || EditorApplication.isPlayingOrWillChangePlaymode)
                Assert.Ignore("Use a disposable Worlds EditMode project in Main Stage.");
            bool untitled = SceneManager.loadedSceneCount == 0;
            for (int n = 0; n < SceneManager.sceneCount; n++)
            {
                var open = SceneManager.GetSceneAt(n);
                if (open.isLoaded && string.IsNullOrEmpty(open.path)) untitled = true;
            }
            if (!untitled && !(forceAcceptanceSeed && IsAcceptance)) return;
            if (!IsAcceptance) Assert.Ignore("Save the open scenes before running WorldCheck's isolated EditMode fixtures.");
            RequirePreparedAcceptance();
            for (int n = 0; n < SceneManager.sceneCount; n++)
                Assert.That(SceneManager.GetSceneAt(n).isDirty, Is.False, "Do not close an edited scene.");
            var saved = EditorSceneManager.OpenScene(Green, OpenSceneMode.Single);
            Assert.That(saved.IsValid() && saved.isLoaded && saved.path == Green && !saved.isDirty, Is.True);
            Assert.That(SceneManager.loadedSceneCount, Is.EqualTo(1));
        }

        internal static string CreateFolder()
        {
            var leaf = "__WorldCheckQa_" + Guid.NewGuid().ToString("N");
            var folder = "Assets/" + leaf;
            Assert.That(AssetDatabase.IsValidFolder(folder), Is.False);
            var guid = AssetDatabase.CreateFolder("Assets", leaf);
            Assert.That(AssetDatabase.GUIDToAssetPath(guid), Is.EqualTo(folder));
            return folder;
        }

        internal static void DeleteFolder(string folder)
        {
            if (!string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder))
                Assert.That(AssetDatabase.DeleteAsset(folder), Is.True, "Remove only our synthetic scene folder.");
        }

        internal static Scene CreateSavedScene(NewSceneMode mode, string path)
        {
            Assert.That(path.StartsWith("Assets/__WorldCheckQa_", StringComparison.Ordinal), Is.True);
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(path), Is.Null);
            Scene created = default;
            try
            {
                if (IsAcceptance)
                {
                    RequirePreparedAcceptance();
                    // Copy only the runner's known synthetic scene, not any user scene. Opening
                    // a saved copy avoids SceneTemplateService's editor-specific save callbacks.
                    Assert.That(AssetDatabase.CopyAsset(Red, path), Is.True);
                    created = EditorSceneManager.OpenScene(path,
                        mode == NewSceneMode.Single ? OpenSceneMode.Single : OpenSceneMode.Additive);
                    Assert.That(created.IsValid() && created.isLoaded && created.path == path, Is.True);
                    foreach (var root in created.GetRootGameObjects()) UnityEngine.Object.DestroyImmediate(root);
                }
                else
                {
                    created = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
                    Assert.That(EditorSceneManager.SaveScene(created, path), Is.True);
                }
                Assert.That(created.IsValid() && created.isLoaded && created.path == path, Is.True);
                return created;
            }
            catch
            {
                if (mode == NewSceneMode.Additive && created.IsValid() && created.isLoaded)
                    EditorSceneManager.CloseScene(created, true);
                throw;
            }
        }
    }

    // Run in Unity Test Runner / EditMode in a dedicated VRChat Worlds project.
    // Only owned temporary scene assets and in-memory changes; restore the previous active scene.
    public class SceneInspectionTests
    {
        private Scene previous, scene;
        private string folder;
        private static readonly Vector3 Anchor = new Vector3(611, 5, 733);

        [SetUp] public void SetUp()
        {
            FixtureScenes.PrepareAdditiveStage();
            previous = SceneManager.GetActiveScene();
            folder = FixtureScenes.CreateFolder();
            try
            {
                scene = FixtureScenes.CreateSavedScene(NewSceneMode.Additive, folder + "/Primary.unity");
                SceneManager.SetActiveScene(scene);
            }
            catch { TearDown(); throw; }
        }

        [TearDown] public void TearDown()
        {
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            FixtureScenes.DeleteFolder(folder);
            folder = null;
        }

        private GameObject ObjectAt(string name, Vector3 point)
        {
            var ob = new GameObject(name);
            SceneManager.MoveGameObjectToScene(ob, scene);
            ob.transform.position = point;
            return ob;
        }

        private static Type ResolvePublicType(string qualifiedName)
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Select(asm => asm.GetType(qualifiedName, false)).FirstOrDefault(type => type != null);
        }

        private Component Descriptor()
        {
            var type = ResolvePublicType("VRC.SDK3.Components.VRCSceneDescriptor");
            if (type == null) Assert.Ignore("This test needs the public VRChat Worlds SDK.");
            var component = ObjectAt("Descriptor", Anchor).AddComponent(type);
            SetPublic(component, "spawns", Array.Empty<Transform>());
            return component;
        }

        private static void SetPublic(Component component, string name, object value)
        {
            var field = component.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, "VRChat public fixture field: " + name);
            field.SetValue(component, value);
        }

        private BoxCollider Floor(Scene? target = null)
        {
            var ob = ObjectAt("Floor", Anchor + Vector3.down * 0.5f);
            if (target.HasValue) SceneManager.MoveGameObjectToScene(ob, target.Value);
            var floor = ob.AddComponent<BoxCollider>();
            floor.size = new Vector3(4, 0.4f, 4);
            return floor;
        }

        private Report Scan()
        {
            Physics.SyncTransforms();
            return WorldScanner.Scan(scene, new ScanSettings());
        }

        private static bool Has(Report report, string id) => report.findings.Any(x => x.id == id);

        [Serializable] public sealed class ManagedNode
        {
            public GameObject target;
            [SerializeReference] public ManagedNode next;
        }

        public sealed class ManagedReferenceHost : ScriptableObject
        {
            [SerializeReference] public ManagedNode root;
            [SerializeReference] public ManagedNode alias;
            [SerializeReference] public ManagedNode spare;
            public GameObject afterGraph;
        }

        [Test] public void VisibleFields_TraversesSharedAndCyclicManagedReferencesOncePerHost()
        {
            // Two managed objects are shared by multiple fields and form a cycle.
            var host = ScriptableObject.CreateInstance<ManagedReferenceHost>();
            try
            {
                var target = ObjectAt("Referenced object", Anchor);
                var a = new ManagedNode { target = target };
                var b = new ManagedNode { target = target, next = a };
                a.next = b;
                host.root = a;
                host.alias = a;
                host.spare = new ManagedNode { target = target };
                host.afterGraph = target;

                using (var so = new SerializedObject(host))
                using (var prop = so.GetIterator())
                {
                    // Bound the assertion so an accidentally reintroduced traversal loop cannot
                    // hang Unity's main thread and the entire Test Runner.
                    var paths = WorldScanner.VisibleFields(prop).Take(64)
                        .Select(p => p.propertyPath).ToArray();
                    Assert.That(paths.Length, Is.LessThan(64), "cyclic references must terminate");
                    Assert.That(paths.Count(p => p.EndsWith(".target", StringComparison.Ordinal)), Is.EqualTo(3),
                        "one visit per distinct node, including the acyclic spare");
                    CollectionAssert.Contains(paths, "afterGraph");
                }

                // A new traversal of the same host must not inherit IDs from the previous one.
                using (var so = new SerializedObject(host))
                using (var prop = so.GetIterator())
                {
                    var references = WorldScanner.VisibleFields(prop).Take(64)
                        .Where(p => p.propertyType == SerializedPropertyType.ObjectReference &&
                            p.objectReferenceValue == target).Select(p => p.propertyPath).ToArray();
                    Assert.That(references.Length, Is.EqualTo(4));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [Test] public void ReportVersionMatchesTheInstalledWorldCheckPackage()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(WorldScanner).Assembly);
            if (package == null || package.name != "com.pasukalu.worldcheck")
                Assert.Ignore("This fixture requires WorldCheck to be imported as a UPM or VPM package.");
            Assert.That(Scan().version, Is.EqualTo(package.version));
        }

        [Test] public void BuildGateRequiresAnUnambiguousLoadedAuthoringScene()
        {
            Assert.That(BuildGate.CanInspectScene(scene, 1, false), Is.True,
                "a single valid authoring scene permits explicit opt-in gating");
            Assert.That(BuildGate.CanInspectScene(scene, 1, true), Is.False, "Prefab Mode");
            Assert.That(BuildGate.CanInspectScene(default(Scene), 1, false), Is.False);

            // Leave all pre-existing user scenes alone; simulate single-scene eligibility above
            // and use two real additive scenes for the uncertain target path.
            var other = FixtureScenes.CreateSavedScene(NewSceneMode.Additive, folder + "/Other.unity");
            SceneManager.SetActiveScene(scene);
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                Assert.That(SceneManager.loadedSceneCount, Is.GreaterThan(1));
                Assert.That(BuildGate.CanInspectScene(SceneManager.GetActiveScene(),
                    SceneManager.loadedSceneCount, false), Is.False);
                Assert.That(BuildGate.CanInspectScene(preview, 1, false), Is.False,
                    "a preview scene is never a world build target");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
                EditorSceneManager.CloseScene(other, true);
            }
        }

        [Test] public void ActiveDescriptorAndFloor_ClearMissingDescriptorAndSpawnWarnings()
        {
            Assert.That(Has(Scan(), "WC001"), Is.True, "empty Worlds scene");
            Descriptor();
            Floor();
            var fixedReport = Scan();
            Assert.That(Has(fixedReport, "WC001"), Is.False);
            Assert.That(Has(fixedReport, "WC005"), Is.False, "empty list is legal descriptor fallback");
            Assert.That(Has(fixedReport, "WC007"), Is.False, "solid support below descriptor");
        }

        [Test] public void DuplicateActiveDescriptor_DetectedThenClearedByRemoval()
        {
            Descriptor();
            var second = Descriptor();
            Assert.That(Has(Scan(), "WC002"), Is.True);
            UnityEngine.Object.DestroyImmediate(second.gameObject);
            Assert.That(Has(Scan(), "WC002"), Is.False);
        }

        [Test] public void InvalidSpawnAndRespawnHeight_DetectedAndCorrected()
        {
            var descriptor = Descriptor();
            SetPublic(descriptor, "RespawnHeightY", Anchor.y + 2);
            SetPublic(descriptor, "spawns", new Transform[] { descriptor.transform, null });
            var bad = Scan();
            Assert.That(Has(bad, "WC005"), Is.True);
            Assert.That(Has(bad, "WC006"), Is.True);
            SetPublic(descriptor, "RespawnHeightY", Anchor.y - 20);
            SetPublic(descriptor, "spawns", new[] { descriptor.transform });
            var good = Scan();
            Assert.That(Has(good, "WC005"), Is.False);
            Assert.That(Has(good, "WC006"), Is.False);
        }

        [Test] public void TriggerIsNotSpawnSupport_ButSolidColliderIs()
        {
            Descriptor();
            var floor = Floor();
            floor.isTrigger = true;
            Assert.That(Has(Scan(), "WC007"), Is.True);
            floor.isTrigger = false;
            Assert.That(Has(Scan(), "WC007"), Is.False);
        }

        [Test] public void GroundInAnotherLoadedScene_DoesNotSupportInspectedSpawn()
        {
            Descriptor();
            var other = FixtureScenes.CreateSavedScene(NewSceneMode.Additive, folder + "/Other.unity");
            try
            {
                Floor(other);
                Assert.That(Has(Scan(), "WC007"), Is.True, "default physics world is shared by additive scenes");
                Floor();
                Assert.That(Has(Scan(), "WC007"), Is.False);
            }
            finally { EditorSceneManager.CloseScene(other, true); }
        }

        [Test] public void NullRendererSlot_IsNotGenericDanglingReference()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(cube, scene);
            var renderer = cube.GetComponent<MeshRenderer>();
            var original = renderer.sharedMaterials;
            renderer.sharedMaterials = new Material[] { null };
            var report = Scan();
            Assert.That(Has(report, "WC009"), Is.True);
            Assert.That(Has(report, "WC004"), Is.False, "a blank material is not a destroyed object");
            renderer.sharedMaterials = original;
            Assert.That(Has(Scan(), "WC009"), Is.False);
        }

        [Test] public void TextMeshSuppliesGeometryWithoutMeshFilter_OrdinaryRendererStillWarns()
        {
            var label = ObjectAt("World sign", Anchor);
            label.AddComponent<TextMesh>().text = "Welcome";
            Assert.That(label.GetComponent<MeshRenderer>(), Is.Not.Null);
            Assert.That(label.GetComponent<MeshFilter>(), Is.Null);
            var broken = ObjectAt("Missing geometry", Anchor);
            broken.AddComponent<MeshRenderer>();

            var report = Scan();
            Assert.That(report.metrics.renderers, Is.EqualTo(2), "both renderers still count");
            CollectionAssert.AreEquivalent(new[] { broken.GetInstanceID() },
                report.findings.Where(f => f.id == "WC010").Select(f => f.instanceId).ToArray());
        }

        [Test] public void MeshFilterExcludedFromBuild_DoesNotSupplyTriangleInventoryOrGeometry()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(cube, scene);
            var filter = cube.GetComponent<MeshFilter>();
            var flags = filter.hideFlags;
            try
            {
                var normal = Scan();
                Assert.That(normal.metrics.triangles, Is.GreaterThan(0));
                Assert.That(Has(normal, "WC010"), Is.False);
                filter.hideFlags = flags | HideFlags.DontSaveInBuild;
                var excluded = Scan();
                Assert.That(excluded.metrics.triangles, Is.Zero);
                Assert.That(excluded.findings.Any(f => f.id == "WC010" && f.instanceId == cube.GetInstanceID()), Is.True);
            }
            finally { filter.hideFlags = flags; }
        }

        [Test] public void MissingRenderMeshAndColliderMesh_AreDistinctFromMissingScripts()
        {
            var ob = ObjectAt("No mesh", Anchor);
            var filter = ob.AddComponent<MeshFilter>();
            ob.AddComponent<MeshRenderer>();
            var collider = ob.AddComponent<MeshCollider>();
            var before = Scan();
            Assert.That(Has(before, "WC010"), Is.True);
            Assert.That(Has(before, "WC011"), Is.True);
            Assert.That(Has(before, "WC003"), Is.False);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = cube.GetComponent<MeshFilter>().sharedMesh;
            filter.sharedMesh = collider.sharedMesh = mesh;
            UnityEngine.Object.DestroyImmediate(cube);
            var after = Scan();
            Assert.That(Has(after, "WC010"), Is.False);
            Assert.That(Has(after, "WC011"), Is.False);
        }
    }
    // Exercises the exact SDK callback without starting a build or contacting VRChat.
    // The disposable test project's scene setup must be saved and clean before this test.
    public class BuildGateTests
    {
        const string BlockMessage = "WorldCheck: check WC001/WC002 in Tools > WorldCheck > World Inspector. Disable the optional gate in the inspector to bypass.";
        const string AmbiguousMessage = "WorldCheck skipped the optional build gate: no unambiguous single loaded authoring scene. Inspect the intended world scene before building.";

        [Test] public void Callback_OnlyBlocksKnownSingleWorldErrorsWhenEnabled()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("VRC.SDK3.Components.VRCSceneDescriptor", false))
                .FirstOrDefault(t => t != null);
            if (type == null) Assert.Ignore("This test needs the public Worlds SDK.");
            FixtureScenes.PrepareAdditiveStage(forceAcceptanceSeed: true);
            var setup = EditorSceneManager.GetSceneManagerSetup();
            if (setup.Length == 0 || setup.Any(s => string.IsNullOrEmpty(s.path)) ||
                PrefabStageUtility.GetCurrentPrefabStage() != null || EditorApplication.isPlayingOrWillChangePlaymode)
                Assert.Ignore("Use a saved, clean disposable Worlds test project in Main Stage.");
            for (int i = 0; i < SceneManager.sceneCount; ++i)
                if (SceneManager.GetSceneAt(i).isDirty)
                    Assert.Ignore("Existing dirty scenes must not be closed by this fixture.");

            // The gate settings are EditorPrefs scoped to this project. Restore both the
            // exact prior values and absence of keys, even if an assertion fails.
            string prefix = "WorldCheck.v1." + Hash128.Compute(Application.dataPath) + ".";
            string gateKey = prefix + "gate", pcKey = prefix + "PC", androidKey = prefix + "Android";
            bool hadGate = EditorPrefs.HasKey(gateKey), oldGate = EditorPrefs.GetBool(gateKey, false);
            bool hadPc = EditorPrefs.HasKey(pcKey), hadAndroid = EditorPrefs.HasKey(androidKey);
            string oldPc = EditorPrefs.GetString(pcKey, ""), oldAndroid = EditorPrefs.GetString(androidKey, "");
            string folder = FixtureScenes.CreateFolder();
            try
            {
                var world = FixtureScenes.CreateSavedScene(NewSceneMode.Single, folder + "/GateWorld.unity");
                Assert.That(SceneManager.loadedSceneCount, Is.EqualTo(1));
                EditorPrefs.DeleteKey(pcKey);
                EditorPrefs.DeleteKey(androidKey);
                EditorPrefs.DeleteKey(gateKey);
                var gate = new BuildGate();

                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.True, "default gate is off");
                Preferences.Gate = true;
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Avatar), Is.True,
                    "even an opted-in world gate never blocks avatar requests");

                LogAssert.Expect(LogType.Error, BlockMessage);
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.False,
                    "enabled gate refuses a missing descriptor before the SDK validation");
                Preferences.Gate = false;
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.True, "explicit opt-out");
                Preferences.Gate = true;
                new GameObject("Synthetic world descriptor").AddComponent(type);
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.True,
                    "one active descriptor is not a blocker");

                var duplicate = new GameObject("Duplicate synthetic descriptor");
                duplicate.AddComponent(type);
                LogAssert.Expect(LogType.Error, BlockMessage);
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.False,
                    "enabled gate refuses multiple active descriptors");

                // Optional preflight failures must leave the SDK's own build checks in control.
                EditorPrefs.SetString(pcKey, "{\"supportDepth\":0}");
                EditorPrefs.SetString(androidKey, "{\"supportDepth\":0}");
                LogAssert.Expect(LogType.Warning,
                    new System.Text.RegularExpressions.Regex("^WorldCheck scan incomplete \\(non-blocking\\):"));
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.True);
                EditorPrefs.DeleteKey(pcKey);
                EditorPrefs.DeleteKey(androidKey);
                UnityEngine.Object.DestroyImmediate(duplicate);
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.True,
                    "the valid single world is no longer blocked");

                var other = FixtureScenes.CreateSavedScene(NewSceneMode.Additive, folder + "/Other.unity");
                SceneManager.SetActiveScene(other);
                Assert.That(world.isLoaded && SceneManager.loadedSceneCount == 2, Is.True);
                LogAssert.Expect(LogType.Warning, AmbiguousMessage);
                Assert.That(gate.OnBuildRequested(VRCSDKRequestedBuildType.Scene), Is.True,
                    "wrong active additive scene is not sufficient evidence to block a world build");
            }
            finally
            {
                if (hadGate) EditorPrefs.SetBool(gateKey, oldGate); else EditorPrefs.DeleteKey(gateKey);
                if (hadPc) EditorPrefs.SetString(pcKey, oldPc); else EditorPrefs.DeleteKey(pcKey);
                if (hadAndroid) EditorPrefs.SetString(androidKey, oldAndroid); else EditorPrefs.DeleteKey(androidKey);
                EditorSceneManager.RestoreSceneManagerSetup(setup);
                FixtureScenes.DeleteFolder(folder);
            }
        }
    }

}
