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
            bool candidate = Array.IndexOf(args, "-atlasCandidate") >= 0;
            bool tank = Array.IndexOf(args, "-tankDiagnostic") >= 0;
            if (tank && (!development || candidate))
                throw new InvalidOperationException("千辆坦克诊断包必须单独使用开发构建。");
            bool timing = Array.IndexOf(args, "-candidateFrameTiming") >= 0;
            if (timing && (!candidate || development))
                throw new InvalidOperationException("整帧计时开关仅用于非开发版正式候选包。");
            string defaultOutput = development ? "Builds/Diagnostics/RTS_Demo.exe" : "Builds/Windows/RTS_Demo.exe";
            int i = Array.IndexOf(args, "-buildOutput");
            string output = Path.GetFullPath(i < 0 ? defaultOutput : args[i+1]);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            BuildReport report;
            bool original = PlayerSettings.enableFrameTimingStats;
            try
            {
                if (timing && !original)
                {
                    PlayerSettings.enableFrameTimingStats = true;
                    if (!PlayerSettings.enableFrameTimingStats)
                        throw new InvalidOperationException("未能开启候选包整帧计时。");
                }
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scene },
                    locationPathName = output, target = BuildTarget.StandaloneWindows64,
                    options = development ? BuildOptions.Development : BuildOptions.None });
            }
            finally
            {
                if (timing && !original) PlayerSettings.enableFrameTimingStats = original;
            }
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Build " + report.summary.result);
            if (tank && (report.summary.options & BuildOptions.Development) == 0)
                throw new InvalidOperationException("实际构建未启用开发模式。");
            if (candidate || tank)
            {
                var data = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data");
                File.WriteAllText(Path.Combine(data, "build-guid.txt"), report.summary.guid.ToString().ToLowerInvariant());
            }
        }
    }
}
