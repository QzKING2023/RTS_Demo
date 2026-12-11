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
            int i = Array.IndexOf(args, "-buildOutput");
            string output = Path.GetFullPath(i < 0 ? "Builds/Windows/RTS_Demo.exe" : args[i+1]);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scene },
                locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Build " + report.summary.result);
        }
    }
}
