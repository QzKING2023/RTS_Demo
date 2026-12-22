using System;
using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSeatProfileTests
    {
        [Test]
        public void SeedAndSeatRepeatEveryField()
        {
            for (byte seat = 0; seat < 8; seat++)
            {
                var profile = AtlasSeatProfile.Resolve(42, seat);
                Assert.That(profile, Is.EqualTo(AtlasSeatProfile.Resolve(42, seat, AtlasProfileMode.Seeded)));
                Assert.That(profile, Is.Not.EqualTo(AtlasSeatProfile.Resolve(42, (byte)(seat ^ 4))));
            }
        }

        [Test]
        public void TwoHundredSeedsCoverAllPatternsAndStayInBounds()
        {
            var modes = new HashSet<AtlasProfileMode>();
            var domains = new HashSet<AtlasSecondaryDomain>();
            var t1 = new HashSet<byte>();
            var t2 = new HashSet<byte>();
            var t3 = new HashSet<byte>();
            for (uint seed = 0; seed < 200; seed++)
            {
                var p = AtlasSeatProfile.Resolve(seed, 0);
                modes.Add(p.Archetype);
                domains.Add(p.SecondaryDomain);
                t1.Add(p.LandT1Pattern);
                t2.Add(p.LandT2Pattern);
                t3.Add(p.LandT3Pattern);
                Assert.That(p.NearDepositJitterCells, Is.InRange(.5f, 3f));
                Assert.That(p.ExtraFactoryMineLead, Is.InRange(-1, 1));
                Assert.That(p.ExtraFactorySurplusScale, Is.InRange(.75f, 1.35f));
                Assert.That(p.SeededFactories, Is.True);
                Assert.That(p.TechHoldSeconds, Is.InRange(1.5f, 5.5f));
                Assert.That(p.TechReserveScale, Is.InRange(.75f, 1.45f));
                Assert.That(p.RadarCoreMinExtractors, Is.InRange(2, 4));
                Assert.That(p.SearchOrderSeed, Is.Not.Zero);
                Assert.That(p.LaneSplitRatio, Is.InRange(.05f, .35f));
                if (p.Archetype == AtlasProfileMode.Defense) Assert.That(p.ProactiveBaseDefense, Is.True);
            }
            CollectionAssert.AreEquivalent(new[] { AtlasProfileMode.Standard, AtlasProfileMode.Aggro,
                AtlasProfileMode.Defense, AtlasProfileMode.Tech }, modes);
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(AtlasSecondaryDomain)), domains);
            CollectionAssert.AreEquivalent(new byte[] { 0, 1, 2, 3 }, t1);
            CollectionAssert.AreEquivalent(new byte[] { 0, 1 }, t2);
            CollectionAssert.AreEquivalent(new byte[] { 0, 1 }, t3);
        }

        [Test]
        public void PresetsIgnoreSeedAndSeat()
        {
            (AtlasProfileMode mode, int lead, float scale, float hold, float reserve, int radar, float split)[] cases =
            {
                (AtlasProfileMode.Standard, 0, 1f, 3f, 1f, 3, 0f),
                (AtlasProfileMode.Aggro, -1, .8f, 5f, 1.35f, 4, .25f),
                (AtlasProfileMode.Defense, 0, 1.05f, 3.5f, 1.05f, 2, .15f),
                (AtlasProfileMode.Tech, 1, 1.25f, 1.5f, .75f, 3, .1f),
            };
            foreach (var (mode, lead, scale, hold, reserve, radar, split) in cases)
            {
                var p = AtlasSeatProfile.Resolve(1, 0, mode);
                Assert.That(p, Is.EqualTo(AtlasSeatProfile.Resolve(uint.MaxValue, 7, mode)));
                Assert.That(p.Archetype, Is.EqualTo(mode));
                Assert.That(p.ExtraFactoryMineLead, Is.EqualTo(lead));
                Assert.That(p.ExtraFactorySurplusScale, Is.EqualTo(scale));
                Assert.That(p.TechHoldSeconds, Is.EqualTo(hold));
                Assert.That(p.TechReserveScale, Is.EqualTo(reserve));
                Assert.That(p.RadarCoreMinExtractors, Is.EqualTo(radar));
                Assert.That(p.LaneSplitRatio, Is.EqualTo(split));
                bool air = mode == AtlasProfileMode.Aggro || mode == AtlasProfileMode.Tech;
                Assert.That(p.PreferFactoryUpgradeFirst, Is.EqualTo(air));
                Assert.That(p.SecondaryDomain, Is.EqualTo(air ? AtlasSecondaryDomain.AirPreferred : AtlasSecondaryDomain.LandOnly));
                Assert.That(p.ProactiveBaseDefense, Is.EqualTo(mode == AtlasProfileMode.Defense));
                Assert.That(p.SearchOrderSeed == 0, Is.EqualTo(mode == AtlasProfileMode.Standard));
                if (mode != AtlasProfileMode.Standard) continue;
                Assert.That(p.DepositHashSeed, Is.Zero);
                Assert.That(p.NearDepositJitterCells, Is.Zero);
                Assert.That(p.AirOpening, Is.False);
                Assert.That(p.LandT1Pattern | p.LandT2Pattern | p.LandT3Pattern, Is.Zero);
            }
        }

        [Test]
        public void ClonePreservesExplicitSeededAndLastSeatWithoutSharingOverrides()
        {
            var config = MatchLaunchConfig.CreateDefault();
            Assert.That(config.AtlasProfileMode, Is.EqualTo(AtlasProfileMode.Seeded));
            config.AtlasProfileMode = AtlasProfileMode.Defense;
            config.SetSeatProfileMode(7, AtlasProfileMode.Tech);
            config.SetSeatProfileMode(0, AtlasProfileMode.Seeded);
            var clone = config.Clone();
            config.SetSeatProfileMode(7, AtlasProfileMode.Standard);
            var policy = new AtlasProfilePolicy
            {
                DefaultMode = clone.AtlasProfileMode, SeatModeOverrides = clone.SeatProfileOverrides
            };
            Assert.That(policy.SeatModeOverrides.Length, Is.EqualTo(8));
            Assert.That(policy.SeatModeOverrides[0], Is.EqualTo(1));
            Assert.That(policy.SeatModeOverrides[7], Is.EqualTo(1 + (byte)AtlasProfileMode.Tech));
            Assert.That(policy.GetMode(0), Is.EqualTo(AtlasProfileMode.Seeded));
            Assert.That(policy.GetMode(7), Is.EqualTo(AtlasProfileMode.Tech));
            for (byte i = 1; i < 7; i++) Assert.That(policy.GetMode(i), Is.EqualTo(AtlasProfileMode.Defense));
            Assert.Throws<ArgumentOutOfRangeException>(() => config.SetSeatProfileMode(-1, AtlasProfileMode.Tech));
            Assert.Throws<ArgumentOutOfRangeException>(() => config.SetSeatProfileMode(8, AtlasProfileMode.Tech));
        }

        sealed class Probe : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;
            public Action<DoctrineContext> Check;
            public bool Called;
            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Called = true;
                Check(context);
            }
        }

        static void Inspect(CombatTestWorld world, Action<DoctrineContext> check)
        {
            world.EnableAi(42, 0);
            var probe = new Probe { Check = check };
            world.Ai.Registry.Register(probe);
            world.Ai.Update();
            Assert.That(probe.Called, Is.True);
        }

        [Test]
        public void SecondaryFactoryChecksExitsAndExistingOrPendingModules()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 28, 3) }, 32, 12,
                (x, y) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains));
            Inspect(world, c =>
            {
                var land = new float2(82, 22);
                FactoryModuleKind Choose(float2 site, int count) => AtlasFactoryPolicy.SelectInitialModule(c, 108, site, count);
                c.AtlasProfile = AtlasSeatProfile.Resolve(0, 0, AtlasProfileMode.Aggro);
                Assert.That(Choose(land, 0), Is.EqualTo(FactoryModuleKind.Land));
                Assert.That(Choose(land, 1), Is.EqualTo(FactoryModuleKind.Air));
                for (uint seed = 0; seed < 200; seed++)
                {
                    c.AtlasProfile = AtlasSeatProfile.Resolve(seed, 0);
                    if (c.AtlasProfile.SecondaryDomain == AtlasSecondaryDomain.NavalIfPossible) break;
                }
                Assert.That(Choose(new float2(22, 14), 1), Is.EqualTo(FactoryModuleKind.Naval));
                Assert.That(Choose(land, 1), Is.EqualTo(FactoryModuleKind.Air));
                c.AtlasProfile = AtlasSeatProfile.Resolve(0, 0, AtlasProfileMode.Aggro);
                var orders = world.Orders;
                orders.Add(new WorkOrder { SeatIndex = 0, UnitId = 108, Kind = WorkKind.Construction,
                    Status = WorkStatus.Paused, InitialModule = FactoryModuleKind.Air });
                Assert.That(Choose(land, 2), Is.EqualTo(FactoryModuleKind.Land));
                orders.RemoveAt(orders.Length - 1);
                var line = world.Manager.GetComponentData<UniversalFactoryState>(world.Units[1]);
                line.ActiveModule = FactoryModuleKind.Air;
                world.Manager.SetComponentData(world.Units[1], line);
                Assert.That(Choose(land, 1), Is.EqualTo(FactoryModuleKind.Land));
            });
        }

        [Test]
        public void SeededFactoriesRespectExitsAndOpeningWeights()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175),
                CombatTestWorld.Funded(4, 28, 3) }, 32, 12);
            Inspect(world, c =>
            {
                int air = 0;
                uint example = 0;
                for (uint seed = 0; seed < 200; seed++)
                {
                    c.AtlasProfile = AtlasSeatProfile.Resolve(seed, 0);
                    var opening = AtlasFactoryPolicy.SelectInitialModule(c, 108, new float2(82, 22), 0);
                    Assert.That(opening, Is.EqualTo(c.AtlasProfile.AirOpening ? FactoryModuleKind.Air : FactoryModuleKind.Land));
                    if (opening == FactoryModuleKind.Air) air++;
                    if (seed >= 17 && example == 0 && c.AtlasProfile.AirOpening != AtlasSeatProfile.Resolve(seed, 4).AirOpening)
                        example = seed;
                }
                Assert.That(air, Is.InRange(30, 90));
                Assert.That(example, Is.Positive);
                TestContext.WriteLine($"Mixed opening seed={example}, air={air}/200");
            });
            Assert.That(AtlasFactoryPolicy.PickModule(.49f, true, true, false), Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(AtlasFactoryPolicy.PickModule(.5f, true, true, false), Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(AtlasFactoryPolicy.PickModule(.4f, true, true, true), Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(AtlasFactoryPolicy.PickModule(.7f, true, true, true), Is.EqualTo(FactoryModuleKind.Naval));
            Assert.That(AtlasFactoryPolicy.PickModule(.2f, false, false, true), Is.EqualTo(FactoryModuleKind.Naval));
        }

        [Test]
        public void BlockedAirExitKeepsLandModule()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 20, 3) }, 24, 12, configure: unit =>
            {
                if (unit.UnitId == 105) unit.Space.ClearanceBelow = 100;
            });
            Inspect(world, c =>
            {
                var site = new float2(42, 22);
                c.AtlasProfile = AtlasSeatProfile.Resolve(0, 0, AtlasProfileMode.Aggro);
                Assert.That(AtlasFactoryPolicy.HasLandExit(c, 108, site), Is.True);
                Assert.That(AtlasFactoryPolicy.HasAirExit(c, 108, site), Is.False);
                Assert.That(AtlasFactoryPolicy.SelectInitialModule(c, 108, site, 1), Is.EqualTo(FactoryModuleKind.Land));
            });
        }

        [Test]
        public void EqualWalksCanFlipButFourExtraStepsNeverWin()
        {
            var left = new int2(20, 8);
            var right = new int2(32, 8);
            var far = new int2(26, 18);
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 5, 8, 175, 106),
                CombatTestWorld.Funded(4, 50, 8) }, 56, 22, deposits: new[] { left, right, far });
            world.Place(world.Units[1], 106, 34);
            Inspect(world, c =>
            {
                var worker = c.Allies.Find(u => u.Definition.Identity.UnitId == 106);
                Assert.That(c.Catalog.Value.TryGetById(107, out var mine), Is.True);
                var selector = new AtlasGreedyMine();
                var choices = new HashSet<int2>();
                for (uint seed = 0; seed < 200; seed++)
                {
                    c.AtlasProfile = AtlasSeatProfile.Resolve(seed, 0);
                    Assert.That(selector.Select(c, worker, mine, out var cell, out var approach), Is.True);
                    Assert.That(approach.HasValue, Is.True);
                    Assert.That(cell, Is.Not.EqualTo(far));
                    choices.Add(cell);
                }
                CollectionAssert.AreEquivalent(new[] { left, right }, choices);
            });
        }

        [Test]
        public void SplitStaysWithinHighestReachableUnexploredTier()
        {
            var a = new int2(40, 10);
            var b = new int2(42, 10);
            var mine = new int2(32, 10);
            var flat = CombatTestWorld.Blueprint(56, 22, null, new[] { mine });
            var map = new MapBlueprint(flat.Size, flat.CellSize, flat.Elevations, flat.Symmetry,
                flat.Cells.ToArray(), flat.MassDeposits.ToArray(),
                new[] { new SpawnRegion { Min = a, Max = a }, new SpawnRegion { Min = b, Max = b } });
            using var world = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 5, 10, 175, 111), CombatTestWorld.Funded(4, 50, 10)
            } }, unit => unit.Combat.OpticalRange = 8);
            Inspect(world, c =>
            {
                AtlasFrontSearch.Observe(c);
                var unit = c.Allies.Find(u => u.Definition.Identity.UnitId == 111);
                var goals = new HashSet<int2>();
                for (uint id = 1; id <= 256; id++)
                {
                    unit.Id = id;
                    Assert.That(AtlasFrontSearch.TryGoal(c, unit, _ => true, out var goal), Is.True);
                    goals.Add(goal);
                }
                CollectionAssert.AreEquivalent(new[] { a, b }, goals);
                c.Observation.Influence.See(a, c.Tick);
                Assert.That(AtlasFrontSearch.TryGoal(c, unit, _ => true, out var only), Is.True);
                Assert.That(only, Is.EqualTo(b));
                Assert.That(AtlasFrontSearch.TryGoal(c, unit, p => !p.Equals(b), out var next), Is.True);
                Assert.That(next, Is.EqualTo(mine));
                c.Observation.Influence.See(mine, c.Tick);
                Assert.That(AtlasFrontSearch.TryGoal(c, unit, p => !p.Equals(b), out var ground), Is.True);
                Assert.That(ground, Is.Not.EqualTo(mine));
                Assert.That(ground, Is.Not.EqualTo(a));
            });
        }
    }
}
