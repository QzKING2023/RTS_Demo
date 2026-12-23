using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasCarrierCommandKind;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasAircraftCarrierTests
    {
        // 固定编队位置，避免长时间结算期间远处的敌机自行接近。进场试验单独启用轰炸机机动。
        static CombatTestWorld Scenario(ushort[] roster, bool flyBomber = false)
        {
            var seat = CombatTestWorld.Funded(0, 2, 2, roster);
            seat.StartingMass = 6000;
            seat.StartingEnergy = 18000;
            return new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 35, 19, 175, 131, 129) },
                38, 22, (x, z) => new MapCell(ElevationTier.Seabed), unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = seat.StartingMass;
                        unit.Economy.EnergyStorage = seat.StartingEnergy;
                    }
                    if (!flyBomber || unit.UnitId != 138) unit.Combat.MoveSpeed = 0;
                }, reverseAllocation: true);
        }

        static T Read<T>(CombatTestWorld w, int i) where T : unmanaged, IComponentData =>
            w.Manager.GetComponentData<T>(w.Units[i]);
        static uint Id(CombatTestWorld w, int i) => Read<SimId>(w, i).Value;
        static float Hp(CombatTestWorld w, int i) => Read<Health>(w, i).Current;
        static bool Docked(CombatTestWorld w, int i) => w.Manager.HasComponent<EmbarkedState>(w.Units[i]);
        static AtlasCarrierState State(CombatTestWorld w, int i = 1) => Read<AtlasCarrierState>(w, i);
        static AtlasCarrierDeckState Deck(CombatTestWorld w, int i = 1) => Read<AtlasCarrierDeckState>(w, i);
        static DynamicBuffer<EmbarkedPassenger> Manifest(CombatTestWorld w, int host = 1) =>
            w.Manager.GetBuffer<EmbarkedPassenger>(w.Units[host]);
        static void Damage(CombatTestWorld w, params int[] planes)
        {
            foreach (int i in planes) w.Manager.SetComponentData(w.Units[i], new Health { Current = Hp(w, i) * .5f });
        }

        static void Place(CombatTestWorld w, int i, float x, float z, float angle = 0)
        {
            w.Place(w.Units[i], x, z);
            var pose = w.Pose(i);
            pose.HeadingRadians = angle;
            w.Manager.SetComponentData(w.Units[i], pose);
        }

        static void Seed(CombatTestWorld w, int host, params int[] planes)
        {
            Damage(w, planes);
            for (int i = 0; i < planes.Length; i++)
                w.Manager.GetBuffer<AtlasHandoverCommand>(w.Match).Add(new AtlasHandoverCommand
                {
                    Kind = AtlasHandoverKind.Embark, HostSimId = Id(w, host),
                    PassengerSimId = Id(w, planes[i]), Sequence = i
                });
        }

        static void Command(CombatTestWorld w, AtlasCarrierCommandKind kind, int plane = 0,
            int host = 1, int sequence = 0, byte seat = 0) =>
            w.Manager.GetBuffer<AtlasCarrierCommand>(w.Match).Add(new AtlasCarrierCommand
            {
                Kind = kind, CarrierSimId = host == 0 ? 0 : Id(w, host), SeatIndex = seat,
                AircraftSimId = plane == 0 ? 0 : Id(w, plane), Sequence = sequence
            });

        static void Hit(CombatTestWorld w, int target, CombatDomainMask mask, float damage) =>
            w.Manager.GetBuffer<Projectile>(w.Match).Add(new Projectile
            {
                SourceId = Id(w, w.Units.Length - 1), SourceSeat = 4, Team = 1, ShotId = 77,
                LaunchTick = w.State.Tick + 1, Origin = w.Pose(target).Center, TargetDomains = mask,
                Lifetime = 1, Damage = damage
            });

        [Test]
        public void CarrierQualificationCapacitySkipQueueAndTransportExclusion()
        {
            using var w = Scenario(new ushort[] { 175, 143, 144, 138, 105, 138, 131, 105, 129, 133, 139, 105, 169 });
            Place(w, 1, 46, 42);
            Place(w, 2, 84, 42);
            Seed(w, 1, 3, 4);
            Damage(w, 1, 5, 6, 7, 8, 9, 10, 14);
            Place(w, 5, 41, 37);
            Place(w, 6, 46, 38);
            Place(w, 7, 50, 38);
            w.Step();
            Assert.That(AtlasContainerRules.CapacityOf(143), Is.EqualTo(8));
            Assert.That(AtlasContainerRules.CapacityOf(144), Is.EqualTo(24));
            Assert.That(AtlasContainerRules.UsedCapacity(Manifest(w)), Is.EqualTo(5));
            for (int i = 11; i >= 5; i--) Command(w, RequestDock, i, sequence: i);
            Command(w, RequestDock, 14);
            Command(w, RequestDock, 6, sequence: 12);
            w.Step();
            Assert.That(w.Manager.GetBuffer<AtlasCarrierQueueEntry>(w.Units[1]).Length, Is.EqualTo(3));
            Assert.That(State(w).ActiveAircraftSimId, Is.EqualTo(Id(w, 6)));
            Assert.That(State(w).ReservedWeight, Is.EqualTo(2));
            w.Step(119);
            Assert.That(Docked(w, 6) && Docked(w, 7));
            Assert.That(Docked(w, 5), Is.False);
            Assert.That(AtlasContainerRules.UsedCapacity(Manifest(w)), Is.EqualTo(8));
            Place(w, 5, 84, 37);
            Command(w, RequestDock, 5, 2);
            w.Step(60);
            Assert.That(Read<EmbarkedState>(w, 5).HostEntity, Is.EqualTo(w.Units[2]));
            Assert.That(AtlasContainerRules.UsedCapacity(Manifest(w, 2)), Is.EqualTo(4));
            Assert.That(w.Manager.GetBuffer<AtlasCarrierQueueEntry>(w.Units[1]).Length, Is.Zero);
            Command(w, ForceLaunch, 3, seat: 4);
            Place(w, 12, 49, 42);
            w.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Repair, TargetId = Id(w, 3) });
            StreamingEconomyTests.Assign(w, 12, 1);
            w.Orders.Add(new WorkOrder { Id = 2, Kind = WorkKind.Production, ProducerId = Id(w, 1), UnitId = 105 });
            float before = Hp(w, 1);
            w.StepEconomy();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(Hp(w, 1), Is.EqualTo(before));
            Assert.That(State(w).Phase, Is.EqualTo(AtlasCarrierPhase.Idle));
            Assert.That(Hp(w, 3), Is.EqualTo(1350f + .18f).Within(.001f));
        }

        static void CheckFullRepair(ushort host, ushort plane, int count, int ticks, float maximum,
            float massRate, float energyRate, float totalMass, float totalEnergy)
        {
            var roster = new ushort[count + 2];
            roster[0] = 175;
            roster[1] = host;
            var aircraft = new int[count];
            for (int i = 0; i < count; i++)
            {
                aircraft[i] = i + 2;
                roster[i + 2] = plane;
            }
            using var w = Scenario(roster);
            Place(w, 1, 46, 42);
            Seed(w, 1, aircraft);
            w.Step();
            double mass = 0, energy = 0;
            for (int step = 1; step <= ticks; step++)
            {
                w.StepEconomy();
                var seat = w.Economy[0];
                mass += seat.SettledMassSpent;
                energy += seat.SettledEnergySpent;
                if (step == 1)
                {
                    Assert.That(seat.MassDemand, Is.EqualTo(massRate).Within(.001));
                    Assert.That(seat.EnergyDemand, Is.EqualTo(energyRate).Within(.001));
                    Assert.That(seat.MassSpent, Is.EqualTo(massRate / 30).Within(.001));
                    Assert.That(seat.EnergySpent, Is.EqualTo(energyRate / 30).Within(.001));
                    Assert.That(Deck(w).Repairing);
                    foreach (int i in aircraft)
                        Assert.That(Hp(w, i), Is.EqualTo(maximum * (.5f + .5f / ticks)).Within(.001));
                }
                if (step == ticks - 1)
                    foreach (int i in aircraft) Assert.That(Hp(w, i), Is.LessThan(maximum));
            }
            foreach (int i in aircraft) Assert.That(Hp(w, i), Is.EqualTo(maximum));
            Assert.That(mass, Is.EqualTo(totalMass).Within(.005));
            Assert.That(energy, Is.EqualTo(totalEnergy).Within(.005));
            Assert.That(State(w).Phase, Is.EqualTo(AtlasCarrierPhase.Launching));
            var launches = w.Manager.GetBuffer<AtlasCarrierLaunchEntry>(w.Units[1]);
            Assert.That(launches.Length, Is.EqualTo(count));
            Assert.That(launches[0].ForceRequested, Is.False);
        }

        [Test]
        public void CarrierParallelFullRatePaidRepairAndEconomyStall()
        {
            CheckFullRepair(144, 138, 6, 2250, 2700, 54, 180, 4050, 13500);
            CheckFullRepair(143, 131, 4, 900, 560, 20, 72, 600, 2160);
            foreach (bool mass in new[] { true, false })
            {
                using var w = Scenario(new ushort[] { 175, 144, 138 });
                Place(w, 1, 46, 42);
                Seed(w, 1, 2);
                w.Step();
                var economy = w.Economy;
                var seat = economy[0];
                // 扣除核心当刻产出后，库存只能维持半刻。
                if (mass) seat.MassStored = (9f - 1f) / 60f;
                else seat.EnergyStored = (30f - 4f) / 60f;
                economy[0] = seat;
                w.StepEconomy();
                Assert.That(mass ? w.Economy[0].MassStalled : w.Economy[0].EnergyStalled);
                Assert.That(w.Economy[0].MassSpent, Is.EqualTo(.15f).Within(.001));
                Assert.That(w.Economy[0].EnergySpent, Is.EqualTo(.5f).Within(.001));
                float hp = Hp(w, 2);
                Assert.That(hp, Is.EqualTo(1350.3f).Within(.001));
                w.StepEconomy(2);
                Assert.That(Deck(w).Repairing, Is.False);
                Assert.That(Hp(w, 2), Is.EqualTo(hp));
                Command(w, ForceLaunch);
                w.StepEconomy(60);
                Assert.That(Docked(w, 2), Is.False);
                Assert.That(Hp(w, 2), Is.EqualTo(hp));
            }
        }

        [Test]
        public void CarrierRunwayPriorityForceLaunchBowClearanceAndSameTickSinking()
        {
            using (var w = Scenario(new ushort[] { 175, 144, 131, 138, 105, 131 }))
            {
                Place(w, 1, 46, 42);
                Place(w, 4, 46, 37);
                // 舰艏起飞点本身空闲，前方不足一个机身直径。
                Place(w, 5, 46, 48.6f);
                Seed(w, 1, 2, 3);
                Damage(w, 4);
                w.Step();
                w.StepEconomy();
                Assert.That(Deck(w).Repairing);
                float hp = Hp(w, 2);
                Command(w, RequestDock, 4);
                Command(w, ForceLaunch);
                for (int i = 0; i < 60; i++)
                {
                    w.StepEconomy();
                    Assert.That(w.Economy[0].MassSpent, Is.Zero);
                    Assert.That(w.Economy[0].EnergySpent, Is.Zero);
                    Assert.That(Hp(w, 2), Is.EqualTo(hp));
                    Assert.That(Deck(w).Repairing, Is.False);
                }
                Assert.That(State(w).ActiveAircraftSimId, Is.EqualTo(Id(w, 2)));
                Assert.That(Deck(w).Activity, Is.EqualTo(AtlasCarrierDeckActivity.Launching));
                Assert.That(State(w).LaunchBlocked);
                Assert.That(State(w).PhaseTicksRemaining, Is.Zero);
                Assert.That(Deck(w).RunwayProgress, Is.EqualTo(1));
                Assert.That(Manifest(w).Length, Is.EqualTo(2));
                Assert.That(Docked(w, 4), Is.False);
                float altitude = w.Pose(5).Elevation;
                Place(w, 5, 66, 42);
                Hit(w, 1, CombatDomainMask.SeaSurface, 50000);
                w.Step();
                Assert.That(Docked(w, 2), Is.False);
                Assert.That(Hp(w, 2), Is.EqualTo(hp));
                Assert.That(w.Pose(2).Elevation, Is.EqualTo(altitude));
                Assert.That(w.Pose(2).Position.y, Is.EqualTo(46.35f).Within(.001));
                Assert.That(Read<Wreckage>(w, 3).MassValue, Is.EqualTo(1350));
                Assert.That(w.Manager.GetBuffer<AtlasCollateralLoss>(w.Match).Length, Is.EqualTo(1));
                Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[1].Killed, Is.EqualTo(1));
                Assert.That(w.Manager.HasComponent<AtlasCarrierState>(w.Units[1]), Is.False);
                Assert.That(w.Manager.HasComponent<AtlasCarrierDeckState>(w.Units[1]), Is.False);
                Assert.That(w.Manager.HasBuffer<AtlasCarrierQueueEntry>(w.Units[1]), Is.False);
                Assert.That(w.Manager.HasBuffer<AtlasCarrierLaunchEntry>(w.Units[1]), Is.False);
            }

            foreach (int tick in new[] { 59, 60 })
            {
                using var w = Scenario(new ushort[] { 175, 143, 131, 138 });
                Place(w, 1, 46, 42);
                Seed(w, 1, 2, 3);
                w.Step();
                Command(w, ForceLaunch, 2);
                w.Step(tick - 1);
                Hit(w, 1, CombatDomainMask.SeaSurface, 50000);
                w.Step();
                Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[1].Killed, Is.EqualTo(1));
                Assert.That(Read<Wreckage>(w, 3).MassValue, Is.EqualTo(1350));
                if (tick == 59) Assert.That(Read<Wreckage>(w, 2).MassValue, Is.EqualTo(300));
                else Assert.That(Hp(w, 2), Is.EqualTo(280));
            }
        }

        [Test]
        public void CarrierLandingVulnerabilityTurnAbortAndCooldownDisengageFreeze()
        {
            using (var w = Scenario(new ushort[] { 175, 144, 131, 138 }, flyBomber: true))
            {
                Place(w, 1, 46, 42);
                Place(w, 2, 46, 37);
                Place(w, 3, 88, 37);
                Place(w, 6, 46, 49);
                Damage(w, 2, 3);
                float altitude = w.Pose(2).Elevation;
                Command(w, RequestDock, 2);
                Hit(w, 2, CombatDomainMask.Air, 10);
                w.Step();
                Assert.That(Hp(w, 2), Is.EqualTo(270));
                Assert.That(Deck(w).Activity, Is.EqualTo(AtlasCarrierDeckActivity.Landing));
                Assert.That(Deck(w).RunwayProgress, Is.EqualTo(1f / 60).Within(.0001));
                Assert.That(w.Pose(2).Elevation, Is.EqualTo(altitude));
                Assert.That(Read<WeaponState>(w, 2).ShotCount, Is.Zero);
                Place(w, 1, 46, 42, 1);
                w.Step();
                Assert.That(State(w).Phase, Is.EqualTo(AtlasCarrierPhase.Idle));
                Assert.That(State(w).ReservedWeight, Is.Zero);
                Place(w, 1, 46, 42);
                w.Step();
                Assert.That(State(w).ReservedWeight, Is.EqualTo(2));
                Place(w, 5, 46, 40);
                w.Step();
                Assert.That(State(w).ReservedWeight, Is.Zero);
                Place(w, 5, 140, 70);
                w.Step();
                Assert.That(State(w).ReservedWeight, Is.EqualTo(2));
                Command(w, CancelDock, 2, 0);
                w.Step();
                Assert.That(State(w).ReservedWeight, Is.Zero);
                Assert.That(Deck(w).Activity, Is.EqualTo(AtlasCarrierDeckActivity.None));
                Assert.That(Docked(w, 2), Is.False);
                Place(w, 2, 30, 30);
                Place(w, 3, 46, 36);
                var weapon = new WeaponState
                {
                    NextFireTick = w.State.Tick + 100, BreakingAway = true, PassOrigin = new float2(43, 34)
                };
                weapon.Additional.Add(new WeaponMount { NextFireTick = w.State.Tick + 120 });
                w.Manager.SetComponentData(w.Units[3], weapon);
                Command(w, RequestDock, 3);
                w.Step(59);
                Assert.That(Docked(w, 3), Is.False);
                Assert.That(w.Pose(3).Position.y, Is.GreaterThan(40));
                Assert.That(w.Pose(3).Elevation, Is.EqualTo(altitude));
                w.Step();
                Assert.That(Docked(w, 3));
                Assert.That(Deck(w).LastHandoverTick, Is.EqualTo(w.State.Tick));
                // 航母带着轰炸机驶出原投弹点的射程，不能把航母位移算作轰炸机脱离。
                Place(w, 1, 95, 42);
                w.StepEconomy(30);
                Command(w, ForceLaunch, 3);
                w.StepEconomy(60);
                Assert.That(Docked(w, 3), Is.False);
                var restored = Read<WeaponState>(w, 3);
                Assert.That(restored.NextFireTick, Is.EqualTo(w.State.Tick + 40));
                Assert.That(restored.Additional[0].NextFireTick, Is.EqualTo(w.State.Tick + 60));
                Assert.That(restored.BreakingAway);
                Assert.That(restored.PassOrigin, Is.EqualTo(weapon.PassOrigin));
            }

            foreach (ushort carrier in new ushort[] { 143, 144 })
            {
                using var w = Scenario(new ushort[] { 175, carrier, 138 });
                Place(w, 1, 46, 26);
                Seed(w, 1, 2);
                w.Step();
                Place(w, 5, 46, 36);
                w.Manager.SetComponentData(w.Units[1], new LandOrder
                {
                    AttackGround = true, GroundPosition = new float2(46, 64)
                });
                w.StepEconomy();
                Assert.That(Deck(w).Repairing);
                var weapon = Read<WeaponState>(w, 1);
                Assert.That(weapon.ShotCount, Is.Positive);
                if (carrier == 144) Assert.That(weapon.Additional[0].ShotCount, Is.Positive);
            }
        }

        [Test]
        public void CarrierIntelBoundaryHidesManifestQueueAndLaunchStateFromEnemy()
        {
            using var w = Scenario(new ushort[] { 175, 144, 138, 131, 105 });
            Place(w, 1, 46, 42);
            Seed(w, 1, 2, 3);
            Damage(w, 4);
            w.Step();
            Command(w, RequestDock, 4);
            Command(w, ForceLaunch, 3);
            w.StepEconomy();
            var carrier = w.Units[1];
            var manifest = new List<uint>();
            var queue = new List<uint>();
            var launches = new List<uint>();
            Assert.That(AtlasIntelBoundary.TryInspectContainer(w.Manager, carrier, 0, out int capacity,
                out int occupied, manifest));
            Assert.That(capacity, Is.EqualTo(24));
            Assert.That(occupied, Is.EqualTo(6));
            CollectionAssert.AreEqual(new[] { Id(w, 2), Id(w, 3) }, manifest);
            Assert.That(AtlasIntelBoundary.TryInspectCarrierState(w.Manager, carrier, 0, out var own, queue, launches));
            Assert.That(own.ActiveAircraftSimId, Is.EqualTo(Id(w, 3)));
            CollectionAssert.AreEqual(new[] { Id(w, 4) }, queue);
            CollectionAssert.AreEqual(new[] { Id(w, 3) }, launches);
            w.Manager.SetComponentData(carrier, new TeamIntel
            {
                Team1 = new IntelEcho { Mask = IntelMask.Optical, Position = w.Pose(1).Position }
            });
            Assert.That(AtlasIntelBoundary.TryInspectContainer(w.Manager, carrier, 1, out capacity,
                out occupied, manifest), Is.False);
            Assert.That(capacity, Is.Zero);
            Assert.That(occupied, Is.Zero);
            Assert.That(AtlasIntelBoundary.TryInspectCarrierState(w.Manager, carrier, 1, out var hidden,
                queue, launches), Is.False);
            Assert.That(hidden, Is.EqualTo(default(AtlasCarrierState)));
            Assert.That(manifest, Is.Empty);
            Assert.That(queue, Is.Empty);
            Assert.That(launches, Is.Empty);
            Assert.That(Deck(w).Repairing);
            Assert.That(Deck(w).Activity, Is.EqualTo(AtlasCarrierDeckActivity.Launching));
            CollectionAssert.AreEquivalent(new[] { "Repairing", "Activity", "RunwayProgress", "LastHandoverTick" },
                System.Array.ConvertAll(typeof(AtlasCarrierDeckState).GetFields(), field => field.Name));
        }
    }
}
