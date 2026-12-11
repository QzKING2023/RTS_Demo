using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AmalgamSimulationTests
    {
        [Test]
        public void RenumberedMotherSplitsAndRecordsChildDefinition()
        {
            var seats = Seats();
            seats[0].Loadout[0].UnitId = 901;
            using var f = new CombatTestWorld(seats, configure: asset =>
            {
                Quiet(asset);
                if (asset.UnitId == 301) asset.UnitId = 901;
            });
            f.Manager.AddBuffer<DoctrineOutcome>(f.Match);
            var command = Command(1, 901, new int2(7,4), 1, 32);
            command.ProtectTierFloor = 1;
            f.Manager.GetBuffer<AmalgamFissionCommand>(f.Match).Add(command);
            f.StepFull();
            var child = f.Find(f.State.NextSimId);
            AssertMass(f, child, 32);
            Assert.That(f.Manager.GetComponentData<UnitIdentity>(child).UnitId, Is.EqualTo(901));
            var outcome = f.Manager.GetBuffer<DoctrineOutcome>(f.Match)[0];
            Assert.That(outcome.Kind, Is.EqualTo(DoctrineOutcomeKind.Split));
            Assert.That(outcome.Product, Is.EqualTo(901));
        }

        [Test]
        public void MotherMovementAndMassTraversesLandRampsAndWaterInBothDirections()
        {
            using var f = new CombatTestWorld(Seats(), terrain: (x, z) => x switch
            {
                3 => new MapCell(ElevationTier.Plains, RampDirection.PositiveX),
                4 => new MapCell(ElevationTier.Plateau),
                5 => new MapCell(ElevationTier.Plains, RampDirection.NegativeX),
                7 => new MapCell(ElevationTier.Shallows),
                8 or 9 => new MapCell(ElevationTier.Seabed),
                _ => new MapCell(ElevationTier.Plains)
            }, configure: a => a.Weapon.Mode = WeaponMode.None);

            foreach (int x in new[] { 3, 4, 6, 7, 9, 7, 4, 2 })
            {
                f.Manager.SetComponentData(f.Units[0], new LandOrder { HasGoal = true, GoalCell = new int2(x, 3) });
                for (int tick = 0; tick < 700 && (int)(f.Pose(0).Position.x / 4) != x; tick++)
                    f.Step();
                Assert.That((int)(f.Pose(0).Position.x / 4), Is.EqualTo(x));
            }
            AssertMass(f, f.Units[0], 560);
        }

        [Test]
        public void MotherMovementAndMassUsesShrunkenContactRadiusAndLowestSimIdFeeds()
        {
            using var f = new CombatTestWorld(Seats(2), configure: Quiet);
            var first = f.Units[0];
            var second = f.Units[1];
            f.Place(first, 10, 14);
            f.Place(second, 10, 14);
            // Same-position bodies would take the same shot, so move the sibling away for the hit.
            f.Place(second, 20, 14);
            Hit(f, 0, 460);
            f.Step();
            AssertMass(f, first, 100);
            Assert.That(MotherMassRules.Radius(Mother(f, first).CurrentMass),
                Is.EqualTo(1.3f * math.sqrt(100f / 560f)).Within(.0001f));

            var wreck = AddWreck(f, 500, new float2(12.1f, 14), 420);
            f.Step();
            Assert.That(f.Manager.Exists(wreck), Is.True);
            f.Place(wreck, 11.7f, 14);
            f.Place(second, 10, 14);
            f.Step();
            Assert.That(f.Manager.Exists(wreck), Is.False);
            AssertMass(f, first, 520);
            AssertMass(f, second, 560);
            Assert.That(Mother(f, first).LastFedTick, Is.EqualTo(f.State.Tick));
            Assert.That(Mother(f, first).FeedPoint, Is.EqualTo(new float2(11.7f, 14)));
            Assert.That(Mother(f, first).IsDegenerated, Is.False);
            Assert.That(f.Economy[0].TotalMassReclaimed, Is.EqualTo(420));
        }


        [Test]
        public void MotherMovementAndMassExternalKillPreemptsFeedingExtractionAndFission()
        {
            int2 deposit = new(5, 2);
            using var f = new CombatTestWorld(Seats(), configure: Quiet, deposits: new[] { deposit });
            Queue(f, 1, 307, deposit, 1);
            f.StepFull();
            var cyst = f.Find(f.State.NextSimId);
            var wreck = AddWreck(f, 500, f.Pose(0).Position, 200);
            Queue(f, 1, 311, new int2(5, 4), 2);
            uint last = f.State.NextSimId;
            f.Kill(0);
            f.StepFull();
            Assert.That(f.Manager.HasComponent<Wreckage>(f.Units[0]), Is.True);
            Assert.That(f.Manager.HasComponent<Wreckage>(cyst), Is.True);
            Assert.That(f.Manager.Exists(wreck), Is.True);
            Assert.That(f.Economy[0].TotalMassGenerated, Is.Zero);
            Assert.That(f.Economy[0].TotalMassReclaimed, Is.Zero);
            Assert.That(f.Economy[0].MotherMassStored, Is.Zero);
            Assert.That(f.State.NextSimId, Is.EqualTo(last));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FissionAndDegenerationResolvesCommandsBySequence(bool reverse)
        {
            int2 deposit = new(5, 2);
            using var f = new CombatTestWorld(Seats(), configure: a =>
                {
                    Quiet(a);
                    if (a.UnitId == 312) a.Combat.MassCost = 100;
                }, deposits: new[] { deposit },
                reverseAllocation: reverse);
            uint before = f.State.NextSimId;
            var commands = new[]
            {
                Command(1, 311, new int2(5, 4), 1),
                Command(1, 307, deposit, 2),
                Command(1, 301, new int2(7, 4), 3, 160),
                Command(1, 307, deposit, 4),
                Command(1, 307, new int2(6, 2), 5),
                Command(1, 301, new int2(8, 4), 6, 330),
                Command(1, 312, new int2(9, 4), 7),
                Command(1, 111, new int2(10, 4), 8)
            };
            var buffer = f.Manager.GetBuffer<AmalgamFissionCommand>(f.Match);
            if (reverse) Array.Reverse(commands);
            foreach (var command in commands) buffer.Add(command);
            f.StepFull();

            Assert.That(f.State.NextSimId, Is.EqualTo(before + 3));
            Assert.That(f.Manager.GetComponentData<UnitIdentity>(f.Find(before + 1)).UnitId, Is.EqualTo(311));
            var cyst = f.Manager.GetComponentData<SiphonCystState>(f.Find(before + 2));
            Assert.That(cyst.ParentMotherId, Is.EqualTo(1));
            Assert.That(cyst.DepositCell, Is.EqualTo(deposit));
            var child = f.Find(before + 3);
            AssertMass(f, child, 160);
            Assert.That(Mother(f, child).CurrentTier, Is.EqualTo(TechTier.T2));
            Assert.That(Mother(f, child).PeakTier, Is.EqualTo(TechTier.T2));
            AssertMass(f, f.Units[0], 330);
            var parent = Mother(f, f.Units[0]);
            Assert.That(parent.CurrentTier, Is.EqualTo(TechTier.T3));
            Assert.That(parent.PeakTier, Is.EqualTo(TechTier.Experimental));
            Assert.That(parent.IsDegenerated, Is.True);
            Assert.That(parent.DegenerationCount, Is.EqualTo(1));
            Assert.That(f.Economy[0].DegenerationCount, Is.EqualTo(1));
            Assert.That(f.Economy[0].MotherMassStored, Is.EqualTo(490));
            Assert.That(f.Manager.GetBuffer<SeatState>(f.Match)[0].LiveCores, Is.EqualTo(2));
        }

        [Test]
        public void FissionAndDegenerationCombatDamageDropsMultipleTiersAndLocksWeapons()
        {
            using var f = new CombatTestWorld(Seats(), configure: Quiet);
            uint before = f.State.NextSimId;
            Hit(f, 0, 450);
            Queue(f, 1, 310, new int2(5, 4), 1);
            f.Step();
            AssertMass(f, f.Units[0], 110);
            var mother = Mother(f, f.Units[0]);
            Assert.That(mother.CurrentTier, Is.EqualTo(TechTier.T1));
            Assert.That(mother.IsDegenerated, Is.True);
            Assert.That(mother.DegenerationCount, Is.EqualTo(1));
            Assert.That(f.Economy[0].DegenerationCount, Is.EqualTo(1));
            Assert.That(f.State.NextSimId, Is.EqualTo(before));

            AddWreck(f, 500, f.Pose(0).Position, 410);
            f.Step();
            AssertMass(f, f.Units[0], 520);
            Assert.That(Mother(f, f.Units[0]).IsDegenerated, Is.False);
            Assert.That(f.Economy[0].DegenerationCount, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CystRoutingAndAssassinationReleasesDepositInTheDeathTick(bool combatKill)
        {
            int2 aDeposit = new(5, 2), bDeposit = new(6, 2);
            var home = CombatTestWorld.Seat(0, 2, 3, 301, 2, 1);
            home.StartingMass = 23;
            home.MassStorageCap = 100;
            using var f = new CombatTestWorld(new[] { home, CombatTestWorld.Seat(1, 2, 6, troops: 0),
                CombatTestWorld.Seat(4, 12, 2, troops: 0), CombatTestWorld.Seat(5, 12, 6, troops: 0) },
                configure: Quiet, deposits: new[] { aDeposit, bDeposit });

            uint before = f.State.NextSimId;
            Queue(f, 1, 307, aDeposit, 1);
            Queue(f, 2, 307, bDeposit, 1);
            f.StepFull();
            var cystA = f.Find(before + 1);
            var cystB = f.Find(before + 2);
            float income = 4f / MatchState.TickRate;
            f.StepFull();
            AssertMass(f, f.Units[0], 525 + income);
            AssertMass(f, f.Units[1], 525 + income);
            Assert.That(f.Economy[0].MassStored, Is.EqualTo(23));
            Assert.That(f.Economy[0].MassGeneration, Is.EqualTo(8));
            Assert.That(f.Economy[0].TotalMassGenerated, Is.EqualTo(2 * income).Within(.0001));
            Assert.That(f.Economy[0].MotherMassStored, Is.EqualTo(1050 + 2 * income).Within(.0002f));

            if (combatKill) Hit(f, 0, 900);
            else f.Kill(0);
            Queue(f, 2, 307, aDeposit, 2);
            f.StepFull();
            var replacement = f.Find(before + 3);
            Assert.That(f.Manager.HasComponent<Wreckage>(cystA), Is.True);
            Assert.That(f.Manager.HasComponent<SiphonCystState>(cystA), Is.False);
            Assert.That(f.Manager.HasComponent<Health>(cystB), Is.True);
            Assert.That(f.Manager.GetComponentData<SiphonCystState>(replacement).ParentMotherId, Is.EqualTo(2));
            Assert.That(f.Manager.GetComponentData<SiphonCystState>(replacement).DepositCell, Is.EqualTo(aDeposit));
            Assert.That(f.Economy[0].MassGeneration, Is.EqualTo(4));
            AssertMass(f, f.Units[1], 490 + 2 * income);
            f.StepFull();
            Assert.That(f.Economy[0].MassGeneration, Is.EqualTo(8));
            Assert.That(f.Economy[0].TotalMassGenerated, Is.EqualTo(5 * income).Within(.0001));
            Assert.That(f.Economy[0].MassStored, Is.EqualTo(23));

            f.Kill(1);
            f.StepFull();
            var seat = f.Manager.GetBuffer<SeatState>(f.Match)[0];
            Assert.That(seat.LiveCores, Is.Zero);
            Assert.That(seat.EliminationTick, Is.EqualTo(f.State.Tick));
            Assert.That(f.Manager.HasComponent<Wreckage>(f.Units[2]), Is.True);
            Assert.That(f.Manager.HasComponent<Wreckage>(cystB), Is.True);
            Assert.That(f.Manager.HasComponent<Wreckage>(replacement), Is.True);
            Assert.That(f.State.Finished, Is.False);

            f.Kill(4);
            f.StepFull();
            Assert.That(f.State.Finished, Is.False);
            f.Kill(5);
            f.StepFull();
            Assert.That(f.State.Finished, Is.True);
            Assert.That(f.State.WinningTeam, Is.Zero);
        }

        [Test]
        public void SteadyStateSimulationAllocatesNoManagedMemory()
        {
            int2 deposit = new(5, 2);
            using var f = new CombatTestWorld(Seats(), configure: Quiet, deposits: new[] { deposit });
            Queue(f, 1, 307, deposit, 1);
            f.StepFull(32);
            long before = GC.GetAllocatedBytesForCurrentThread();
            f.StepFull(90);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
        }

        private static SeatSetup[] Seats(int cores = 1) => new[]
        {
            CombatTestWorld.Seat(0, 2, 3, 301, cores, 0),
            CombatTestWorld.Seat(4, 13, 3, troops: 0)
        };

        private static void Quiet(UnitDefinitionAsset asset)
        {
            asset.Weapon.Mode = WeaponMode.None;
            asset.Combat.MoveSpeed = 0;
        }

        private static MotherMassState Mother(CombatTestWorld f, Entity unit) =>
            f.Manager.GetComponentData<MotherMassState>(unit);

        private static void AssertMass(CombatTestWorld f, Entity unit, float expected)
        {
            var mother = Mother(f, unit);
            Assert.That(mother.CurrentMass, Is.EqualTo(expected).Within(.0003f));
            Assert.That(mother.MaxHealth, Is.EqualTo(mother.CurrentMass));
            Assert.That(f.Manager.GetComponentData<Health>(unit).Current, Is.EqualTo(mother.CurrentMass));
        }

        private static Entity AddWreck(CombatTestWorld f, uint id, float2 position, float mass)
        {
            var wreck = f.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(UnitIdentity), typeof(Wreckage));
            f.Manager.SetComponentData(wreck, new SimId { Value = id });
            f.Manager.SetComponentData(wreck, new UnitPose { Position = position });
            f.Manager.SetComponentData(wreck, f.Manager.GetComponentData<UnitIdentity>(f.Units[0]));
            f.Manager.SetComponentData(wreck, new Wreckage { MassValue = mass });
            return wreck;
        }

        private static void Hit(CombatTestWorld f, int unit, float damage)
        {
            var pose = f.Pose(unit);
            f.Manager.GetBuffer<Projectile>(f.Match).Add(new Projectile
            {
                ShotId = f.State.Tick + 1, Team = 1, LaunchTick = f.State.Tick + 1,
                Origin = new float3(pose.Position.x, pose.Elevation + 1f, pose.Position.y),
                TargetDomains = CombatDomainMask.Land, Damage = damage, Lifetime = 1
            });
        }

        private static AmalgamFissionCommand Command(uint mother, ushort id, int2 cell, uint sequence, float split = 0) =>
            new() { MotherSimId = mother, UnitId = id, SpawnCell = cell, Sequence = sequence, SplitMass = split };

        private static void Queue(CombatTestWorld f, uint mother, ushort id, int2 cell, uint sequence) =>
            f.Manager.GetBuffer<AmalgamFissionCommand>(f.Match).Add(Command(mother, id, cell, sequence));
    }
}
