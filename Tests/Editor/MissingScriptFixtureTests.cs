using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WorldCheck.Editor;

namespace WorldCheck.Verification
{
    public class MissingScriptFixtureTests
    {
        [Test] public void DeletedPrefabReference_IsDistinctFromExplicitlyEmptyReference()
        {
            Type station = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("VRC.SDK3.Components.VRCStation", false)).FirstOrDefault(t => t != null);
            if (station == null) Assert.Ignore("Public Worlds SDK VRCStation required.");
            FixtureScenes.PrepareAdditiveStage();
            Scene before = SceneManager.GetActiveScene(), testScene = default(Scene);
            string leaf = "__WorldCheckQa_" + Guid.NewGuid().ToString("N");
            string folder = "Assets/" + leaf, scenePath = folder + "/BrokenRef.unity", prefabPath = folder + "/Exit.prefab";
            try
            {
                AssetDatabase.CreateFolder("Assets", leaf);
                testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(testScene);
                var go = new GameObject("Exit asset source");
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                UnityEngine.Object.DestroyImmediate(go);
                var stationGo = new GameObject("Station");
                var c = stationGo.AddComponent(station);
                using (var so = new SerializedObject(c))
                {
                    var slot = so.FindProperty("stationExitPlayerLocation"); Assert.That(slot, Is.Not.Null);
                    slot.objectReferenceValue = null; so.ApplyModifiedProperties();
                    Assert.That(WorldScanner.Scan(testScene,new ScanSettings()).findings.Any(x=>x.id=="WC004"),Is.False);
                    slot.objectReferenceValue = prefab.transform; so.ApplyModifiedProperties();
                }
                Assert.That(EditorSceneManager.SaveScene(testScene,scenePath),Is.True);
                EditorSceneManager.CloseScene(testScene,true);
                Assert.That(AssetDatabase.DeleteAsset(prefabPath), Is.True);
                testScene=EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Additive);
                var reloaded = testScene.GetRootGameObjects().Single(o=>o.name=="Station").GetComponent(station);
                using(var so = new SerializedObject(reloaded))
                {
                    var slot=so.FindProperty("stationExitPlayerLocation");
                    Assert.That(slot.objectReferenceValue, Is.Null);
                    if(slot.objectReferenceInstanceIDValue==0)
                        Assert.Ignore("Unity normalized the broken pointer to None on this import; WC004 only claims detectable lost pointers.");
                }
                Assert.That(WorldScanner.Scan(testScene,new ScanSettings()).findings.Any(x=>x.id=="WC004"),Is.True);
            }
            finally
            {
                if (before.IsValid() && before.isLoaded) SceneManager.SetActiveScene(before);
                if (testScene.IsValid() && testScene.isLoaded) EditorSceneManager.CloseScene(testScene,true);
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }

        // Requires a disposable test project with text serialization enabled. Never changes serialization settings.
        // GUID substitution applies only to our newly-created temporary fixture, never to an existing asset.
        [Test] public void LostScriptGuid_IsReportedByScanner_AndRestoringGuidClearsIt()
        {
            if (EditorSettings.serializationMode != SerializationMode.ForceText)
                Assert.Ignore("Fixture requires text serialization; settings were not changed.");
            Type station = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("VRC.SDK3.Components.VRCStation", false)).FirstOrDefault(t => t != null);
            if (station == null) Assert.Ignore("Public Worlds SDK VRCStation required.");
            FixtureScenes.PrepareAdditiveStage();
            Scene before = SceneManager.GetActiveScene(), testScene = default(Scene);
            string leaf = "__WorldCheckQa_" + Guid.NewGuid().ToString("N");
            string folder = "Assets/" + leaf, path = folder + "/BrokenScript.unity";
            string absolute = Path.Combine(Application.dataPath, leaf, "BrokenScript.unity");
            string fresh = Guid.NewGuid().ToString("N");
            try
            {
                AssetDatabase.CreateFolder("Assets", leaf);
                testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(testScene);
                var ob = new GameObject("Fixture");
                var script = MonoScript.FromMonoBehaviour((MonoBehaviour)ob.AddComponent(station));
                string scriptGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
                Assert.That(scriptGuid, Has.Length.EqualTo(32));
                Assert.That(AssetDatabase.GUIDToAssetPath(fresh), Is.Empty);
                Assert.That(EditorSceneManager.SaveScene(testScene, path), Is.True);
                var original = File.ReadAllText(absolute);
                Assert.That(original, Does.Contain("guid: " + scriptGuid));
                EditorSceneManager.CloseScene(testScene, true);
                File.WriteAllText(absolute, original.Replace("guid: " + scriptGuid, "guid: " + fresh));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                testScene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                Assert.That(testScene.GetRootGameObjects().Any(go => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go)>0),Is.True);
                Assert.That(WorldScanner.Scan(testScene,new ScanSettings()).findings.Any(f=>f.id=="WC003"), Is.True);
                EditorSceneManager.CloseScene(testScene, true);
                File.WriteAllText(absolute, original);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                testScene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                Assert.That(WorldScanner.Scan(testScene,new ScanSettings()).findings.Any(f=>f.id=="WC003"), Is.False);
            }
            finally
            {
                if (before.IsValid() && before.isLoaded) SceneManager.SetActiveScene(before);
                if (testScene.IsValid() && testScene.isLoaded) EditorSceneManager.CloseScene(testScene,true);
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
