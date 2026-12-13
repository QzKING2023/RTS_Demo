using System;
using System.IO;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Editor
{
    public static class BatchMatchCli
    {
        [Serializable]
        private sealed class Spec
        {
            public string Scenario;
            public int SeatsPerTeam;
            public MapPreset MapPreset;
            public uint BaseSeed;
            public BatchSeedStrategy SeedStrategy;
            public BatchMapStrategy MapStrategy;
            public int MatchCount;
            public SeatLaunchSpec[] Seats;
        }

        // -batchmode -executeMethod RtsDemo.Editor.BatchMatchCli.Run -batchSpec spec.json -batchOutput ledger.json
        // Optional: -batchCsv directory. Seats lists the participating seats with SeatIndex, TeamIndex, and Faction.
        public static void Run()
        {
            int exitCode = 0;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                var request = ParseSpec(File.ReadAllText(Argument(args, "-batchSpec", true)));
                string output = Argument(args, "-batchOutput", true);
                string csv = Argument(args, "-batchCsv", false);
                const string catalogPath = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";
                var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(catalogPath);
                if (catalog == null) throw new FileNotFoundException("Spectator catalog missing.", catalogPath);
                using var runner = BatchMatchRunner.Start(request, output, catalog);
                while (runner.Status == BatchRunStatus.Running)
                {
                    int before = runner.Completed;
                    runner.Advance(256);
                    if (runner.Completed != before)
                    {
                        var record = runner.Ledger.Records[before];
                        Debug.Log(FormattableString.Invariant($"Batch {runner.Completed}/{runner.Target} | {record.Scenario} | {record.MapId} | winner {record.WinningTeam} | {record.DurationSeconds:F2}s"));
                    }
                }
                if (runner.Status != BatchRunStatus.Completed) throw runner.Error;
                if (csv != null) runner.Ledger.ExportCsv(csv);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                exitCode = 1;
            }
            EditorApplication.Exit(exitCode);
        }

        public static BatchMatchRequest ParseSpec(string json)
        {
            var spec = JsonUtility.FromJson<Spec>(json);
            if (spec?.Seats == null) throw new ArgumentException("Specify the participating seats.", nameof(json));
            var config = spec.Scenario switch
            {
                null or "" or "Ordinary" => MatchLaunchConfig.CreateDefault(spec.SeatsPerTeam, spec.MapPreset, spec.BaseSeed),
                "Scale4v4" when spec.SeatsPerTeam == 4 => MatchLaunchConfig.CreateScale4v4(spec.MapPreset, spec.BaseSeed),
                _ => throw new ArgumentException("Use Ordinary or Scale4v4 with four seats per team.", nameof(json))
            };
            for (int i = 0; i < config.Seats.Length; i++) config.Seats[i].Enabled = false;
            foreach (var entry in spec.Seats)
            {
                int index = entry.SeatIndex;
                if (index >= config.Seats.Length || config.Seats[index].Enabled)
                    throw new ArgumentException($"Invalid or duplicate seat index {index}.", nameof(json));
                config.Seats[index] = entry;
                config.Seats[index].Enabled = true;
            }
            return new BatchMatchRequest(config, spec.MatchCount, spec.SeedStrategy, spec.MapStrategy);
        }

        private static string Argument(string[] args, string name, bool required)
        {
            int index = Array.IndexOf(args, name);
            if (!required && index < 0) return null;
            if (index < 0 || index + 1 == args.Length || args[index + 1].StartsWith("-", StringComparison.Ordinal))
                throw new ArgumentException($"Supply a path for {name}.");
            return args[index + 1];
        }
    }
}
