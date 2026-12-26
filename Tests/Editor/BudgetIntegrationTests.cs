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
        private Report Scan(ScanSettings s) => WorldScanner.Scan(scene, s);
        private static bool Has(Report r, string id) => r.findings.Any(f => f.id == id);
        private static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).FirstOrDefault(t => t != null);

        [Test] public void Hierarchy_EmptySceneAndLeafHaveNoChildRows()
        {
            var empty = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), empty);
            Assert.That(empty.hierarchy.root.Ranked(HierarchyUsage.Metric.Triangles), Is.Empty);
            var leaf = new GameObject("Leaf");
            var inventory = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), inventory);
            Assert.That(inventory.hierarchy.Find(leaf).Ranked(HierarchyUsage.Metric.Audio), Is.Empty);
        }

        [Test] public void Hierarchy_RollsUpDescendantsOnceAndSeparatesParentGeometry()
        {
            var room = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var group = new GameObject("Group");
            group.transform.SetParent(room.transform);
            GameObject.CreatePrimitive(PrimitiveType.Quad).transform.SetParent(group.transform);
            GameObject.CreatePrimitive(PrimitiveType.Cube).transform.SetParent(group.transform);
            var inventory = new Hotspots();
            var report = WorldScanner.Scan(scene, new ScanSettings(), inventory);
            var tree = inventory.hierarchy;
            var parent = tree.Find(room);
            var child = tree.Find(group);
            Assert.That(child.parent, Is.SameAs(parent));
            Assert.That(parent.parent, Is.SameAs(tree.root));
            Assert.That(parent.own[HierarchyUsage.Metric.Triangles], Is.EqualTo(12));
            Assert.That(child.total[HierarchyUsage.Metric.Triangles], Is.EqualTo(14));
            Assert.That(parent.total[HierarchyUsage.Metric.Triangles], Is.EqualTo(26));
            Assert.That(tree.root.total[HierarchyUsage.Metric.Renderers], Is.EqualTo(3));
            Assert.That(report.metrics.triangles, Is.EqualTo(26));
        }

        [Test] public void Hierarchy_MetricsMatchReportAndDoNotChangeJson()
        {
            var root = new GameObject("Effects");
            var light = root.AddComponent<Light>();
            light.lightmapBakeType = LightmapBakeType.Mixed;
            light.shadows = LightShadows.Soft;
            var emitter = new GameObject("Emitter");
            emitter.transform.SetParent(root.transform);
            var main = emitter.AddComponent<ParticleSystem>().main;
            main.maxParticles = 321;
            emitter.AddComponent<AudioSource>();
            var inventory = new Hotspots();
            var report = WorldScanner.Scan(scene, new ScanSettings(), inventory);
            var total = inventory.hierarchy.root.total;
            Assert.That(total[HierarchyUsage.Metric.Lights], Is.EqualTo(1));
            Assert.That(total[HierarchyUsage.Metric.Shadows], Is.EqualTo(1));
            Assert.That(total[HierarchyUsage.Metric.Particles], Is.EqualTo(321));
            Assert.That(total[HierarchyUsage.Metric.Audio], Is.EqualTo(1));
            var expected = new HierarchyUsage.Counts(report.metrics);
            foreach (HierarchyUsage.Metric metric in Enum.GetValues(typeof(HierarchyUsage.Metric)))
                Assert.That(total[metric], Is.EqualTo(expected[metric]));
            Assert.That(ReportJson.Encode(report), Is.EqualTo(ReportJson.Encode(Scan(new ScanSettings()))));
        }

        [Test] public void Hierarchy_RanksSameNameSiblingsBySelectedMetricWithoutTruncation()
        {
            var room = new GameObject("Room");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Prop";
            cube.transform.SetParent(room.transform);
            var sound = new GameObject("Prop");
            sound.transform.SetParent(room.transform);
            sound.AddComponent<AudioSource>();
            for (int i = 0; i < 11; i++) new GameObject("Prop").transform.SetParent(room.transform);
            var inventory = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), inventory);
            var branch = inventory.hierarchy.Find(room);
            var geometry = branch.Ranked(HierarchyUsage.Metric.Triangles);
            var audio = branch.Ranked(HierarchyUsage.Metric.Audio);
            Assert.That(geometry.Count, Is.EqualTo(13));
            Assert.That(geometry[0].owner, Is.SameAs(cube));
            Assert.That(audio[0].owner, Is.SameAs(sound));
            Assert.That(geometry.Select(n => n.label).Distinct().Count(), Is.EqualTo(13));
        }

        [Test] public void Hierarchy_OmitsExcludedBranchesAndKeepsDisabledRenderersAtZero()
        {
            var hidden = new GameObject("Hidden");
            hidden.tag = "EditorOnly";
            var preview = GameObject.CreatePrimitive(PrimitiveType.Cube);
            preview.transform.SetParent(hidden.transform);
            var inactive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            inactive.SetActive(false);
            var disabled = GameObject.CreatePrimitive(PrimitiveType.Cube);
            disabled.GetComponent<Renderer>().enabled = false;
            var inventory = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), inventory);
            var tree = inventory.hierarchy;
            Assert.That(tree.Find(preview), Is.Null);
            Assert.That(tree.Find(inactive), Is.Null);
            Assert.That(tree.root.ChildCount, Is.EqualTo(1));
            Assert.That(tree.Find(disabled).total[HierarchyUsage.Metric.Renderers], Is.Zero);
            Assert.That(tree.root.total[HierarchyUsage.Metric.Triangles], Is.Zero);
        }

        [Test] public void Hierarchy_RejectsStaleTargetsAndRebuildsAfterReparenting()
        {
            var room = new GameObject("Room");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var before = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), before);
            var node = before.hierarchy.Find(cube);
            Assert.That(node.CanLocate(scene), Is.True);
            cube.transform.SetParent(room.transform);
            var after = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), after);
            Assert.That(before.hierarchy.Find(room).total[HierarchyUsage.Metric.Triangles], Is.Zero);
            Assert.That(after.hierarchy.Find(room).total[HierarchyUsage.Metric.Triangles], Is.EqualTo(12));
            SceneManager.SetActiveScene(previous);
            Assert.That(node.CanLocate(scene), Is.False);
            SceneManager.SetActiveScene(scene);
            UnityEngine.Object.DestroyImmediate(cube);
            Assert.That(node.CanLocate(scene), Is.False);
        }

        [Test] public void ResourceUsage_GroupsSharedMeshBeyondTopTenByTotalTriangles()
        {
            for (int i = 0; i < 11; i++)
                GameObject.CreatePrimitive(PrimitiveType.Cube).name = "Tile" + i;
            GameObject.CreatePrimitive(PrimitiveType.Quad);
            var inventory = new Hotspots();
            var report = WorldScanner.Scan(scene, new ScanSettings(), inventory);
            var rows = inventory.usage.meshes;
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(rows[0].Count, Is.EqualTo(11));
            Assert.That(rows[0].triangles, Is.EqualTo(132));
            Assert.That(rows[1].triangles, Is.EqualTo(2));
            Assert.That(rows.Sum(row => row.triangles), Is.EqualTo(report.metrics.triangles));
            Assert.That(rows[0].Targets(scene).Length, Is.EqualTo(11));
        }

        [Test] public void ResourceUsage_DeduplicatesSlotsAndFollowsSharedTexturesAcrossMaterials()
        {
            var shader = Shader.Find("Unlit/Texture");
            var texture = new Texture2D(8, 4) { name = "SharedFixture" };
            var first = new Material(shader) { name = "SameName", mainTexture = texture };
            var second = new Material(shader) { name = "SameName", mainTexture = texture };
            try
            {
                var a = GameObject.CreatePrimitive(PrimitiveType.Quad);
                var b = GameObject.CreatePrimitive(PrimitiveType.Quad);
                var c = GameObject.CreatePrimitive(PrimitiveType.Quad);
                a.GetComponent<Renderer>().sharedMaterials = new[] { first, first, second };
                b.GetComponent<Renderer>().sharedMaterial = first;
                c.GetComponent<Renderer>().sharedMaterial = first;
                var inventory = new Hotspots();
                var report = WorldScanner.Scan(scene, new ScanSettings(), inventory);
                var usage = inventory.usage;
                Assert.That(usage.materials.Count, Is.EqualTo(2));
                Assert.That(usage.materials[0].asset, Is.SameAs(first));
                Assert.That(usage.materials[0].Count, Is.EqualTo(3));
                Assert.That(usage.materials[1].Count, Is.EqualTo(1));
                Assert.That(usage.textures.Single().Targets(scene), Is.EquivalentTo(new[] { a, b, c }));
                Assert.That(usage.textures.Single().Matches("sharedFIX", true), Is.True);
                Assert.That(usage.materials[1].Matches("SameName", true), Is.False);
                Assert.That(usage.materials[1].Matches("absent", false), Is.False);
                Assert.That(ReportJson.Encode(report), Is.EqualTo(ReportJson.Encode(Scan(new ScanSettings()))));
                first.mainTexture = null;
                Assert.That(usage.textures.Single().Targets(scene), Is.EqualTo(new[] { a }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test] public void ResourceUsage_SkipsDisabledInactiveAndEditorOnlyRenderers()
        {
            var live = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>().enabled = false;
            GameObject.CreatePrimitive(PrimitiveType.Cube).SetActive(false);
            GameObject.CreatePrimitive(PrimitiveType.Cube).tag = "EditorOnly";
            var inventory = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), inventory);
            Assert.That(inventory.usage.meshes.Single().Targets(scene), Is.EqualTo(new[] { live }));
            Assert.That(inventory.usage.materials.Single().Targets(scene), Is.EqualTo(new[] { live }));
        }

        [Test] public void ResourceUsage_SelectionRejectsDestroyedTargetsAndOtherActiveScenes()
        {
            var a = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var inventory = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), inventory);
            var mesh = inventory.usage.meshes.Single();
            Assert.That(mesh.path, Is.Not.Empty);
            Assert.That(mesh.Matches(mesh.path.ToUpperInvariant(), true), Is.True);
            UnityEngine.Object.DestroyImmediate(a);
            Assert.That(mesh.Targets(scene), Is.EqualTo(new[] { b }));
            SceneManager.SetActiveScene(previous);
            Assert.That(mesh.Targets(scene), Is.Empty);
            Assert.That(mesh.Targets(previous), Is.Empty);
        }

        [Test] public void ResourceUsage_ReplacingMaterialIsReflectedOnNextScan()
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var renderer = obj.GetComponent<Renderer>();
            var first = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), first);
            renderer.sharedMaterial = null;
            var second = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), second);
            Assert.That(first.usage.materials.Single().Count, Is.EqualTo(1));
            Assert.That(first.usage.materials.Single().Targets(scene), Is.Empty);
            Assert.That(second.usage.materials, Is.Empty);
            Assert.That(second.usage.meshes.Single().Count, Is.EqualTo(1));
        }

        [Test] public void ResourceUsage_RechecksMeshAndRendererBeforeSelection()
        {
            var a = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var inventory = new Hotspots();
            WorldScanner.Scan(scene, new ScanSettings(), inventory);
            var row = inventory.usage.meshes.Single();
            a.GetComponent<MeshFilter>().sharedMesh = null;
            b.GetComponent<Renderer>().enabled = false;
            c.tag = "EditorOnly";
            Assert.That(row.Targets(scene), Is.Empty);
            Assert.That(row.Count, Is.EqualTo(3));
        }

        [Test] public void MeshHotspots_KeepLargestInstancesAndBreakTiesByPath()
        {
            for (int i = 0; i < 12; i++)
                GameObject.CreatePrimitive(PrimitiveType.Cube).name = $"Block{11-i:D2}";
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var rows = new Hotspots();
            var report = WorldScanner.Scan(scene, new ScanSettings(), rows);
            Assert.That(rows.meshes.Count, Is.EqualTo(10));
            Assert.That(rows.meshes[0].owner, Is.SameAs(sphere));
            Assert.That(rows.meshes[0].rank, Is.EqualTo(report.metrics.triangles - 12 * 12));
            Assert.That(rows.meshes[1].owner.name, Is.EqualTo("Block00"));
            Assert.That(rows.meshes[9].owner.name, Is.EqualTo("Block08"));
        }

        [Test] public void MeshHotspots_CountSkinnedTrianglesAndIgnoreLineSubmeshes()
        {
            var mesh = new Mesh { name = "SyntheticMesh" };
            try
            {
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                mesh.subMeshCount = 2;
                mesh.SetIndices(new[] { 0, 1, 2 }, MeshTopology.Triangles, 0);
                mesh.SetIndices(new[] { 0, 1, 1, 2 }, MeshTopology.Lines, 1);
                var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                var rows = new Hotspots();
                var report = WorldScanner.Scan(scene, new ScanSettings(), rows);
                Assert.That(rows.meshes.Single().rank, Is.EqualTo(1));
                Assert.That(report.metrics.triangles, Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        [Test] public void TextureHotspots_DeduplicateAndUseLongestEdgeWithoutChangingReport()
        {
            var tall = new Texture2D(8, 64) { name = "TallFixture" };
            var square = new Texture2D(32, 32) { name = "SquareFixture" };
            var shader = Shader.Find("Unlit/Texture");
            var materials = new[] { new Material(shader), new Material(shader), new Material(shader) };
            try
            {
                for (int i = 0; i < materials.Length; i++)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    materials[i].mainTexture = i == 0 ? square : tall;
                    go.GetComponent<MeshRenderer>().sharedMaterial = materials[i];
                }
                var settings = new ScanSettings { maxTextureEdge = 32 };
                var reference = ReportJson.Encode(Scan(settings));
                var rows = new Hotspots();
                var report = WorldScanner.Scan(scene, settings, rows);
                Assert.That(rows.textures.Count, Is.EqualTo(2));
                Assert.That(rows.textures[0].texture, Is.SameAs(tall));
                Assert.That(rows.textures[0].rank, Is.EqualTo(64));
                Assert.That(rows.textures[0].owner.GetComponent<MeshRenderer>().sharedMaterial.mainTexture, Is.SameAs(tall));
                Assert.That(rows.textures[1].texture, Is.SameAs(square));
                Assert.That(Has(report, "WC016"), Is.True);
                Assert.That(ReportJson.Encode(report), Is.EqualTo(reference));
            }
            finally
            {
                foreach (var material in materials) UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(tall);
                UnityEngine.Object.DestroyImmediate(square);
            }
        }

        [Test] public void LightHotspots_PrioritizeShadowedPointsAndExcludeBakedOrDisabledLights()
        {
            Light Add(string name, LightType type, LightShadows shadows, LightmapBakeType bake)
            {
                var light = new GameObject(name).AddComponent<Light>();
                light.type = type;
                light.lightmapBakeType = bake;
                light.shadows = shadows;
                return light;
            }
            var plain = Add("A", LightType.Point, LightShadows.None, LightmapBakeType.Realtime);
            var spot = Add("B", LightType.Spot, LightShadows.Soft, LightmapBakeType.Mixed);
            var point = Add("C", LightType.Point, LightShadows.Hard, LightmapBakeType.Realtime);
            Add("Baked", LightType.Point, LightShadows.Soft, LightmapBakeType.Baked);
            Add("Disabled", LightType.Point, LightShadows.Soft, LightmapBakeType.Realtime).enabled = false;
            var rows = new Hotspots();
            var report = WorldScanner.Scan(scene, new ScanSettings(), rows);
            Assert.That(rows.lights.Select(x => x.owner), Is.EqualTo(new[] { point.gameObject, spot.gameObject, plain.gameObject }));
            Assert.That(report.metrics.realtimeLights, Is.EqualTo(3));
            Assert.That(report.metrics.shadowLights, Is.EqualTo(2));
        }

        [Test] public void Hotspots_ExcludeInactiveAndEditorOnlySubtrees()
        {
            var parent = new GameObject("Preview");
            var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
            child.transform.SetParent(parent.transform);
            child.AddComponent<Light>().lightmapBakeType = LightmapBakeType.Realtime;
            foreach (bool active in new[] { false, true })
            {
                parent.SetActive(active);
                if (active) parent.tag = "EditorOnly";
                var rows = new Hotspots();
                WorldScanner.Scan(scene, new ScanSettings(), rows);
                Assert.That(rows.meshes, Is.Empty);
                Assert.That(rows.textures, Is.Empty);
                Assert.That(rows.lights, Is.Empty);
            }
        }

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
