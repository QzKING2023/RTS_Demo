using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace RtsDemo.Editor
{
    public static class WindowsStandaloneBuilder
    {
        public static void Build()
        {
            const string scene = "Assets/Scenes/Spectator.unity";
            if (!File.Exists(scene)) throw new FileNotFoundException(scene);
            var errors = BattlefieldAudit.Validate();
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
            var args = Environment.GetCommandLineArgs();
            bool development = Array.IndexOf(args, "-developmentBuild") >= 0;
            string defaultOutput = development ? "Builds/Diagnostics/RTS_Demo.exe" : "Builds/Windows/RTS_Demo.exe";
            int i = Array.IndexOf(args, "-buildOutput");
            string output = Path.GetFullPath(i < 0 ? defaultOutput : args[i+1]);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scene },
                locationPathName = output, target = BuildTarget.StandaloneWindows64,
                options = development ? BuildOptions.Development : BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Build " + report.summary.result);
            if (Array.IndexOf(args, "-atlasCandidate") >= 0)
            {
                var data = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data");
                File.WriteAllText(Path.Combine(data, "build-guid.txt"), report.summary.guid.ToString().ToLowerInvariant());
            }
        }
    }
}
