using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WorldCheck.Editor;

namespace WorldCheck.Verification
{
    // Unity rejects additive creation while an untitled scene is open.
    [SetUpFixture]
    public class BatchSceneSetup
    {
        private string path;

        [OneTimeSetUp]
        public void Prepare()
        {
            bool needsAnchor = SceneManager.sceneCount == 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                needsAnchor |= string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path);
            if (!needsAnchor) return;
            // A fresh VCC import can load the template alongside an untitled
            // scene. Only reset the layout in a dedicated batch test process.
            Assert.That(Application.isBatchMode, Is.True,
                "Open a saved scene in a disposable Worlds project before running these tests.");
            Debug.Log($"WorldCheck QA: creating a batch anchor for {SceneManager.sceneCount} startup scene(s).");
            var empty = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            path = "Assets/__WorldCheckQa_" + Guid.NewGuid().ToString("N") + ".unity";
            Assert.That(EditorSceneManager.SaveScene(empty, path), Is.True);
        }

        [OneTimeTearDown]
        public void Cleanup()
        {
            if (path == null) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.That(UnityEditor.AssetDatabase.DeleteAsset(path), Is.True);
        }
    }

    // Run in Unity Test Runner / EditMode in a dedicated VRChat Worlds project.
    // Only synthetic scenes are saved. Never save or modify the user's scene.
    public class SceneInspectionTests
    {
        private Scene previous, scene;
        private static readonly Vector3 Anchor = new Vector3(611, 5, 733);

        [SetUp] public void SetUp()
        {
            previous = SceneManager.GetActiveScene();
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
        }

        [TearDown] public void TearDown()
        {
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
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

        [Test] public void Demo_WithUntitledScene_LeavesExistingWorkUntouched()
        {
            var marker = ObjectAt("UnsavedMarker", Anchor);
            var count = SceneManager.sceneCount;
            Demo.Open();
            Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
            Assert.That(marker && marker.scene == scene, Is.True);
            Assert.That(scene.path, Is.Empty);
        }

        [Test] public void Rescan_ReportsNetChangesByRuleIncludingDisappearingFindings()
        {
            var empty = Scan();
            Assert.That(FindingView.Changes(null, empty), Is.Null);
            var first = ObjectAt("First", Anchor);
            first.AddComponent<MeshFilter>();
            first.AddComponent<MeshRenderer>();
            var second = ObjectAt("Second", Anchor);
            second.AddComponent<MeshFilter>();
            second.AddComponent<MeshRenderer>();
            var broken = Scan();
            var added = FindingView.Changes(empty, broken);
            Assert.That(added["WC010"], Is.EqualTo(2));
            Assert.That(added.ContainsKey("WC001"), Is.False);
            first.name = "Renamed";
            second.transform.SetAsFirstSibling();
            Assert.That(FindingView.Changes(broken, Scan()), Is.Empty);
            UnityEngine.Object.DestroyImmediate(first);
            UnityEngine.Object.DestroyImmediate(second);
            Assert.That(FindingView.Changes(broken, Scan())["WC010"], Is.EqualTo(-2));
            Assert.That(broken.findings.Count(f => f.id == "WC010"), Is.EqualTo(2));
        }

        [Test] public void Rescan_DoesNotCompareDifferentBudgetsPlatformsOrDisabledRules()
        {
            var before = Scan();
            var settings = new ScanSettings { triangles = 100 };
            Assert.That(FindingView.Changes(before, WorldScanner.Scan(scene, settings)), Is.Null);
            Assert.That(FindingView.Changes(before, WorldScanner.Scan(scene, ScanSettings.Android())), Is.Null);
            var muted = new ScanSettings { disabledWarnings = new[] { "WC010" } };
            Assert.That(FindingView.Changes(before, WorldScanner.Scan(scene, muted)), Is.Null);
        }

        [Test] public void SeverityAndSearch_CombineWithoutChangingTheFullReport()
        {
            var report = new Report { settings = new ScanSettings() };
            report.Add("WC001");
            report.Add("WC010", "Room/Panel");
            report.Add("WC029", "Room", 0, "SyntheticDetail");
            var matches = report.findings.Where(f => FindingView.Matches(f, "Warning", "room")).ToArray();
            Assert.That(matches.Single().id, Is.EqualTo("WC010"));
            Assert.That(FindingView.Matches(report.findings[0], "Error", "wc001"), Is.True);
            Assert.That(FindingView.Matches(report.findings[2], "Info", "syntheticdetail"), Is.True);
            Assert.That(report.findings.Count(f => FindingView.Matches(f, null, "")), Is.EqualTo(3));
            Assert.That(report.HasBlockers, Is.True);
        }

        [Test] public void MatchingTargets_DeduplicateAndRejectDeletedOrForeignObjects()
        {
            var target = ObjectAt("Panel", Anchor);
            var row = new Finding { instanceId = target.GetInstanceID() };
            var rows = new[] { row, row, new Finding() };
            Assert.That(FindingView.Targets(scene, rows), Is.EqualTo(new[] { target }));
            SceneManager.SetActiveScene(previous);
            Assert.That(FindingView.Targets(scene, rows), Is.Empty);
            Assert.That(FindingView.Targets(previous, rows), Is.Empty);
            SceneManager.SetActiveScene(scene);
            UnityEngine.Object.DestroyImmediate(target);
            Assert.That(FindingView.Targets(scene, rows), Is.Empty);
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
            var path = "Assets/__WorldCheckQa_" + Guid.NewGuid().ToString("N") + ".unity";
            Scene other = default;
            try
            {
                Assert.That(EditorSceneManager.SaveScene(scene, path), Is.True);
                other = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                Descriptor();
                Floor(other);
                Assert.That(Has(Scan(), "WC007"), Is.True, "default physics world is shared by additive scenes");
                Floor();
                Assert.That(Has(Scan(), "WC007"), Is.False);
            }
            finally
            {
                if (other.IsValid() && other.isLoaded) EditorSceneManager.CloseScene(other, true);
                EditorSceneManager.CloseScene(scene, true);
                Assert.That(UnityEditor.AssetDatabase.DeleteAsset(path), Is.True);
            }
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
}
