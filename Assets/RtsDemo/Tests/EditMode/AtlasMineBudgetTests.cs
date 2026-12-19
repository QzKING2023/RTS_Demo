using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasMineBudgetTests
    {
        sealed class Observer : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine atlas = new();
            public Faction Faction => Faction.Atlas;
            public readonly uint[] Seen = new uint[8];
            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                var seat = context.Seat.SeatIndex;
                if (Seen[seat] == 0 && context.Observation.Deposits.Count > 0) Seen[seat] = context.Tick;
                atlas.Apply(plan, context);
            }
        }

        [Test]
        public void OriginalMapKeepsTheMineFundedBeforeAndAfterDiscovery(
            [Values(AtlasOpeningVersion.LegacyC0, AtlasOpeningVersion.BudgetOnly)] AtlasOpeningVersion version)
        {
            var config = AtlasOpeningFixture.Config(2, 42, version);
            using var game = new SpectatorEntryFixture(config);
            var observer = new Observer();
            game.Manager.World.GetExistingSystemManaged<StrategicAiSystem>().Registry.Register(observer);
            var spent = new double[8];
            bool legacy = version == AtlasOpeningVersion.LegacyC0;
            bool buildingPower = false, tankStarted = false, travelling = false;
            for (int i = 0; i < 480; i++)
            {
                game.Step();
                var tick = game.State.Tick;
                foreach (var e in game.Manager.GetBuffer<SeatEconomy>(game.Match))
                {
                    int seat = e.SeatIndex;
                    if (seat != 0 && seat != 5) continue;
                    spent[seat] += e.MassSpent;
                    float2 unpaid = default;
                    foreach (var order in game.Manager.GetBuffer<WorkOrder>(game.Match))
                    {
                        if (order.SeatIndex != seat || order.Status > WorkStatus.Paused) continue;
                        if (seat == 5 && tick == observer.Seen[seat] && order.UnitId == 109 && order.Progress > 0)
                            buildingPower = true;
                        if (seat == 0 && observer.Seen[seat] == 0 && order.UnitId == 111 && order.Progress > 0)
                            tankStarted = true;
                        // All C0 orders in this opening cost 35 mass and 120 energy.
                        unpaid += new float2(35 - order.InvestedMass, 120 - order.InvestedEnergy);
                    }
                    if (legacy) continue;
                    string label = $"{config.MapPreset} seed=42 {version} seat={seat} tick={tick} " +
                        $"spent={spent[seat]} stored={e.MassStored}/{e.EnergyStored} unpaid={unpaid}";
                    Assert.That(spent[seat] + e.MassStored, Is.EqualTo(210).Within(.002), label);
                    Assert.That(e.MassStored - unpaid.x, Is.GreaterThanOrEqualTo(34.998f), label);
                    Assert.That(e.EnergyStored - unpaid.y, Is.GreaterThanOrEqualTo(119.998f), label);
                }
            }
            foreach (var action in game.Manager.GetBuffer<AiDoctrineEvent>(game.Match))
                if (action.SeatIndex == 5 && action.Tick >= observer.Seen[5] &&
                    action.EventKind == AiEventKind.ObjectiveAssigned && action.Objective == AiObjectiveKind.Contest)
                    travelling = true;
            Assert.That(observer.Seen[5], Is.EqualTo(361));
            Assert.That(observer.Seen[0], Is.EqualTo(391));
            Assert.That(buildingPower, Is.True);
            Assert.That(tankStarted, Is.EqualTo(legacy));
            if (!legacy) Assert.That(travelling, Is.True);
        }

        [TestCase(35, true, AtlasOpeningVersion.Spectator)]
        [TestCase(105, false, AtlasOpeningVersion.Spectator)]
        [TestCase(35, true, AtlasOpeningVersion.Reinforcements)]
        [TestCase(35, true, AtlasOpeningVersion.Encounters)]
        [TestCase(105, false, AtlasOpeningVersion.Reinforcements)]
        [TestCase(105, false, AtlasOpeningVersion.Encounters)]
        public void FirstGeneratorReportsOnlyWhenItUsesMineFunds(int mass, bool emergency, AtlasOpeningVersion version)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106);
            seat.StartingMass = mass;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 15);
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            w.StepAiFull();
            var power = w.Events.Single(e => e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 109);
            Assert.That(w.Events.Any(e => e.EventKind == AiEventKind.EmergencyPowerThenRetryMine &&
                e.Sequence < power.Sequence && e.OrderId == power.OrderId && e.ActorSimId == power.ActorSimId),
                Is.EqualTo(emergency));
        }

        [TestCase(35, 119, false, AtlasOpeningVersion.BudgetOnly)]
        [TestCase(34, 120, false, AtlasOpeningVersion.BudgetOnly)]
        [TestCase(35, 120, true, AtlasOpeningVersion.BudgetOnly)]
        [TestCase(35, 119, false, AtlasOpeningVersion.Reinforcements)]
        [TestCase(35, 119, false, AtlasOpeningVersion.Encounters)]
        [TestCase(34, 120, false, AtlasOpeningVersion.Reinforcements)]
        [TestCase(34, 120, false, AtlasOpeningVersion.Encounters)]
        [TestCase(35, 120, true, AtlasOpeningVersion.Reinforcements)]
        [TestCase(35, 120, true, AtlasOpeningVersion.Encounters)]
        public void MineNeedsBothStocksAtAcceptance(int mass, int energy, bool expected, AtlasOpeningVersion version)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 109);
            seat.StartingMass = mass;
            seat.StartingEnergy = energy;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 15,
                deposits: new[] { new int2(3, 7) });
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            w.StepAiFull();
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 107), Is.EqualTo(expected));
        }

        [Test]
        public void AcceptedMineConsumesItsCostOnlyOnceAndReleasesTheReserve([Values(35, 70)] int mass,
            [Values(AtlasOpeningVersion.BudgetOnly, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion version)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 108, 109, 109, 109, 109);
            seat.StartingMass = mass;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 15,
                deposits: new[] { new int2(3, 7) });
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            for (int i = 0; i < 450; i++)
            {
                w.StepAiFull();
                foreach (var order in w.Orders)
                    if (order.Kind == WorkKind.Production && order.Progress > 0)
                    {
                        Assert.That(w.Orders.AsNativeArray().ToArray().Count(o => o.UnitId == 107), Is.EqualTo(1));
                        if (mass == 35) Assert.That(w.Economy[0].TotalMassGenerated, Is.InRange(1d, 40d));
                        else Assert.That(w.State.Tick, Is.EqualTo(1));
                        return;
                    }
            }
            Assert.Fail($"mined={w.Economy[0].TotalMassGenerated} mass={w.Economy[0].MassStored}");
        }
    }
}
