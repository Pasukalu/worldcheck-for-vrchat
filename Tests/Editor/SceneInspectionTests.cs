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
    // Run in Unity Test Runner / EditMode in a dedicated VRChat Worlds project.
    // Only in-memory additive scenes are created. Never save or modify the user's scene.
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
            var other = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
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
}
