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
                Object.DestroyImmediate(deletedHere);
                Assert.IsNull(snapshot.Resolve(first, deletedId));
                var unrelated = new GameObject("Unrelated");
                Assert.IsNull(snapshot.Resolve(first, unrelated.GetInstanceID()), "Only captured finding objects may be located.");
                SceneManager.MoveGameObjectToScene(target, second);
                Assert.IsNull(snapshot.Resolve(first, id));
                Object.DestroyImmediate(target);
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
