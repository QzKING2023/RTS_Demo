using System;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Simulation;

namespace RtsDemo.Presentation
{
    public enum BenchmarkView { Sweep, Close, Full, Mid, Ground, Fighter }

    public partial class BenchmarkReportData
    {
        public string LoadSource, View, SeatFactions;
        public int CameraVerifiedFrames, FighterUnitId;
        public float CameraMaxPitch, FighterMaxDisplacement;
        public bool FighterMoved;
        public bool StandardCameraView => View is nameof(BenchmarkView.Ground) or nameof(BenchmarkView.Fighter);
        public int SpawnUnits, FirstTickPopulation;
        public int[] DomainWeights;

        public void DescribeScenario(BenchmarkArguments args, MatchLaunchConfig config)
        {
            RequestedSeconds = args.DurationSeconds;
            WindowMode = args.EqualWork ? "EqualWork" : "WallClock";
            RequestedTicks = args.EqualWork ? MatchState.TickRate * 60 : 0;
            TargetSpeed = args.Speed;
            TimeoutSeconds = args.TimeoutSeconds;
            Level = (args.EqualWork || args.DurationSeconds >= 60) && args.TargetUnits >= 3000 ? "Full" : "Smoke";
            DiagnosticsEnabled = args.DiagnosticsEnabled;
            Mode = DiagnosticsEnabled ? "Diagnostics" : "Timing";
            LoadSource = args.Scenario switch
            {
                ScenarioKind.Normal4v4 => "OrdinaryOpening",
                ScenarioKind.Scale4v4 => "ScaleOpening",
                ScenarioKind.Growth => "ParameterizedOpening",
                _ => "Direct"
            };
            Scenario = args.Scenario.ToString();
            Map = args.Map.ToString();
            View = args.View.ToString();
            SeatFactions = string.Join(",", config.Seats.Select(s => s.Faction));
            if (args.AtlasScale != 0)
            {
                Scenario = $"Atlas{args.AtlasScale}v{args.AtlasScale}";
                LoadSource = "AtlasOpening";
                WarmupSeconds = 3;
                SeatFactions = string.Join(",", config.Seats.Where(s => s.Enabled).Select(s => s.Faction));
            }
            SpawnUnits = args.SpawnUnits;
            DomainWeights = args.Direct ? args.Domains : null;
        }

        public void ValidateScenario(ScenarioKind kind)
        {
            if (FirstTickPopulation != SpawnUnits)
                Fail(BenchmarkStatus.InvalidLoad, $"First tick produced {FirstTickPopulation} instead of {SpawnUnits}");
            bool Sustained(Func<BenchmarkTickSample, bool> active) =>
                TickSamples.Count(active) >= Math.Max(2, (TickSamples.Count + 9) / 10);
            bool valid = kind switch
            {
                ScenarioKind.Tank1000 => TickSamples.Count > 0 && TickSamples.TrueForAll(t =>
                    t.LiveMobileUnits == ScenarioDeployment.TankCount && t.Land == t.LiveMobileUnits &&
                    t.ShotsFired == 0 && t.MovedUnits == 0),
                ScenarioKind.Static => TickSamples.TrueForAll(t => t.MovedUnits == 0 && t.ShotsFired == 0),
                ScenarioKind.March => Sustained(t => t.MovedUnits >= Math.Max(2, SpawnUnits / 20) && t.CellCrossings >= 2),
                ScenarioKind.Ramp => Sustained(t => t.RampUnits >= 2 && t.NearGoalUnits >= 10 && t.MovedUnits >= 2),
                ScenarioKind.Dense => Sustained(t => t.NearGoalUnits >= 100 && t.MovedUnits >= 2),
                ScenarioKind.Mixed => TickSamples.TrueForAll(t => t.Land > 0 && t.SeaSurface > 0 && t.Submerged > 0 && t.Air > 0),
                ScenarioKind.Wreckage => TickSamples.TrueForAll(t => t.WreckageCount >= 500),
                ScenarioKind.Lattice => TickSamples.TrueForAll(t => t.LatticeLinks >= 100),
                _ => true
            };
            if (!valid) Fail(BenchmarkStatus.InvalidLoad, $"Missing {kind} workload evidence in sampled ticks");
        }
    }

    public sealed partial class BenchmarkArguments
    {
        public ScenarioKind Scenario;
        public BenchmarkView View;
        public MapPreset Map;
        public int SpawnUnits;
        public Faction[] Factions;
        public int[] Domains;
        private bool FixedOpening => Scenario is ScenarioKind.Normal4v4 or ScenarioKind.Scale4v4;
        public bool TankCheck => Scenario == ScenarioKind.Tank1000;
        public bool Direct => AtlasScale == 0 && !FixedOpening && Scenario != ScenarioKind.Growth;
        public bool RequiresCombat => !Direct || Scenario == ScenarioKind.Combat;

        static bool Named<T>(string value, out T option) where T : struct, Enum =>
            Enum.TryParse(value, true, out option) && Enum.IsDefined(typeof(T), option) &&
            option.ToString().Equals(value, StringComparison.OrdinalIgnoreCase);

        bool ParseFactions(string value)
        {
            string[] names = value.Split(',');
            Factions = new Faction[8];
            if (names.Length != 8) return false;
            for (int i = 0; i < 8; i++)
                if (!Named(names[i], out Factions[i])) return false;
            return true;
        }

        bool ParseDomains(string value)
        {
            var weights = value.Split(',');
            Domains = new int[4];
            if (weights.Length != 4) return false;
            for (int i = 0; i < 4; i++)
                if (!int.TryParse(weights[i], out Domains[i]) || Domains[i] < 0 || Domains[i] > 10000) return false;
            return Domains.Sum() > 0;
        }

        void ValidateScenario()
        {
            if (TankCheck)
            {
                if (View != BenchmarkView.Mid || TargetUnits != ScenarioDeployment.TankCount ||
                    SpawnUnits != TargetUnits || Map != MapPreset.TwinStraits || Seed != 42 ||
                    Width != 2560 || Height != 1600 || DurationSeconds != 30 || TimeoutSeconds != 90 ||
                    EqualWork || DiagnosticsEnabled || Factions != null || Domains != null ||
                    Revision != null || ScreenshotDir != null)
                    Errors.Add("Tank1000 requires a fixed 30 s mid-view sample with a 90 s timeout");
                Factions = Enumerable.Repeat(Faction.Atlas, 8).ToArray();
            }
            if (FixedOpening && Factions != null)
                Errors.Add("-factions requires Growth or a direct scenario");
            if (FixedOpening && SpawnUnits != 0)
                Errors.Add("-spawnUnits requires Growth or a direct scenario");
            if (!FixedOpening && (SpawnUnits < 8 || SpawnUnits > 100000))
                Errors.Add("Specify -spawnUnits in [8,100000]");
            if (!Direct && Domains != null) Errors.Add("-domains requires direct deployment");
            if (Scenario == ScenarioKind.Mixed && Domains != null && Domains.Contains(0))
                Errors.Add("Mixed requires all four domains");
            Domains ??= Scenario == ScenarioKind.Mixed ? new[] { 65,10,10,15 } : new[] { 1,0,0,0 };
        }

        public MatchLaunchConfig LaunchConfig()
        {
            if (AtlasScale != 0) return MatchLaunchConfig.CreateAtlasMatch(AtlasScale, Seed);
            if (Scenario == ScenarioKind.Scale4v4) return MatchLaunchConfig.CreateScale4v4(Map, Seed);
            var config = MatchLaunchConfig.CreateDefault(4, Map, Seed);
            if (Scenario == ScenarioKind.Normal4v4) return config;
            if (Factions != null)
                for (int i = 0; i < 8; i++) config.SetSeatFaction(i, Factions[i]);
            config.Scenario = new ScenarioDeployment(Scenario, SpawnUnits, Domains);
            return config;
        }
    }
}
