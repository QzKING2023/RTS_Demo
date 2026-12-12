using System.Globalization;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using static RtsDemo.Tests.StreamingEconomyTests;

namespace RtsDemo.Tests
{
    public class PhysicalTruthLedgerTests
    {
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void LedgerMatchesActiveSeatsAndStartingUnitsDoNotCount(int perTeam)
        {
            var indices = Enumerable.Range(4 - perTeam, perTeam).Concat(Enumerable.Range(8 - perTeam, perTeam)).ToArray();
            var seats = indices.Reverse().Select(i => CombatTestWorld.Seat((byte)i, 2 + 3 * i, 3, troops: 0)).ToArray();
            using var f = new CombatTestWorld(seats, width: 28, configure: Quiet);
            var ledger = ReadLedger(f);
            CollectionAssert.AreEqual(indices, ledger.Select(row => (int)row.SeatIndex).ToArray());
            CollectionAssert.AreEqual(indices, f.Economy.AsNativeArray().ToArray().Select(row => (int)row.SeatIndex).ToArray());
            Assert.That(ledger.All(row => row.Land.Built == 0 && row.Experimental.Built == 0), Is.True);
            var snapshot = Sample(f, new SpectatorTelemetryCollector());
            Assert.That(snapshot.Seats.Count(seat => seat.Enabled), Is.EqualTo(indices.Length));
            foreach (int index in indices) Assert.That(snapshot.Seats[index].Ledger.SeatIndex, Is.EqualTo(index));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ProjectileSplashClipsOverkillAndPreservesLaunchSeat(bool reverse)
        {
            using var f = new CombatTestWorld(new[] { CombatTestWorld.Seat(2, 1, 1),
                CombatTestWorld.Seat(6, 5, 1, troops: 2) }, reverseAllocation: reverse, configure: Quiet);
            f.Place(f.Units[1], 22, 10);
            f.Place(f.Units[2], 40, 20);
            f.Place(f.Units[3], 22, 8);
            f.Place(f.Units[4], 22, 11);
            float hp = Hp(f, f.Units[3]) + Hp(f, f.Units[4]);
            float mass = MassCost(f, f.Units[3]) + MassCost(f, f.Units[4]);
            uint source = Id(f, f.Units[1]);
            f.Kill(1);
            ShootAt(f, f.Units[3], 9999, 2, 0, source, 4, 1);
            ShootAt(f, f.Units[3], 9999, 2, 0, source, 4, 2);
            f.Step();
            var rows = ReadLedger(f);
            Assert.That(rows[0].TotalDamageDealt, Is.EqualTo(hp));
            Assert.That(rows[0].MassKilled, Is.EqualTo(mass));
            Assert.That(rows[0].Killed, Is.EqualTo(2));
            Assert.That(rows[0].Land.Killed, Is.EqualTo(2));
            Assert.That(rows[0].KillLossRatio, Is.EqualTo(mass / MassCost(f, f.Units[1])).Within(.00001));
            Assert.That(rows[1].MassLost, Is.EqualTo(mass));
            Assert.That(rows[1].Lost, Is.EqualTo(2));
            Assert.That(Sample(f, new SpectatorTelemetryCollector()).Seats[2].Ledger, Is.EqualTo(rows[0]));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ShieldCreditsAbsorbedDamageAndBeamCreditsHp(bool beam)
        {
            using var f = beam ? BeamWorld() : EnergyShieldTests.ShieldWorld();
            if (!beam)
            {
                EnergyShieldTests.Shoot(f, 1, 50);
                var shots = f.Manager.GetBuffer<Projectile>(f.Match);
                var shot = shots[0];
                shot.SourceId = Id(f, f.Units[^1]);
                shot.SourceSeat = 4;
                shots[0] = shot;
            }
            float coreHp = Hp(f, f.Units[0]);
            f.StepEconomy();
            double absorbed = f.Economy[0].ShieldDamageIntercepted;
            Assert.That(absorbed, Is.EqualTo(beam ? 1 : 30));
            Assert.That(Hp(f, f.Units[0]), Is.EqualTo(coreHp));
            Assert.That(ReadLedger(f)[1].TotalDamageDealt, Is.EqualTo(absorbed));

            if (!beam) return;
            f.Kill(1);
            f.StepEconomy();
            Assert.That(coreHp - Hp(f, f.Units[0]), Is.EqualTo(1));
            Assert.That(ReadLedger(f)[1].TotalDamageDealt, Is.EqualTo(absorbed + 1));
        }

        [Test]
        public void DetonationCreditsItsOwnSeatAndAssassinationOnlyCreditsDirectKills()
        {
            // Use Land unit 111 as the exploding victim so all starting units fit on Plains.
            using var f = new CombatTestWorld(new[] { Seat(0, 102), Seat(4, 111, 102) }, configure: a =>
            {
                Quiet(a);
                a.Combat.DetonationDamage = a.UnitId == 111 ? 9999 : 0;
                a.Combat.DetonationRadius = a.UnitId == 111 ? 6 : 0;
            });
            f.Place(f.Units[0], 10, 14);
            f.Place(f.Units[1], 30, 17);
            f.Place(f.Units[2], 50, 14);
            f.Place(f.Units[3], 30, 14);
            f.Place(f.Units[4], 30, 11);
            float blastHp = Hp(f, f.Units[1]);
            ShootAt(f, f.Units[3], 9999, 0, 0, Id(f, f.Units[0]));
            f.Step();
            // Unit 3 (seat 4) detonated and killed enemy unit 1 (seat 0) and friendly unit 4 (seat 4).
            Assert.That(ReadLedger(f)[1].TotalDamageDealt, Is.EqualTo(blastHp));
            Assert.That(ReadLedger(f)[1].Killed, Is.EqualTo(1));
            Assert.That(ReadLedger(f)[1].Lost, Is.EqualTo(2));
            // Assassinating seat 4's command core credits seat 0 only for direct kills (unit 3 + core unit 2).
            ShootAt(f, f.Units[2], 9999, 0, 0, Id(f, f.Units[0]));
            f.Step();
            Assert.That(f.State.Finished, Is.True);
            Assert.That(ReadLedger(f)[0].Killed, Is.EqualTo(2));
            Assert.That(ReadLedger(f)[1].Lost, Is.EqualTo(3));
        }

        [Test]
        public void SettlementReportsGenerationReclaimRetoolOverflowAndStalls()
        {
            // 106 = Engineer, 107 = Mass Extractor, 108 = Universal Factory.
            var home = Seat(0, 106, 107, 108);
            home.StartingMass = 500;
            home.StartingEnergy = 500;
            using var f = new CombatTestWorld(new[] { home, Seat(4) }, deposits: new[] { new int2(5, 3) },
                configure: a =>
                {
                    Quiet(a);
                    a.Economy.MassStorage = a.Economy.EnergyStorage = 0;
                    a.Economy.EnergyGeneration = a.UnitId == 101 ? 30 : 0;
                    if (a.Economy.ShieldHealth <= 0) a.Economy.EnergyUpkeep = 0;
                    if (a.UnitId == 106) a.Economy.ReclaimRate = 300;
                    if (a.UnitId == 109)
                    {
                        a.Combat.BuildTime = 1;
                        a.Combat.MassCost = 300;
                        a.Combat.EnergyCost = 900;
                    }
                });
            f.Place(f.Units[2], 22, 14);
            var wreck = AddWreck(f, 100, f.Pose(1), 10);
            f.Manager.SetComponentData(f.Units[1], new WorkAssignment { WreckId = 100 });
            f.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Production, UnitId = 102, InvestedMass = 20 });
            Assign(f, 3, 1);
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
                { FactorySimId = Id(f, f.Units[3]), TargetModule = FactoryModuleKind.Air });
            f.StepEconomy();
            var row = f.Economy[0];
            Assert.That(f.Manager.Exists(wreck), Is.False);
            Assert.That(row.TotalMassReclaimed, Is.EqualTo(10));
            Assert.That(row.TotalMassAcquired, Is.EqualTo(10 + row.MassGeneration / 30d).Within(.0001));
            Assert.That(row.TotalMassRetoolLoss, Is.EqualTo(20));
            Assert.That(row.TotalMassOverflowLoss, Is.EqualTo(400 + row.TotalMassAcquired).Within(.0001));
            Assert.That(row.TotalEnergyGenerated, Is.EqualTo(1).Within(.0001));
            Assert.That(row.TotalEnergyOverflowLoss, Is.EqualTo(401).Within(.0001));

            row.MassStored = 0;
            row.EnergyStored = 0;
            var econ = f.Economy;
            econ[0] = row;
            f.Kill(2);
            AddOrder(f, 2, WorkKind.Construction, 109, f.Pose(1).Position + new float2(0, 4));
            Assign(f, 1, 2);
            f.StepEconomy();
            row = f.Economy[0];
            Assert.That(row.MassStallTicks, Is.EqualTo(1));
            Assert.That(row.AnyStallTicks, Is.EqualTo(1));
            Assert.That(Sample(f, new SpectatorTelemetryCollector()).Seats[0].Economy.TotalMassRetoolAndOverflowLoss,
                Is.EqualTo(row.TotalMassRetoolAndOverflowLoss));
        }

        [TestCase(CombatDomain.Land)]
        [TestCase(CombatDomain.SeaSurface)]
        [TestCase(CombatDomain.Submerged)]
        [TestCase(CombatDomain.Air)]
        public void ProductionAndCombatCountEachVictimDomain(CombatDomain domain)
        {
            bool water = domain is CombatDomain.SeaSurface or CombatDomain.Submerged;
            using var f = new CombatTestWorld(new[] { Seat(0), Seat(4) }, terrain: (x, z) =>
                new MapCell(water && x >= 4 && x <= 9 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: a =>
                {
                    Quiet(a);
                    if (a.UnitId == 102) CombatTestWorld.SetDomain(a, domain);
                });
            var position = new float2(26, 14);
            f.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Production, UnitId = 102, Position = position, Progress = 1 });
            uint next = f.State.NextSimId + 1;
            f.StepEconomy();
            var product = f.Find(next);
            Assert.That(product, Is.Not.EqualTo(Entity.Null));
            Assert.That(Domain(ReadLedger(f)[0], domain).Built, Is.EqualTo(1));
            if (water)
                ShootAt(f, product, 9999, 4, 1, Id(f, f.Units[1]), waterborne: true);
            else
                ShootAt(f, product, 9999, 4, 1, Id(f, f.Units[1]));
            f.Step();
            var rows = ReadLedger(f);
            Assert.That(Domain(rows[0], domain).Lost, Is.EqualTo(1));
            Assert.That(Domain(rows[1], domain).Killed, Is.EqualTo(1));
        }

        [Test]
        public void SubCoreDeploymentCountsBuiltAndPodConsumptionIsNotADeath()
        {
            var lattice = CombatTestWorld.Funded(0, 2, 3, 201, 212);
            lattice.Faction = Faction.Lattice;
            using var f = new CombatTestWorld(new[] { lattice, Seat(4) }, configure: Quiet);
            f.EnableAi(42, 0);
            f.Place(f.Units[1], 24, 14);
            uint podId = Id(f, f.Units[1]);
            f.Manager.GetBuffer<DeploySubCoreCommand>(f.Match).Add(new DeploySubCoreCommand
            {
                SeatIndex = 0,
                PodId = podId
            });
            f.StepAiFull();
            var rows = ReadLedger(f);
            Assert.That(rows[0].Land.Built, Is.EqualTo(1));
            Assert.That(rows[0].Lost, Is.Zero);
            Assert.That(rows[0].Land.Lost, Is.Zero);
            Assert.That(f.Events.Any(e => e.EventKind == AiEventKind.SubCoreDeployed && e.SeatIndex == 0 && e.UnitId == 211), Is.True);
        }

        [Test]
        public void ExperimentalCompletionCountsBuiltLostKilledAndExcludesCommandCores()
        {
            using var f = new CombatTestWorld(new[] { Seat(0), Seat(4) }, configure: Quiet);
            f.EnableAi(42, 0);
            var exit = new float2(26, 14);
            f.Orders.Add(new WorkOrder
            {
                Id = 1, SeatIndex = 0, Kind = WorkKind.Production, Status = WorkStatus.Active,
                UnitId = 122, Position = exit, Progress = 1
            });
            uint nextId = f.State.NextSimId + 1;
            f.StepAiFull();
            var colossus = f.Find(nextId);
            Assert.That(colossus, Is.Not.EqualTo(Entity.Null));
            var rows = ReadLedger(f);
            Assert.That(rows[0].Experimental.Built, Is.EqualTo(1));
            Assert.That(rows[0].Land.Built, Is.EqualTo(1));
            Assert.That(f.Events.Any(e =>
                e.EventKind == AiEventKind.ExperimentalCompleted && e.SeatIndex == 0 && e.UnitId == 122 &&
                e.TechTier == TechTier.Experimental &&
                (e.ValidFields & (AiEventFields.Product | AiEventFields.Tier | AiEventFields.Location)) ==
                (AiEventFields.Product | AiEventFields.Tier | AiEventFields.Location)), Is.True);

            ShootAt(f, colossus, 99999, 4, 1, Id(f, f.Units[1]));
            f.Step();
            rows = ReadLedger(f);
            Assert.That(rows[0].Experimental.Lost, Is.EqualTo(1));
            Assert.That(rows[1].Experimental.Killed, Is.EqualTo(1));
            Assert.That(rows[1].Land.Killed, Is.EqualTo(1));

            // Killing a Command Core (101) must NOT count as an Experimental kill/loss.
            ShootAt(f, f.Units[0], 99999, 4, 1, Id(f, f.Units[1]));
            f.Step();
            rows = ReadLedger(f);
            Assert.That(rows[0].Experimental.Lost, Is.EqualTo(1));
            Assert.That(rows[1].Experimental.Killed, Is.EqualTo(1));
        }

        [Test]
        public void AmalgamReclaimSpikeFissionAndDegenerationMatchPhysicalTruth()
        {
            var amalgam = CombatTestWorld.Funded(0, 3, 3, 301);
            amalgam.Faction = Faction.Amalgam;
            using var f = new CombatTestWorld(new[] { amalgam, Seat(4) }, configure: Quiet);
            f.EnableAi(42, 0);
            uint motherId = Id(f, f.Units[0]);

            // 1) Devour a 120-Mass wreckage -> triggers TotalMassReclaimed & ReclaimSpike event.
            AddWreck(f, 500, f.Pose(0), 120);
            f.StepAiFull();
            Assert.That(f.Economy[0].UsesEnergy, Is.False);
            Assert.That(f.Economy[0].TotalEnergyGenerated, Is.Zero);
            Assert.That(f.Economy[0].TotalMassReclaimed, Is.EqualTo(120));
            Assert.That(f.Events.Any(e => e.EventKind == AiEventKind.ReclaimSpike && e.SeatIndex == 0 &&
                (e.ValidFields & AiEventFields.Location) != 0), Is.True);

            // 2) Split a secondary Mother-Mass (301) -> Land.Built == 1, Experimental.Built == 0 (core is not Experimental).
            var motherCell = (int2)math.floor(f.Pose(0).Position / 4f);
            f.Manager.GetBuffer<AmalgamFissionCommand>(f.Match).Add(new AmalgamFissionCommand
            {
                MotherSimId = motherId, Sequence = 1, UnitId = 301,
                SpawnCell = motherCell + new int2(2, 0), SplitMass = 160, ProtectTierFloor = 1
            });
            f.StepAiFull();
            var ledger = ReadLedger(f);
            Assert.That(ledger[0].Land.Built, Is.EqualTo(1));
            Assert.That(ledger[0].Experimental.Built, Is.Zero);
            Assert.That(f.Events.Any(e => e.EventKind == AiEventKind.MotherMassFission && e.SeatIndex == 0), Is.True);

            // 3) Damage primary Mother-Mass below Experimental floor (520) -> DegenerationCount++ & event.
            ShootAt(f, f.Units[0], 300, 4, 1, Id(f, f.Units[1]));
            f.StepAiFull();
            Assert.That(f.Economy[0].DegenerationCount, Is.GreaterThanOrEqualTo(1u));
            Assert.That(f.Events.Any(e => e.EventKind == AiEventKind.MotherMassDegeneration && e.SeatIndex == 0), Is.True);
            var snapshot = Sample(f, new SpectatorTelemetryCollector());
            Assert.That(snapshot.Seats[0].Economy.DegenerationCount, Is.EqualTo(f.Economy[0].DegenerationCount));
            Assert.That(snapshot.Seats[0].Economy.TotalMassReclaimed, Is.EqualTo(120));
        }

        [Test]
        public void AnalyticsStateDeduplicatesFiltersFocusesAndAutoOpensOnce()
        {
            var state = new SpectatorAnalyticsState();
            var e1 = new AiDoctrineEvent
            {
                Sequence = 1, Tick = 30, MatchTimeSeconds = 1, SeatIndex = 0, TeamIndex = 0,
                Faction = Faction.Atlas, EventKind = AiEventKind.FactoryRetooled,
                Position = new float2(12, 18), ValidFields = AiEventFields.Actor | AiEventFields.Module | AiEventFields.Location
            };
            var e2 = new AiDoctrineEvent
            {
                Sequence = 2, Tick = 60, MatchTimeSeconds = 2, SeatIndex = 1, TeamIndex = 0,
                Faction = Faction.Lattice, EventKind = AiEventKind.SubCoreDeployed,
                Position = new float2(0, 0), ValidFields = AiEventFields.Actor | AiEventFields.Product | AiEventFields.Location
            };
            var e3 = new AiDoctrineEvent
            {
                Sequence = 3, Tick = 90, MatchTimeSeconds = 3, SeatIndex = 2, TeamIndex = 0,
                Faction = Faction.Amalgam, EventKind = AiEventKind.SeatEliminated, ValidFields = 0
            };

            state.AppendEvent(e1);
            state.AppendEvent(e1); // duplicate ignored
            state.AppendEvent(e2);
            state.AppendEvent(e3);

            Assert.That(state.Entries.Count, Is.EqualTo(3));
            Assert.That(state.FilterEvents(faction: Faction.Lattice).Count(), Is.EqualTo(1));
            Assert.That(state.FilterEvents(seat: 2).Single().Event.Sequence, Is.EqualTo(3u));
            Assert.That(state.FilterEvents(category: DoctrineEventFilterCategory.Technology).Single().Event.Sequence, Is.EqualTo(1u));
            Assert.That(state.FilterEvents(category: DoctrineEventFilterCategory.Elimination).Single().Event.Sequence, Is.EqualTo(3u));

            // Origin (0,0) with Location flag is accepted; missing Location flag is rejected.
            Assert.That(state.TryGetFocusTarget(2, out var originTarget), Is.True);
            Assert.That(originTarget, Is.EqualTo(Vector2.zero));
            Assert.That(state.TryGetFocusTarget(3, out _), Is.False);

            // Auto-open triggers once when finished becomes true, then resets on Reset().
            Assert.That(state.ConsumeMatchFinishedAutoOpen(false), Is.False);
            Assert.That(state.ConsumeMatchFinishedAutoOpen(true), Is.True);
            Assert.That(state.ConsumeMatchFinishedAutoOpen(true), Is.False);
            state.Reset();
            Assert.That(state.Entries.Count, Is.Zero);
            Assert.That(state.ConsumeMatchFinishedAutoOpen(true), Is.True);
        }

        [Test]
        public void InvariantFormattersAndLegacyMatchWithoutLedgerWorkCleanly()
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
                Assert.That(SpectatorFormatters.FormatMass(1234.5), Is.EqualTo("1,234.5"));
                Assert.That(SpectatorFormatters.FormatKillLossRatio(null), Is.EqualTo("N/A"));
                Assert.That(SpectatorFormatters.FormatKillLossRatio(double.PositiveInfinity), Is.EqualTo("∞"));
                Assert.That(SpectatorFormatters.FormatKillLossRatio(1.75), Is.EqualTo("1.75"));
                Assert.That(SpectatorFormatters.FormatStallDuration(45), Is.EqualTo("1.50 s"));
                Assert.That(SpectatorFormatters.FormatDomainTriple(new DomainForceCounters { Built = 3, Lost = 1, Killed = 2 }),
                    Is.EqualTo("3 / 1 / 2"));
                Assert.That(SpectatorFormatters.FormatDoctrineEventLabel(AiEventKind.ReclaimSpike), Is.EqualTo("Reclaim spike"));
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }

            // Legacy match without SeatLedger buffer still simulates and samples without throwing.
            using var f = new CombatTestWorld(new[] { Seat(0), Seat(4) }, configure: Quiet);
            f.Manager.RemoveComponent<SeatLedger>(f.Match);
            ShootAt(f, f.Units[1], 10, 0, 0, 0);
            f.Step();
            var snapshot = Sample(f, new SpectatorTelemetryCollector());
            Assert.That(snapshot.Seats[0].Enabled, Is.True);
            Assert.That(snapshot.Seats[0].Ledger.TotalDamageDealt, Is.Zero);
        }

        private static SeatLedger[] ReadLedger(CombatTestWorld f) =>
            f.Manager.GetBuffer<SeatLedger>(f.Match).AsNativeArray().ToArray();

        private static SpectatorTelemetrySnapshot Sample(CombatTestWorld f, SpectatorTelemetryCollector collector,
            SpectatorTelemetrySnapshot snapshot = null)
        {
            snapshot ??= new SpectatorTelemetrySnapshot();
            collector.Sample(f.Manager, f.Match, null, snapshot, 1);
            return snapshot;
        }

        private static uint Id(CombatTestWorld f, Entity unit) => f.Manager.GetComponentData<SimId>(unit).Value;
        private static float Hp(CombatTestWorld f, Entity unit) => f.Manager.GetComponentData<Health>(unit).Current;

        private static UnitDefinitionBlob Definition(CombatTestWorld f, Entity unit)
        {
            using var query = f.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            return query.GetSingleton<UnitCatalogSingleton>().Catalog.Value.GetByIndex(
                f.Manager.GetComponentData<UnitIdentity>(unit).CatalogIndex);
        }

        private static float MassCost(CombatTestWorld f, Entity unit) => Definition(f, unit).Combat.MassCost;

        private static Entity AddWreck(CombatTestWorld f, uint id, UnitPose pose, float amount)
        {
            var wreck = f.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage), typeof(UnitIdentity));
            f.Manager.SetComponentData(wreck, new SimId { Value = id });
            f.Manager.SetComponentData(wreck, pose);
            f.Manager.SetComponentData(wreck, new Wreckage { MassValue = amount });
            f.Manager.SetComponentData(wreck, f.Manager.GetComponentData<UnitIdentity>(f.Units[^1]));
            return wreck;
        }

        private static void ShootAt(CombatTestWorld f, Entity victim, float damage, byte seat, byte team, uint source,
            float splash = 0, uint shotId = 1, bool waterborne = false)
        {
            var pose = f.Manager.GetComponentData<UnitPose>(victim);
            var definition = Definition(f, victim);
            using var mapQuery = f.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            float plateauY = (int)ElevationTier.Plateau * mapQuery.GetSingleton<MapBlueprintSingleton>().Blueprint.Value.TierHeight;
            float baseY = definition.Identity.Domain == CombatDomain.Air
                ? math.max(pose.Elevation, plateauY) + 2f * definition.ChassisRadius : pose.Elevation;
            float centerY = baseY + (definition.Identity.Domain == CombatDomain.Submerged ? 0f : definition.ChassisRadius);
            f.Manager.GetBuffer<Projectile>(f.Match).Add(new Projectile
            {
                SourceId = source, SourceSeat = seat, Team = team, ShotId = shotId, LaunchTick = f.State.Tick + 1,
                Origin = new float3(pose.Position.x, centerY, pose.Position.y), Waterborne = waterborne,
                TargetDomains = CombatDomainMask.All, Lifetime = 1, Damage = damage, SplashRadius = splash
            });
        }

        private static CombatTestWorld BeamWorld()
        {
            var seats = new[] { Seat(0, 110), Seat(4) };
            seats[1].StartingEnergy = 100;
            var f = new CombatTestWorld(seats, configure: a =>
            {
                Quiet(a);
                if (a.UnitId != 101) return;
                a.Combat.OpticalRange = 80;
                a.Economy.EnergyGeneration = 60;
                a.Weapon = new WeaponProfile { Mode = WeaponMode.Beam, Range = 30, TurnRate = 1000,
                    ReloadTicks = 1, MuzzleHeight = 1, Damage = 1, EnergyPerShot = 1 };
            });
            f.Place(f.Units[0], 22, 14);
            f.Place(f.Units[1], 24, 14);
            f.Place(f.Units[2], 39, 14);
            var weapon = f.Manager.GetComponentData<WeaponState>(f.Units[0]);
            weapon.NextFireTick = uint.MaxValue;
            f.Manager.SetComponentData(f.Units[0], weapon);
            return f;
        }

        private static DomainForceCounters Domain(SeatLedger row, CombatDomain domain) => domain switch
        {
            CombatDomain.Land => row.Land,
            CombatDomain.SeaSurface => row.SeaSurface,
            CombatDomain.Submerged => row.Submerged,
            _ => row.Air
        };
    }
}
