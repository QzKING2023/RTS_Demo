using System.Linq;
using System.Collections.Generic;
using RtsDemo.Presentation;
using UnityEngine;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class DepositExpansionTests
    {
        static float2 Center(int2 cell) => ((float2)cell + .5f) * 4;

        static Entity OwnedExtractor(CombatTestWorld w, int2 cell, ushort unitId)
        {
            using var query = w.Manager.CreateEntityQuery(typeof(Health), typeof(UnitIdentity), typeof(UnitPose));
            using var live = query.ToEntityArray(Allocator.Temp);
            var extractor = live.ToArray().Single(e => w.Manager.GetComponentData<UnitIdentity>(e).UnitId == unitId &&
                math.all(w.Manager.GetComponentData<UnitPose>(e).Position == Center(cell)));
            Assert.That(w.Manager.GetComponentData<UnitSeatTeam>(extractor).SeatIndex, Is.Zero);
            return extractor;
        }

        [Test]
        public void AtlasReportsInsufficientFundsWithoutStartingUnpaidConstruction(
            [Values(AtlasOpeningVersion.Spectator, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion version)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 109);
            seat.StartingMass = 34;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 15,
                deposits: new[] { new int2(3, 7) });
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            for (int i = 0; i < 150; i++) w.StepAiFull();
            Assert.That(w.Orders.Length, Is.Zero);
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(34));
            Assert.That(w.Economy[0].TotalMassGenerated, Is.Zero);
            Assert.That(w.Events.Any(e => e.Tick <= 30 && e.UnitId == 107 &&
                e.EventKind == AiEventKind.MineAwaitingFunds), Is.True);
        }

        [Test]
        public void AtlasRebuildsItsOnlyMineAndRecordsTheActualIncomeGap(
            [Values(AtlasOpeningVersion.Spectator, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion version)
        {
            var mine = new int2(3, 7);
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 109, 109, 109);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 34, 7) },
                40, 16, deposits: new[] { mine });
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            for (int i = 0; i < 300 && w.Economy[0].TotalMassGenerated == 0; i++) w.StepAiFull();
            double mined = w.Economy[0].TotalMassGenerated;
            Assert.That(mined, Is.Positive);
            uint first = w.State.Tick;
            w.Manager.SetComponentData(OwnedExtractor(w, mine, 107), new Health());
            for (int i = 0; i < 30; i++) w.StepAiFull();
            Assert.That(w.Economy[0].TotalMassGenerated, Is.EqualTo(mined));
            var rebuilt = w.Events.FirstOrDefault(e => e.Tick > first && e.UnitId == 107 &&
                e.EventKind == AiEventKind.ConstructionOrdered);
            Assert.That(rebuilt.Tick, Is.InRange(first + 1, first + 30));
            for (int i = 0; i < 600 && w.Economy[0].TotalMassGenerated == mined; i++) w.StepAiFull();
            Assert.That(w.Economy[0].TotalMassGenerated, Is.GreaterThan(mined));
            Assert.That(w.Events.Single(e => e.EventKind == AiEventKind.MineIncomeStarted).Tick, Is.EqualTo(first));
            Assert.That(w.Events.Single(e => e.EventKind == AiEventKind.MineIncomeInterrupted).Tick, Is.EqualTo(first + 1));
            Assert.That(w.Events.Single(e => e.EventKind == AiEventKind.MineIncomeRestored).Tick, Is.EqualTo(w.State.Tick));
            TestContext.WriteLine($"lost={first} interrupted={first + 1} rebuild={rebuilt.Tick} restored={w.State.Tick}");
        }

        [Test]
        public void AtlasSearchChangesStanceWhenTheClosestOneIsBlocked(
            [Values(AtlasOpeningVersion.SearchOnly, AtlasOpeningVersion.Spectator, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)]
            AtlasOpeningVersion version)
        {
            var mine = new int2(3, 7);
            var seat = CombatTestWorld.Funded(0, 9, 7, 101, 106, 109, 109, 109);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 34, 7) },
                40, 16, deposits: new[] { mine });
            w.Place(w.Units[1], 30, 30);
            w.Place(w.Units[2], 14, 34);
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            w.StepAiFull();
            var closest = w.Manager.GetComponentData<LandOrder>(w.Units[1]).Destination;
            Assert.That(closest, Is.EqualTo(Center(new int2(5, 7))));
            w.Place(w.Units[3], closest.x, closest.y);
            for (int i = 0; i < 30; i++) w.StepAiFull();
            var changed = w.Events.FirstOrDefault(e => e.Tick > 1 && e.ActorSimId == 2 &&
                e.EventKind == AiEventKind.ObjectiveAssigned && e.Objective == AiObjectiveKind.Contest &&
                math.any(e.Position != closest));
            Assert.That(changed.Tick, Is.InRange(2u, 31u));
            for (int tick = 0; tick < 600 && w.Economy[0].TotalMassGenerated == 0; tick++) w.StepAiFull();
            Assert.That(w.Economy[0].TotalMassGenerated, Is.Positive);
            var order = w.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 107);
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(order.ProducerId, Is.EqualTo(2));
            Assert.That(order.Position, Is.EqualTo(Center(mine)));
            TestContext.WriteLine($"blocked=1 moved={changed.Tick} from={closest} to={changed.Position} income={w.State.Tick}");
        }

        internal sealed class MineObserver : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine atlas = new();
            public Faction Faction => Faction.Atlas;
            public readonly List<(uint tick, int2 cell)> Candidates = new();
            public readonly List<int2> VisibleDeposits = new();
            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                foreach (var cell in context.Observation.Deposits)
                {
                    Candidates.Add((context.Tick, cell));
                    if (context.Observation.Influence.Visible(cell, context.Tick)) VisibleDeposits.Add(cell);
                }
                atlas.Apply(plan, context);
            }
        }

        [Test]
        public void PausedOpeningWithoutAiKeepsPublicMineMarkersAcrossTeamsAndRematches()
        {
            var near = new int2(23, 7);
            var remote = new int2(3, 7);
            var field = new GameObject();
            try
            {
                var renderer = field.AddComponent<BattlefieldRenderer>();
                var expected = Opening(new[] { near, remote }, false);
                CollectionAssert.AreEqual(expected, Opening(new[] { near, remote }, true));
                CollectionAssert.AreEqual(expected, Opening(new[] { near, remote, near }, false));

                Vector3[] Opening(int2[] deposits, bool occupied)
                {
                    using var world = new CombatTestWorld(new[] {
                        CombatTestWorld.Funded(0, 28, 7, 175),
                        occupied ? CombatTestWorld.Funded(4, 10, 7, 175, 107) : CombatTestWorld.Funded(4, 10, 7, 175)
                    }, 40, 16, deposits: deposits);
                    if (occupied) Assert.That(world.Pose(world.Units.Length - 1).Position, Is.EqualTo(Center(remote)));
                    Assert.That(world.Manager.GetComponentData<TeamIntel>(world.Units.Last()).Team0.Mask,
                        Is.EqualTo(IntelMask.None));
                    return CheckMineMarkers(world, renderer, near, remote);
                }
            }
            finally { Object.DestroyImmediate(field); }
        }

        internal static void CheckMineMarkers(CombatTestWorld world, params int2[] deposits)
        {
            var field = new GameObject();
            try { CheckMineMarkers(world, field.AddComponent<BattlefieldRenderer>(), deposits); }
            finally { Object.DestroyImmediate(field); }
        }

        static Vector3[] CheckMineMarkers(CombatTestWorld world, BattlefieldRenderer renderer, params int2[] deposits)
        {
            var playback = new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 0 };
            playback.ApplyObserverIntel(world.Manager);
            renderer.Build(world.Definition);
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            Color color = Palette.GetColor(PaletteToken.MassDeposit);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
            Vector3[] Markers()
            {
                var colors = mesh.colors;
                var vertices = mesh.vertices;
                return mesh.GetTriangles(1).Where(i => colors[i] == color).Select(i => vertices[i]).ToArray();
            }

            var initial = Markers();
            float size = world.Definition.CellSize;
            CollectionAssert.AreEqual(deposits, initial.Select(p =>
                new int2(Mathf.FloorToInt(p.x / size), Mathf.FloorToInt(p.z / size))).Distinct().ToArray());
            foreach (int team in new[] { 1, -1, 0 })
            {
                playback.ObserverTeamIndex = team;
                playback.ApplyObserverIntel(world.Manager);
                CollectionAssert.AreEqual(initial, Markers());
            }
            return initial;
        }

        [Test]
        public void AtlasSearchKeepsApproachingALostContactWithoutReadingHiddenOccupation(
            [Values(AtlasOpeningVersion.SearchOnly, AtlasOpeningVersion.Spectator, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)]
            AtlasOpeningVersion version)
        {
            var mine = new int2(3, 7);
            CombatTestWorld Scenario(bool occupied, out MineObserver observer)
            {
                var seat = CombatTestWorld.Funded(0, 9, 7, 175, 106, 109, 109, 109);
                var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 34, 7, 175, 107) },
                    40, 16, deposits: new[] { mine }, configure: unit => unit.Combat.RadarRange = 0);
                w.Place(w.Units[1], 30, 30);
                w.Place(w.Units[2], 14, 34);
                w.EnableAi(42, 0);
                w.Ai.Registry.Register(observer = new MineObserver());
                w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
                w.StepAiFull();
                w.Place(w.Units[2], 38, 26);
                if (!occupied) w.Kill(w.Units.Length - 1);
                w.StepFull(14);
                w.Ai.Update();
                return w;
            }
            using var clear = Scenario(false, out var known);
            using var blocked = Scenario(true, out var occupied);
            Assert.That(known.Candidates.Last().cell, Is.EqualTo(mine));
            CollectionAssert.AreEqual(known.Candidates, occupied.Candidates);
            CheckMineMarkers(clear, mine);
            CheckMineMarkers(blocked, mine);
            Assert.That(blocked.Manager.GetComponentData<TeamIntel>(blocked.Units.Last()).Team0.Mask, Is.EqualTo(IntelMask.None));
            CollectionAssert.AreEqual(clear.Events, blocked.Events);
            var route = clear.Events.Last(e => e.ActorSimId == 2 && e.EventKind == AiEventKind.ObjectiveAssigned);
            Assert.That(route.Objective, Is.EqualTo(AiObjectiveKind.Contest));
            Assert.That(math.distance(route.Position, Center(mine)), Is.InRange(2f, 8f));
        }

        sealed class SiteObserver : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine atlas = new();
            public Faction Faction => Faction.Atlas;
            public bool Travel;
            public int2? Candidate;
            public bool MineFits, Visible;
            public StrategicInfluenceMap Influence;
            public uint Tick;

            public void Apply(in StrategicPlan plan, DoctrineContext c)
            {
                var cell = new int2(3, 7);
                var site = c.Center(cell);
                Candidate = c.Observation.Deposit;
                Influence = c.Observation.Influence;
                Tick = c.Tick;
                Visible = Influence.Visible(cell, c.Tick);
                Assert.That(c.Catalog.Value.TryGetById(107, out var mine));
                Assert.That(c.Catalog.Value.TryGetById(109, out var generator));
                MineFits = c.CanPlace(mine, site);
                Assert.That(c.CanPlace(mine, site), Is.EqualTo(MineFits));
                Assert.That(c.CanPlace(generator, site), Is.False);
                Assert.That(c.CanPlace(mine, site + new float2(4, 0)), Is.False);
                if (Travel) atlas.Apply(plan, c);
            }
        }

        static CombatTestWorld RemoteMine(bool occupied, SiteObserver observer)
        {
            var seat = CombatTestWorld.Funded(0, 9, 7, 175, 106, 109, 109, 109);
            var enemy = occupied ? CombatTestWorld.Funded(4, 34, 7, 175, 107) : CombatTestWorld.Funded(4, 34, 7, 175);
            var w = new CombatTestWorld(new[] { seat, enemy }, 40, 16, deposits: new[] { new int2(3, 7) },
                configure: unit =>
                {
                    unit.Combat.OpticalRange = 6;
                    unit.Combat.RadarRange = 0;
                });
            w.Place(w.Units[1], 30, 30);
            w.EnableAi(42, 0);
            w.Ai.Registry.Register(observer);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            return w;
        }

        [Test]
        public void AlliedPlanDoesNotReserveRemoteMineForOtherSeats()
        {
            AiDoctrineEvent[] Decide(bool planned)
            {
                var mine = new int2(3, 7);
                using var w = new CombatTestWorld(new[] {
                    CombatTestWorld.Funded(0, 9, 7, 175, 106, 109, 109, 109),
                    CombatTestWorld.Funded(1, 22, 7, 175, 106),
                    CombatTestWorld.Funded(4, 34, 7, 175),
                    CombatTestWorld.Funded(5, 34, 12, 175)
                }, 40, 16, deposits: new[] { mine });
                w.Place(w.Units[1], 30, 30);
                w.EnableAi(42, 0);
                var observer = new SiteObserver { Travel = true };
                w.Ai.Registry.Register(observer);
                w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
                if (planned)
                    w.Orders.Add(new WorkOrder { Id = 50, SeatIndex = 1, ProducerId = 7,
                        Kind = WorkKind.Construction, UnitId = 107, Position = Center(mine), Status = WorkStatus.Active });
                w.Ai.Update();
                Assert.That(observer.Candidate, Is.EqualTo(mine));
                Assert.That(observer.MineFits, Is.True);
                Assert.That(w.Events.Any(e => e.ActorSimId == 2 && e.Objective == AiObjectiveKind.Contest));
                return w.Events;
            }
            CollectionAssert.AreEqual(Decide(false), Decide(true));
        }

        [Test]
        public void HiddenExtractorDoesNotChangeRemotePlacementTravelOrSpending()
        {
            var a = new SiteObserver { Travel = true };
            var b = new SiteObserver { Travel = true };
            using var clear = RemoteMine(false, a);
            using var occupied = RemoteMine(true, b);
            clear.StepFull(15);
            occupied.StepFull(15);
            clear.StepAiFull();
            occupied.StepAiFull();
            foreach (var observation in new[] { a, b })
            {
                Assert.That(observation.Visible, Is.False);
                Assert.That(observation.Candidate, Is.EqualTo(new int2(3, 7)));
                Assert.That(observation.MineFits, Is.True);
            }
            var route = clear.Events.Last(e => e.ActorSimId == 2 && e.EventKind == AiEventKind.ObjectiveAssigned);
            Assert.That(route.Objective, Is.EqualTo(AiObjectiveKind.Contest));
            Assert.That(math.distance(route.Position, Center(new int2(3, 7))), Is.InRange(2f, 8f));
            CollectionAssert.AreEqual(clear.Events, occupied.Events);
            Assert.That(clear.Pose(1).Position, Is.EqualTo(occupied.Pose(1).Position));
            Assert.That(clear.Economy[0].MassStored, Is.EqualTo(occupied.Economy[0].MassStored));
            Assert.That(clear.Economy[0].EnergyStored, Is.EqualTo(occupied.Economy[0].EnergyStored));
        }

        [Test]
        public void HiddenRemovalChangesPlacementOnlyAfterSightReturns()
        {
            void Scenario(bool remove)
            {
                var observer = new SiteObserver();
                using var w = RemoteMine(true, observer);
                var mine = new int2(3, 7);
                w.Place(w.Units[1], 18, 30);
                w.StepFull(15);
                w.Ai.Update();
                Assert.That(observer.Visible, Is.True);
                Assert.That(observer.MineFits, Is.False);
                Assert.That(observer.Candidate, Is.Null);
                uint seen = observer.Tick;
                w.Place(w.Units[1], 30, 30);
                w.StepFull(15);
                w.Ai.Update();
                Assert.That(observer.Visible, Is.False);
                bool before = observer.MineFits;
                if (remove) w.Kill(w.Units.Length - 1);
                w.StepFull(15);
                w.Ai.Update();
                Assert.That(observer.Influence.Visible(mine, seen), Is.True);
                Assert.That(observer.MineFits, Is.EqualTo(before));
                Assert.That(observer.Candidate, Is.EqualTo(mine));
                w.Place(w.Units[1], 18, 30);
                w.StepFull(15);
                w.Ai.Update();
                Assert.That(observer.Visible, Is.True);
                Assert.That(observer.MineFits, Is.EqualTo(remove));
            }
            Scenario(false);
            Scenario(true);
        }

        [Test]
        public void AtlasTravelsToAPublicDepositAndStartsConstructionWithFunding(
            [Values(AtlasOpeningVersion.SearchOnly, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion version)
        {
            var mine = new int2(3, 7);
            var seat = CombatTestWorld.Funded(0, 8, 7, 101, 106, 109, 109, 109);
            if (version == AtlasOpeningVersion.SearchOnly)
            {
                seat.StartingMass = seat.MassStorageCap = 2100;
                seat.StartingEnergy = seat.EnergyStorageCap = 7200;
            }
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 34, 7) },
                40, 16, deposits: new[] { mine });
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            for (int tick = 0; tick < 1200 && w.Economy[0].TotalMassGenerated == 0; tick++) w.StepAiFull();
            var timeline = w.Events.Where(e => math.all(e.Position == Center(mine))).ToArray();
            Assert.That(timeline.Any(e => e.EventKind == AiEventKind.DepositDiscovered), Is.False);
            var arrived = timeline.First(e => e.EventKind == AiEventKind.BuilderArrived);
            var issued = timeline.First(e => e.EventKind == AiEventKind.ConstructionOrdered);
            Assert.That(arrived.Sequence, Is.LessThan(issued.Sequence));
            Assert.That(issued.ActorSimId, Is.EqualTo(arrived.ActorSimId));
            Assert.That(w.Economy[0].TotalMassGenerated, Is.Positive);
            var order = w.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 107);
            Assert.That(order.Position, Is.EqualTo(Center(mine)));
            Assert.That(order.ProducerId, Is.EqualTo(2));
            Assert.That(order.InvestedMass, Is.Positive);
        }

        [Test]
        public void ABlockedFootprintEndsTravelWithoutStoppingProductionAndCanBecomeAvailableAgain()
        {
            var mine = new int2(3, 12);
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111);
            seat.StartingMass = seat.MassStorageCap = 700;
            seat.StartingEnergy = seat.EnergyStorageCap = 2400;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 15,
                configure: def =>
                {
                    if (def.UnitId == 101) def.Combat.OpticalRange = 30;
                    if (def.UnitId == 109) def.Chassis.ChassisRadius = 1.8f;
                },
                deposits: new[] { new int2(2, 5), mine });
            w.Place(w.Units[1], 10, 34);
            w.EnableAi(42, 0);
            w.StepAiFull();
            w.StepFull(14);
            var engineer = w.Units[1];
            Assert.That(w.Manager.GetComponentData<LandOrder>(engineer).HasDestination, Is.True);
            var generator = w.Pose(4).Position;
            // An adjacent cell is occupied, and its footprint extends into the mine.
            w.Place(w.Units[4], 11.9f, 50);
            w.StepAiFull();
            var stopped = w.Pose(1).Position;
            w.StepFull(89);
            Assert.That(w.Pose(1).Position, Is.EqualTo(stopped));
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 107), Is.False);
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o =>
                o.Kind == WorkKind.Production && o.Status == WorkStatus.Complete), Is.True);
            w.Place(w.Units[4], generator.x, generator.y);
            for (int i = 0; i < 400 && w.Economy[0].MassGeneration < 8; i++) w.StepAiFull();
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(8));
        }

        [Test]
        public void OnlyOneEngineerTravelsToRebuildAndANewPlanSurvivesLossEnRoute([Values] bool loseBuilder,
            [Values(AtlasOpeningVersion.LegacyC0, AtlasOpeningVersion.Spectator, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)]
            AtlasOpeningVersion version)
        {
            var lost = new int2(3, 9);
            var alternate = new int2(9, 5);
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 106, 107, 109, 109, 109, 109, 109, 108);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 14,
                configure: def => { if (def.UnitId == 101) def.Combat.OpticalRange = 26; },
                deposits: new[] { alternate, lost });
            w.Place(w.Units[1], 10, 30);
            w.Place(w.Units[2], 22, 26);
            w.Place(w.Units[3], 14, 38);
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            w.StepFull(15);
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
            Assert.That(OwnedExtractor(w, lost, 107), Is.EqualTo(w.Units[3]));
            w.Kill(3);
            w.StepFull(15);
            Assert.That(w.Economy[0].MassGeneration, Is.Zero);
            w.StepAiFull();
            bool Approaching(int index) => w.Manager.GetComponentData<LandOrder>(w.Units[index]).HasDestination &&
                !w.Events.Any(e => e.ActorSimId == index + 1 && e.EventKind == AiEventKind.ReclaimAssigned);
            Assert.That(new[] { 1, 2 }.Count(Approaching), Is.EqualTo(1));
            int first = Approaching(1) ? 1 : 2;
            Assert.That(math.distance(w.Pose(first).Position, Center(lost)), Is.GreaterThan(8));
            if (loseBuilder) w.Kill(first);
            else w.Place(w.Units[4], 14, 38);
            uint interrupted = w.State.Tick;
            for (int i = 0; i < 30; i++) w.StepAiFull();
            for (int i = 0; i < 450 && w.Economy[0].MassGeneration == 0; i++) w.StepAiFull();
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
            var order = w.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 107);
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(order.Position, Is.EqualTo(Center(loseBuilder ? lost : alternate)));
            OwnedExtractor(w, loseBuilder ? lost : alternate, 107);
            var events = w.Events;
            var response = events.FirstOrDefault(e => e.Tick > interrupted && e.Tick <= interrupted + 30 &&
                e.ActorSimId == order.ProducerId &&
                (e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 107 ||
                 e.EventKind == AiEventKind.ObjectiveAssigned && e.Objective == AiObjectiveKind.Contest &&
                 !events.Any(r => r.ActorSimId == e.ActorSimId && r.Tick == e.Tick &&
                     r.EventKind == AiEventKind.ReclaimAssigned)));
            Assert.That(response.Tick, Is.InRange(interrupted + 1, interrupted + 30));
            if (loseBuilder) Assert.That(order.ProducerId, Is.Not.EqualTo(first + 1));
            TestContext.WriteLine($"lostBuilder={loseBuilder} interrupted={interrupted} first={first + 1} " +
                $"builder={order.ProducerId} changed={response.Tick} restored={w.State.Tick} mine={order.Position}");
            double before = w.Economy[0].TotalMassGenerated;
            w.StepFull(30);
            Assert.That(w.Economy[0].TotalMassGenerated - before, Is.EqualTo(4).Within(.001));
        }

        [Test]
        public void AtlasExpandsOnReachableLandWhenTheNearerDepositIsAcrossWater(
            [Values(AtlasOpeningVersion.LegacyC0, AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion version)
        {
            var home = new int2(2, 5);
            var island = new int2(7, 5);
            var inland = new int2(2, 10);
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 14,
                terrain: (x, y) => new MapCell(x >= 4 && x <= 6 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: def => { if (def.UnitId == 101) def.Combat.OpticalRange = 25; },
                deposits: new[] { home, island, inland });
            w.Place(w.Units[1], 6, 26);
            w.EnableAi(42, 0);
            if (version.IsSupported())
                w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = version });
            w.StepFull(15);
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
            for (int i = 0; i < 450 && w.Economy[0].MassGeneration < 8; i++) w.StepAiFull();
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(8));
            var order = w.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 107);
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(order.Position, Is.EqualTo(Center(inland)));
            Assert.That(order.ProducerId, Is.EqualTo(2));
            OwnedExtractor(w, home, 107);
            OwnedExtractor(w, inland, 107);
            Assert.That(math.distance(w.Pose(1).Position, order.Position), Is.LessThanOrEqualTo(8));
            double before = w.Economy[0].TotalMassGenerated;
            w.StepFull(30);
            Assert.That(w.Economy[0].TotalMassGenerated - before, Is.EqualTo(8).Within(.001));
        }

        [TestCase(false), TestCase(true)]
        public void LosingAnAnchorDuringConstructionReconnectsOrFundsAnAlternateMine(bool canFundRelay)
        {
            var remote = new int2(7, 5);
            var other = new int2(3, 7);
            var seat = CombatTestWorld.Funded(0, 3, 5, 201, 206, 213, 209);
            seat.Faction = Faction.Lattice;
            seat.StartingMass = canFundRelay ? 70 : 42;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) },
                32, 12, deposits: new[] { remote, other });
            w.Place(w.Units[1], 26, 18);
            w.Place(w.Units[2], 22, 22);
            StreamingEconomyTests.AddOrder(w, 1, WorkKind.Construction, 207, Center(remote));
            StreamingEconomyTests.Assign(w, 1, 1);
            w.StepFull(30);
            float paid = w.Orders[0].InvestedMass;
            Assert.That(paid, Is.Positive);
            w.Kill(2);
            w.EnableAi(42, 0);
            for (int tick = 0; tick < 320 && w.Economy[0].MassGeneration == 0; tick++) w.StepAiFull();
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
            Assert.That(w.Orders[0].Status, Is.EqualTo(canFundRelay ? WorkStatus.Complete : WorkStatus.Canceled));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(canFundRelay ? 35 : paid).Within(.001));
            var mine = OwnedExtractor(w, canFundRelay ? remote : other, 207);
            Assert.That(w.Manager.GetComponentData<LatticeConnection>(mine).Disconnected, Is.False);
            Assert.That(w.Economy[0].TotalMassGenerated, Is.Positive);
        }

        [TestCase(false), TestCase(true)]
        public void LatticeAddsARelayOnlyWhenItsSecondMineNeedsOne(bool outsideAnchor)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 201);
            seat.Faction = Faction.Lattice;
            var second = new int2(outsideAnchor ? 7 : 5, 5);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Seat(4, 37, 5, 201, troops: 0) }, 40, 12,
                configure: def => { if (def.UnitId == 201) def.Combat.OpticalRange = 20; },
                deposits: new[] { new int2(2, 5), second });
            w.EnableAi(42, 0);
            for (int i = 0; i < 2400 && !w.State.Finished && w.Economy[0].MassGeneration < 8; i++) w.StepAiFull();
            TestContext.WriteLine($"Second deposit {second}, income {w.Economy[0].MassGeneration} at Tick {w.State.Tick}.");
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(8));
            var mine = OwnedExtractor(w, second, 207);
            var link = w.Manager.GetComponentData<LatticeConnection>(mine);
            Assert.That(link.Disconnected, Is.False);
            var parent = w.Manager.GetComponentData<UnitIdentity>(w.Find(link.ParentId));
            Assert.That(parent.NodeKind, Is.EqualTo(outsideAnchor ? LatticeNodeKind.Relay : LatticeNodeKind.Prime));
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 213 && o.Status == WorkStatus.Complete),
                Is.EqualTo(outsideAnchor));
            double before = w.Economy[0].TotalMassGenerated;
            w.StepFull(30);
            Assert.That(w.Economy[0].TotalMassGenerated - before, Is.EqualTo(8).Within(.001));
        }

        [TestCase(true), TestCase(false)]
        public void LatticeRebuildsInAConnectedAnchorAreaDespiteCloserIneligibleDeposits(bool shallows)
        {
            var mine = new int2(3, 7);
            var nearer = shallows ? new int2(4, 3) : new int2(6, 4);
            var seat = CombatTestWorld.Funded(0, 3, 3, 201, 206, 213, 207, 209);
            seat.Faction = Faction.Lattice;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 12,
                terrain: (x, y) => new MapCell(shallows && x == 4 && y == 3 ? ElevationTier.Shallows : ElevationTier.Plains),
                configure: def => { if (def.UnitId == 201) def.Combat.OpticalRange = 20; },
                deposits: new[] { nearer, mine });
            w.Place(w.Units[1], 10, 18);
            w.Place(w.Units[2], 14, 22);
            w.Place(w.Units[3], 14, 30);
            w.EnableAi(42, 0);
            w.StepFull(15);
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
            Assert.That(OwnedExtractor(w, mine, 207), Is.EqualTo(w.Units[3]));
            w.Kill(3);
            w.StepFull(15);
            Assert.That(w.Economy[0].MassGeneration, Is.Zero);
            double before = w.Economy[0].TotalMassGenerated;
            for (int i = 0; i < 360 && w.Economy[0].MassGeneration == 0; i++) w.StepAiFull();
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
            var order = w.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 207);
            Assert.That(order.Position, Is.EqualTo(Center(mine)));
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(order.ProducerId, Is.EqualTo(2));
            var extractor = OwnedExtractor(w, mine, 207);
            Assert.That(w.Manager.GetComponentData<LatticeConnection>(extractor).ParentId, Is.EqualTo(3));
            w.StepFull(29);
            Assert.That(w.Economy[0].TotalMassGenerated - before, Is.EqualTo(4).Within(.001));
        }

        [TestCase(IntelMask.Radar), TestCase((IntelMask)0)]
        [TestCase(IntelMask.Radar, true)]
        [TestCase((IntelMask)0, true)]
        public void OnlyIdentifiedOccupationReleasesAConstructionCommitment(IntelMask unseen, bool adjacent = false)
        {
            var near = new int2(1, 5);
            var other = new int2(3, 7);
            var seats = new[] { CombatTestWorld.Funded(0, 3, 5, 101, 106, 109, 108, 109, 109, 109),
                CombatTestWorld.Funded(4, 28, 4, 101, 107) };
            CombatTestWorld Scenario() => new(seats, 32, 12, deposits: new[] { near, other },
                configure: def => { if (def.UnitId == 107) def.Chassis.ChassisRadius = 1.2f; });
            using var a = Scenario();
            using var b = Scenario();
            var position = adjacent ? new float2(3.9f, 22) : Center(near);
            foreach (var w in new[] { a, b })
            {
                w.EnableAi(42, 0);
                w.StepAiFull();
                w.StepFull(14);
                Assert.That(w.Orders[0].Position, Is.EqualTo(Center(near)));
                Assert.That(w.Orders[0].InvestedMass, Is.Positive);
                if (w == b) w.Place(w.Units.Last(), position.x, position.y);
                w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
                    { Team0 = new IntelEcho { Mask = unseen, Position = position } });
                w.Ai.Update();
                Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            }
            CollectionAssert.AreEqual(a.Events, b.Events);
            b.Manager.SetComponentData(b.Units.Last(), new TeamIntel
                { Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = position } });
            b.Ai.Update();
            Assert.That(b.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            b.StepFull(120);
            var completed = b.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 107 && o.Status == WorkStatus.Complete);
            Assert.That(completed.Position, Is.EqualTo(Center(other)));
            Assert.That(b.Economy[0].MassGeneration, Is.EqualTo(4));
            Assert.That(b.Economy[0].TotalMassGenerated, Is.Positive);
        }
    }
}
