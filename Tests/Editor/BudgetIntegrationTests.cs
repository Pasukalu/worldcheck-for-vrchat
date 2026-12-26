using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WorldCheck.Editor;

namespace WorldCheck.Verification
{
    public class BudgetIntegrationTests
    {
        private Scene previous, scene;
        private string folder;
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
        private Report Scan(ScanSettings s) => WorldScanner.Scan(scene, s);
        private static bool Has(Report r, string id) => r.findings.Any(f => f.id == id);
        private static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).FirstOrDefault(t => t != null);

        [Test] public void RepeatedCubeCountsInstancesButSharesMaterial_RequestsNoDrawCallOrFrameratePromise()
        {
            var a = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.GetComponent<MeshRenderer>().sharedMaterial = a.GetComponent<MeshRenderer>().sharedMaterial;
            var s = new ScanSettings { triangles = 23, materials = 0 };
            var red = Scan(s);
            Assert.That(red.metrics.triangles, Is.EqualTo(24)); // 12 triangles per cube, no read/write requirement
            Assert.That(red.metrics.materials, Is.EqualTo(1)); // distinct non-null shared materials, NOT draw calls
            Assert.That(Has(red, "WC014") && Has(red, "WC015"), Is.True);
            s.triangles = 24; s.materials = 1;
            var boundary = Scan(s);
            Assert.That(Has(boundary, "WC014") || Has(boundary, "WC015"), Is.False);
            b.SetActive(false);
            var changed = Scan(s);
            Assert.That(changed.metrics.triangles, Is.EqualTo(12));
        }

        [Test] public void EditorOnlyParent_ExcludesChildRendererAndLight()
        {
            var parent = new GameObject("Author globs");
            parent.tag = "EditorOnly";
            var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
            child.transform.SetParent(parent.transform);
            var light = child.AddComponent<Light>(); light.lightmapBakeType = LightmapBakeType.Realtime;
            var s = new ScanSettings { triangles = 0, realtimeLights = 0 };
            var clean = Scan(s);
            Assert.That(Has(clean, "WC014") || Has(clean,"WC017"), Is.False);
            parent.tag = "Untagged";
            var red = Scan(s);
            Assert.That(Has(red,"WC014") && Has(red,"WC017"), Is.True);
        }

        [Test] public void AndroidAndPcUseDifferentAdvisoriesWithoutChangingEditorTarget()
        {
            for (var i = 0; i < 5; i++) {
                var l = new GameObject("Light " + i).AddComponent<Light>();
                l.lightmapBakeType = LightmapBakeType.Realtime;
            }
            var activeTarget = UnityEditor.EditorUserBuildSettings.activeBuildTarget;
            var pc = Scan(new ScanSettings());
            var android = Scan(ScanSettings.Android());
            Assert.That(pc.metrics.realtimeLights, Is.EqualTo(5));
            Assert.That(android.metrics.realtimeLights, Is.EqualTo(5));
            Assert.That(Has(pc,"WC017"), Is.False);
            Assert.That(Has(android,"WC017"), Is.True);
            Assert.That(android.findings.Single(f=>f.id=="WC017").blocking, Is.False);
            Assert.That(UnityEditor.EditorUserBuildSettings.activeBuildTarget, Is.EqualTo(activeTarget));
        }

        [Test] public void UdonAndObjectSyncInventory_CanFlagBudgetButCannotCertifyNetwork()
        {
            var udon = Find("VRC.Udon.UdonBehaviour");
            var sync = Find("VRC.SDK3.Components.VRCObjectSync");
            if (udon == null || sync == null) Assert.Ignore("Public Worlds SDK component types needed.");
            var ob = new GameObject("SyncedFixture");
            ob.AddComponent(udon); ob.AddComponent(sync);
            var strict = new ScanSettings { udonBehaviours = 0, syncedObjects = 0 };
            var red = Scan(strict);
            Assert.That(red.metrics.udonBehaviours, Is.EqualTo(1));
            Assert.That(red.metrics.syncedObjects, Is.EqualTo(1));
            Assert.That(Has(red,"WC023") && Has(red,"WC024"), Is.True);
            Assert.That(red.findings.Where(x=>x.id=="WC023"||x.id=="WC024").All(x=>!x.blocking), Is.True);
            ob.SetActive(false);
            var green = Scan(strict);
            Assert.That(Has(green,"WC023") || Has(green,"WC024"), Is.False);
        }
    }
}
