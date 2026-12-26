using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WorldCheck.Editor;

namespace WorldCheck.Verification
{
    public class InspectorSnapshotTests
    {
        [Test]
        public void InspectorRejectsPrefabPreviewAndPlayingContexts()
        {
            FixtureScenes.PrepareAdditiveStage();
            var actual=SceneManager.GetActiveScene();
            Assert.IsTrue(WorldWindow.CanScanScene(actual,false,false));
            Assert.IsFalse(WorldWindow.CanScanScene(actual,true,false));
            Assert.IsFalse(WorldWindow.CanScanScene(actual,false,true));
            Assert.IsFalse(WorldWindow.CanScanScene(default,false,false));
            var preview=EditorSceneManager.NewPreviewScene();
            try {
                Assert.IsTrue(preview.IsValid());
                Assert.IsTrue(EditorSceneManager.IsPreviewScene(preview));
                Assert.IsFalse(WorldWindow.CanScanScene(preview,false,false));
            } finally {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        [Test]
        public void WarningCsvTrimsBlankEntriesButStillRejectsBlockingAndUnknownIds()
        {
            CollectionAssert.AreEqual(new[]{"WC010","WC015"},WorldWindow.ParseWarningIds(" ,wc010, , WC015,,, "));
            Assert.AreEqual(0,WorldWindow.ParseWarningIds("   , ").Length);
            Assert.AreEqual(0,WorldWindow.ParseWarningIds(null).Length);
            var settings=new ScanSettings{disabledWarnings=WorldWindow.ParseWarningIds("wc010, ")};
            Assert.DoesNotThrow(()=>settings.Validate());
            settings.disabledWarnings=WorldWindow.ParseWarningIds("WC001, ");
            Assert.Throws<ArgumentException>(()=>settings.Validate());
            settings.disabledWarnings=WorldWindow.ParseWarningIds("unknown");
            Assert.Throws<ArgumentException>(()=>settings.Validate());
        }

        [Test]
        public void DemoEntryOpensOnlyItsOwnUnsavedSceneAndRejectsSecondDemo()
        {
            FixtureScenes.PrepareAdditiveStage();
            var original=SceneManager.GetActiveScene();
            int sceneCount=SceneManager.sceneCount;
            var originalRoots=original.GetRootGameObjects().Select(x=>x.GetInstanceID()).ToArray();
            Scene demo=default, rejected=default;
            try {
                Assert.IsTrue(Demo.TryCreate(out demo,out var error),error);
                Assert.IsTrue(demo.IsValid() && demo.isLoaded && string.IsNullOrEmpty(demo.path));
                Assert.AreEqual(demo,SceneManager.GetActiveScene());
                Assert.AreEqual(sceneCount+1,SceneManager.sceneCount);
                Assert.IsTrue(WorldWindow.CanScanScene(demo,false,false),"A normal additive scene can still be scanned explicitly.");
                Assert.IsFalse(BuildGate.CanInspectScene(demo,SceneManager.loadedSceneCount,false),"Gate must skip ambiguous additive scenes.");
                CollectionAssert.AreEquivalent(originalRoots,original.GetRootGameObjects().Select(x=>x.GetInstanceID()).ToArray());
                CollectionAssert.AreEquivalent(new[]{"Demo_Floor","Demo_EmptyMesh","Demo_Light"},
                    demo.GetRootGameObjects().Select(x=>x.name).ToArray());
                var report=WorldScanner.Scan(demo,new ScanSettings());
                Assert.IsTrue(report.findings.Any(f=>f.id=="WC001"));
                Assert.IsTrue(report.findings.Any(f=>f.id=="WC010"));

                Assert.IsFalse(Demo.TryCreate(out rejected,out error));
                Assert.IsFalse(rejected.IsValid());
                StringAssert.Contains("untitled",error);
                Assert.AreEqual(sceneCount+1,SceneManager.sceneCount);
                Assert.AreEqual(demo,SceneManager.GetActiveScene());
                Assert.AreEqual(3,demo.rootCount);
                CollectionAssert.AreEquivalent(originalRoots,original.GetRootGameObjects().Select(x=>x.GetInstanceID()).ToArray());
            } finally {
                if(original.IsValid() && original.isLoaded)SceneManager.SetActiveScene(original);
                if(rejected.IsValid() && rejected.isLoaded && rejected!=original && rejected!=demo && string.IsNullOrEmpty(rejected.path))
                    EditorSceneManager.CloseScene(rejected,true);
                if(demo.IsValid() && demo.isLoaded && demo!=original && string.IsNullOrEmpty(demo.path))
                    EditorSceneManager.CloseScene(demo,true);
            }
            Assert.AreEqual(sceneCount,SceneManager.sceneCount);
            Assert.AreEqual(original,SceneManager.GetActiveScene());
            CollectionAssert.AreEquivalent(originalRoots,original.GetRootGameObjects().Select(x=>x.GetInstanceID()).ToArray());
        }

        [Test]
        public void FiltersDoNotChangeTheFullReportOrItsCounts()
        {
            var report = new Report { settings = new ScanSettings() };
            report.Add("WC001");
            report.Add("WC010", "Stage/Floor");
            report.Add("WC029", "Stage/Descriptor");
            var snapshot = new InspectorSnapshot(default, report);

            Assert.AreEqual(3, snapshot.Count(InspectorSnapshot.Level.All));
            foreach (var level in new[] {InspectorSnapshot.Level.Error, InspectorSnapshot.Level.Warning, InspectorSnapshot.Level.Info})
                Assert.AreEqual(1, snapshot.Count(level));
            var warning = report.findings[1];
            Assert.IsTrue(InspectorSnapshot.Matches(warning, InspectorSnapshot.Level.Warning, "FLOOR"));
            Assert.IsTrue(InspectorSnapshot.Matches(warning, InspectorSnapshot.Level.All, "wc010"));
            Assert.IsFalse(InspectorSnapshot.Matches(warning, InspectorSnapshot.Level.Error, ""));
            Assert.IsFalse(InspectorSnapshot.Matches(warning, InspectorSnapshot.Level.Warning, "unrelated"));
            Assert.AreSame(report, snapshot.Report);
            Assert.AreEqual(3, snapshot.Report.findings.Count);
        }

        [Test]
        public void LargeResultSetsFilterAndPageWithoutTruncatingTheReport()
        {
            var report = new Report { settings = new ScanSettings() };
            for (int i = 0; i < 10005; i++) report.Add("WC010", i % 5 == 0 ? "SyntheticMatch" : "Other");
            var snapshot = new InspectorSnapshot(default, report);
            var filtered = snapshot.Filter(InspectorSnapshot.Level.Warning, "SyntheticMatch");
            Assert.AreEqual(2001, filtered.Count);
            Assert.AreEqual(21, InspectorSnapshot.PageCount(filtered.Count));
            Assert.AreEqual(1, InspectorSnapshot.PageCount(0));
            Assert.AreEqual(1, InspectorSnapshot.PageCount(InspectorSnapshot.PageSize));
            Assert.AreEqual(2, InspectorSnapshot.PageCount(InspectorSnapshot.PageSize + 1));
            Assert.AreSame(filtered, snapshot.Filter(InspectorSnapshot.Level.Warning, "SyntheticMatch"));
            Assert.AreEqual(0, snapshot.Filter(InspectorSnapshot.Level.Info, "").Count);
            Assert.AreEqual(10005, snapshot.Filter(InspectorSnapshot.Level.All, "").Count);
            Assert.AreEqual(10005, snapshot.Report.findings.Count);
        }

        [Test]
        public void LocateRejectsForeignScenesAndMovedOrDestroyedObjects()
        {
            FixtureScenes.PrepareAdditiveStage();
            var previous = SceneManager.GetActiveScene();
            var folder = FixtureScenes.CreateFolder();
            Scene first = default, second = default;
            try {
                first = FixtureScenes.CreateSavedScene(NewSceneMode.Additive, folder + "/First.unity");
                second = FixtureScenes.CreateSavedScene(NewSceneMode.Additive, folder + "/Second.unity");
                SceneManager.SetActiveScene(first);
                var target = new GameObject("SyntheticTarget");
                var id = target.GetInstanceID();
                var deletedHere = new GameObject("SyntheticDeletedHere");
                var deletedId = deletedHere.GetInstanceID();
                var report = new Report { settings = new ScanSettings() };
                report.Add("WC010", "SyntheticTarget", id);
                report.Add("WC010", "SyntheticDeletedHere", deletedId);
                var snapshot = new InspectorSnapshot(first, report);

                Assert.IsTrue(snapshot.IsFor(first));
                Assert.IsFalse(snapshot.IsFor(second));
                Assert.IsNull(snapshot.Resolve(second, id));
                Assert.AreSame(target, snapshot.Resolve(first, id));
                Assert.IsTrue(snapshot.CanExport(first));
                UnityEngine.Object.DestroyImmediate(deletedHere);
                Assert.IsNull(snapshot.Resolve(first, deletedId));
                var unrelated = new GameObject("Unrelated");
                Assert.IsNull(snapshot.Resolve(first, unrelated.GetInstanceID()), "Only captured finding objects may be located.");
                SceneManager.MoveGameObjectToScene(target, second);
                Assert.IsNull(snapshot.Resolve(first, id));
                UnityEngine.Object.DestroyImmediate(target);
                Assert.IsNull(snapshot.Resolve(first, id));
                snapshot.MarkStale();
                Assert.IsFalse(snapshot.CanExport(first));
                Assert.AreEqual(2, snapshot.Report.findings.Count, "An invalidated snapshot still keeps its historical findings.");
                var rescanned = new InspectorSnapshot(first, report);
                Assert.IsTrue(rescanned.CanExport(first));
                SceneManager.SetActiveScene(second);
                EditorSceneManager.CloseScene(first, true);
                Assert.IsFalse(rescanned.CanExport(second));
                Assert.IsFalse(rescanned.CanExport(first));
            } finally {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (second.IsValid() && second.isLoaded) EditorSceneManager.CloseScene(second, true);
                if (first.IsValid() && first.isLoaded) EditorSceneManager.CloseScene(first, true);
                FixtureScenes.DeleteFolder(folder);
            }
        }
    }
}
