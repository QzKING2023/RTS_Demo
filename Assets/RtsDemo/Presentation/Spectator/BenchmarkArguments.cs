using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace RtsDemo.Presentation
{
    public sealed partial class BenchmarkArguments
    {
        public bool Enabled, EqualWork, DiagnosticsEnabled, PanelEnabled, MemoryCheck;
        public int AtlasScale;
        public int Speed = 1;
        public int Width = 2560, Height = 1600, TargetUnits = 3000;
        public uint Seed = 42;
        public float DurationSeconds = 60, TimeoutSeconds = 600;
        public string ReportPath, ScreenshotDir, Revision;
        public readonly List<string> Errors = new();

        public static BenchmarkArguments Parse(params string[] tokens)
        {
            var a = new BenchmarkArguments { Enabled = Array.IndexOf(tokens, "-benchmark4v4") >= 0 };
            if (!a.Enabled) return a;
            var seen = new HashSet<string>();
            for (int i = 0; i < tokens.Length; i++)
            {
                string key = tokens[i];
                if (i == 0 && !key.StartsWith("-")) continue; // executable
                if (!seen.Add(key)) { a.Errors.Add("Duplicate argument " + key); continue; }
                if (key == "-benchmark4v4") continue;
                if (key == "-memoryCheck") { a.MemoryCheck = true; continue; }
                if (key == "-panel") { a.PanelEnabled = true; continue; }
                if (key == "-diagnostics") { a.DiagnosticsEnabled = true; continue; }
                if (i + 1 == tokens.Length || tokens[i+1].StartsWith("-"))
                { a.Errors.Add("Missing value for " + key); continue; }
                string v = tokens[++i];
                bool valid;
                switch (key)
                {
                    case "-atlasScale": valid = Positive(v, out a.AtlasScale) && a.AtlasScale is 3 or 4; break;
                    case "-scenario": valid = Named(v, out a.Scenario); break;
                    case "-spawnUnits": valid = Positive(v, out a.SpawnUnits); break;
                    case "-view": valid = Named(v, out a.View); break;
                    case "-map": valid = Named(v, out a.Map); break;
                    case "-factions": valid = a.ParseFactions(v); break;
                    case "-domains": valid = a.ParseDomains(v); break;
                    case "-revision": a.Revision = v; valid = !string.IsNullOrWhiteSpace(v); break;
                    case "-logFile": valid = true; break; // Unity player log
                    case "-width": valid = Positive(v, out a.Width); break;
                    case "-height": valid = Positive(v, out a.Height); break;
                    case "-targetUnits": valid = Positive(v, out a.TargetUnits); break;
                    case "-seed": valid = uint.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out a.Seed) && a.Seed > 0; break;
                    case "-speed": valid = Positive(v, out a.Speed) && a.Speed is 1 or 2 or 4; break;
                    case "-duration": valid = Seconds(v, out a.DurationSeconds); break;
                    case "-timeoutSeconds": valid = Seconds(v, out a.TimeoutSeconds); break;
                    case "-report":
                    case "-screenshotDir":
                        try
                        {
                            if (string.IsNullOrWhiteSpace(v)) throw new ArgumentException();
                            string path = Path.GetFullPath(v);
                            if (key == "-report") a.ReportPath = path; else a.ScreenshotDir = path;
                            valid = true;
                        }
                        catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException)
                        { valid = false; }
                        break;
                    default: a.Errors.Add("Unknown option " + key); continue;
                }
                if (!valid) a.Errors.Add("Invalid value for " + key + ": " + v);
            }
            a.EqualWork = seen.Contains("-speed");
            if (a.EqualWork)
            {
                if (seen.Contains("-duration")) a.Errors.Add("-duration and -speed are mutually exclusive");
                a.DurationSeconds = 60f / a.Speed;
            }
            if (a.PanelEnabled && !a.DiagnosticsEnabled) a.Errors.Add("-panel requires -diagnostics");
            if (a.AtlasScale is 3 or 4)
            {
                if (a.EqualWork || a.PanelEnabled || seen.Overlaps(new[] { "-scenario", "-map", "-factions",
                    "-domains", "-spawnUnits", "-targetUnits" }))
                    a.Errors.Add("-atlasScale requires an ordinary Atlas match at 1x");
                a.DiagnosticsEnabled = true;
                a.TargetUnits = 0;
                if (!seen.Contains("-duration")) a.DurationSeconds = 30;
                if (!seen.Contains("-view")) a.View = BenchmarkView.Close;
                a.Map = MapPresetSpec.RecommendedCompetitiveForSeats(a.AtlasScale);
            }
            else a.ValidateScenario();
            if (a.MemoryCheck && (a.AtlasScale != 4 || a.View != BenchmarkView.Close ||
                seen.Overlaps(new[] { "-duration", "-revision", "-screenshotDir" })))
                a.Errors.Add("-memoryCheck requires an ordinary close-view Atlas 4v4 with no capture or revision override");
            if (a.View == BenchmarkView.Mid && !a.TankCheck) a.Errors.Add("Mid requires Tank1000");
            if (a.View is BenchmarkView.Ground or BenchmarkView.Fighter &&
                (a.AtlasScale != 0 || a.Scenario != Simulation.ScenarioKind.Normal4v4 || a.EqualWork))
                a.Errors.Add("Ground and Fighter require a Normal4v4 wall-clock window at 1x");
            if (a.ReportPath == null) a.Errors.Add("Missing -report");
            if (a.AtlasScale == 0 && !a.TankCheck && a.ScreenshotDir == null) a.Errors.Add("Missing -screenshotDir");
            return a;
        }

        static bool Positive(string s, out int v) =>
            int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v) && v > 0;
        static bool Seconds(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 && !float.IsInfinity(v);
    }
}
