using System;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Simulation;

namespace RtsDemo.Presentation
{
    public enum BenchmarkView { Sweep, Close, Full }

    public sealed partial class BenchmarkArguments
    {
        public ScenarioKind Scenario;
        public BenchmarkView View;
        public MapPreset Map;
        public int SpawnUnits;
        public Faction[] Factions;
        public int[] Domains;
        public bool Direct => Scenario >= ScenarioKind.Static;
        public bool RequiresCombat => !Direct || Scenario == ScenarioKind.Combat;

        static bool Named<T>(string value, out T option) where T : struct, Enum =>
            Enum.TryParse(value, true, out option) && option.ToString().Equals(value, StringComparison.OrdinalIgnoreCase);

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
            if (Scenario == ScenarioKind.Normal4v4 && SpawnUnits != 0)
                Errors.Add("-spawnUnits requires Growth or a direct scenario");
            if (Scenario != ScenarioKind.Normal4v4 && (SpawnUnits < 8 || SpawnUnits > 100000))
                Errors.Add("Specify -spawnUnits in [8,100000]");
            if (!Direct && Domains != null) Errors.Add("-domains requires direct deployment");
            if (Scenario == ScenarioKind.Mixed && Domains != null && Domains.Contains(0))
                Errors.Add("Mixed requires all four domains");
            Domains ??= Scenario == ScenarioKind.Mixed ? new[] { 65,10,10,15 } : new[] { 1,0,0,0 };
        }

        public MatchLaunchConfig LaunchConfig()
        {
            var config = MatchLaunchConfig.CreateDefault(4, Map, Seed);
            if (Factions != null)
                for (int i = 0; i < 8; i++) config.SetSeatFaction(i, Factions[i]);
            if (Scenario != ScenarioKind.Normal4v4)
                config.Scenario = new ScenarioDeployment(Scenario, SpawnUnits, Domains);
            return config;
        }
    }
}
