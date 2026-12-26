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
        public void LocateRejectsForeignScenesAndMovedOrDestroyedObjects()
        {
            var previous = SceneManager.GetActiveScene();
            Scene first = default, second = default;
            try {
                first = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                second = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(first);
                var target = new GameObject("SyntheticTarget");
                var id = target.GetInstanceID();
                var snapshot = new InspectorSnapshot(first, new Report());

                Assert.IsTrue(snapshot.IsFor(first));
                Assert.IsFalse(snapshot.IsFor(second));
                Assert.IsNull(snapshot.Resolve(second, id));
                Assert.AreSame(target, snapshot.Resolve(first, id));
                SceneManager.MoveGameObjectToScene(target, second);
                Assert.IsNull(snapshot.Resolve(first, id));
                Object.DestroyImmediate(target);
                Assert.IsNull(snapshot.Resolve(first, id));
            } finally {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (second.IsValid() && second.isLoaded) EditorSceneManager.CloseScene(second, true);
                if (first.IsValid() && first.isLoaded) EditorSceneManager.CloseScene(first, true);
            }
        }
    }
}
