using System;
using RtsDemo.AI;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // One optional experiment at the ordinary match boundary. Never copied into
    // MatchLaunchConfig, so a plain launch or rematch still uses the original AI.
    [Serializable]
    public sealed class FirstOrderExperiment
    {
        [SerializeField] string Map = "", Purpose = "", Target = "";
        [SerializeField] int Seed = -1, Tick = -1, Seat = -1, FactoryId = -1;

        FirstOrderExperiment() { }

        public bool NeedsTarget => Target == "FirstPair";
        FirstOrderTarget Location => new((uint)Tick, (byte)Seat, (uint)FactoryId);
        string Opening => $"Ordinary/{Map}/{Seed}/Atlas-vs-Atlas";

        public static FirstOrderExperiment FromJson(string json)
        {
            var experiment = new FirstOrderExperiment();
            JsonUtility.FromJsonOverwrite(json, experiment);
            if (experiment.Map != nameof(MapPreset.TwinStraits) || experiment.Seed != 42 ||
                experiment.Purpose != "DiagnosticOnly")
                throw new ArgumentException("03A uses only TwinStraits seed 42 for diagnostics.");
            if (experiment.Tick < 0 || experiment.Tick > FirstOrderReport.TickLimit ||
                experiment.Seat is not (0 or 4) || experiment.FactoryId < 0 ||
                (experiment.Location.Specified ? experiment.Target != "Exact" : !experiment.NeedsTarget))
                throw new ArgumentException("Use FirstPair with zero coordinates or Exact with Tick, Seat (0 or 4) and FactoryId.");
            return experiment;
        }

        public FirstOrderExperiment Resolve(FirstOrderTrace opening)
        {
            if (!NeedsTarget || opening == null || opening.Opening != Opening || opening.Seed != Seed ||
                opening.Branch != FirstOrderPolicy.C0 || opening.TargetTick != 0)
                throw new InvalidOperationException("Resolve FirstPair from an untargeted C0 run of this opening.");
            int index = FirstOrderOpportunities.Summarize(opening).FirstPairIndex;
            if (index < 0) throw new InvalidOperationException("No observed turn with both candidates.");
            var turn = opening.Decisions[index];
            return new FirstOrderExperiment
            {
                Map = Map, Purpose = Purpose, Target = "Exact", Seed = Seed,
                Tick = checked((int)turn.Tick), Seat = turn.Seat, FactoryId = checked((int)turn.FactoryId)
            };
        }

        internal MatchLaunchConfig CreateLaunch(FirstOrderPolicy policy)
        {
            if (policy == FirstOrderPolicy.None || !Enum.IsDefined(typeof(FirstOrderPolicy), policy))
                throw new ArgumentOutOfRangeException(nameof(policy));
            if (NeedsTarget && policy != FirstOrderPolicy.C0)
                throw new InvalidOperationException("Resolve FirstPair before launching a branch.");
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, (uint)Seed);
            config.AtlasOpening = AtlasOpeningVersion.LegacyC0;
            return config;
        }

        internal AtlasFirstOrders Attach(EntityManager manager, Entity match, FirstOrderPolicy policy) =>
            AtlasFirstOrders.Attach(manager, match, Opening, policy, Location);

        public AtlasFirstOrders Launch(SpectatorBootstrap spectator, FirstOrderPolicy policy)
        {
            spectator.LaunchMatch(CreateLaunch(policy));
            return Attach(spectator.ActiveWorld.EntityManager, spectator.ActiveMatch, policy);
        }
    }
}
