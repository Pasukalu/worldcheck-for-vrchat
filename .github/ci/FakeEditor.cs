// Host-only subprocess fixture. NEVER invoke Unity, load an SDK or upload a scene.
// Build this with the real Unity-independent Model/ReportJson/Output sources.
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using WorldCheck.Editor;

internal static class FakeEditor
{
    private static string Arg(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException("Missing simulated Editor argument: " + name);
        return args[index + 1];
    }

    public static int Main(string[] args)
    {
        if (!args.Contains("-batchmode") || !args.Contains("-nographics"))
            throw new ArgumentException("Expected batch host fixture invocation");
        var log = Arg(args, "-logFile");
        File.WriteAllText(log, "SIMULATED EDITOR - no Unity execution\n");
        var project = Arg(args, "-projectPath");
        using var fixture = JsonDocument.Parse(File.ReadAllText(
            Environment.GetEnvironmentVariable("WC_HOST_FAKE_FIXTURE")));
        var version = fixture.RootElement.GetProperty("packageVersion").GetString();

        if (args.Contains("-runTests"))
        {
            if (args.Contains("-quit") || !args.Contains("-wcAcceptanceGateFixture") ||
                !File.Exists(Path.Combine(project, "Assets", "WorldCheckGreen.unity")) ||
                !File.Exists(Path.Combine(project, "worldcheck-ready.json")) ||
                Arg(args, "-testPlatform") != "EditMode" ||
                Arg(args, "-assemblyNames") != "Pasukalu.WorldCheck.Editor.Tests")
                throw new InvalidOperationException("Incorrect Unity Test Framework invocation");
            var suite = new XElement("test-suite", new XAttribute("type", "Assembly"),
                new XAttribute("name", "Pasukalu.WorldCheck.Editor.Tests.dll"));
            var omit = Environment.GetEnvironmentVariable("WC_HOST_FAKE_OMIT");
            foreach (var method in fixture.RootElement.GetProperty("methods").EnumerateArray())
            {
                var name = method.GetString();
                if (name != omit)
                    suite.Add(new XElement("test-case", new XAttribute("methodname", name),
                        new XAttribute("result", "Passed")));
            }
            new XDocument(new XElement("test-run", new XAttribute("result", "Passed"), suite))
                .Save(Arg(args, "-testResults"));
            return 0;
        }
        switch (Arg(args, "-executeMethod"))
        {
            case "WorldCheckAcceptance.Create":
                var packages = Path.Combine(project, "Packages");
                using (var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(packages, "manifest.json"))))
                {
                    if (manifest.RootElement.GetProperty("dependencies")
                            .GetProperty("com.pasukalu.worldcheck").GetString() != "file:worldcheck-under-test.tgz"
                        || !File.Exists(Path.Combine(packages, "worldcheck-under-test.tgz"))
                        || !File.Exists(Path.Combine(project, "Assets", "Editor", "WorldCheckAcceptance.cs")))
                        throw new InvalidOperationException("Missing staged package or fixture");
                }
                // Placeholder files model only the launcher contract, never a real scene.
                File.WriteAllText(Path.Combine(project, "Assets", "WorldCheckRed.unity"), "SIMULATED");
                File.WriteAllText(Path.Combine(project, "Assets", "WorldCheckGreen.unity"), "SIMULATED");
                File.WriteAllText(Path.Combine(project, "worldcheck-environment.json"),
                    JsonSerializer.Serialize(new { unity = "2022.3.22f1", worlds = "3.10.7",
                        baseSdk = "3.10.7", package = version }));
                return 0;
            case "WorldCheckAcceptance.Ready":
                File.WriteAllText(Path.Combine(project, "worldcheck-ready.json"),
                    JsonSerializer.Serialize(new { waitingForImport = false,
                        pipelineClass = "SimulatedSceneTemplatePipeline", syntheticSave = true }));
                return 0;
            case "WorldCheck.Editor.Batch.Run":
                var sceneAsset = Arg(args, "-wcScene");
                if (sceneAsset == "Assets/DoesNotExist.unity")
                {
                    File.AppendAllText(log, "WorldCheck could not complete: synthetic absent scene\n");
                    return 2;
                }
                if (Arg(args, "-wcPlatform") != "PC")
                    throw new InvalidOperationException("Unexpected synthetic profile");
                var scene = Path.GetFileNameWithoutExtension(sceneAsset);
                var report = new Report { scene = scene, settings = new ScanSettings(), platform = "PC", version = version };
                if (scene == "WorldCheckRed")
                {
                    report.Add("WC001");
                    report.Add("WC010", "SyntheticEmptyRenderer <&> 光🌙");
                }
                else if (scene != "WorldCheckGreen")
                    throw new InvalidOperationException("Unexpected synthetic scene");
                report.Finish();
                Output.Save(report, Arg(args, "-wcOutput"));
                return report.HasBlockers ? 1 : 0;
            default:
                throw new InvalidOperationException("Unexpected simulated Editor method");
        }
    }
}
