using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasTransportCommandKind;

namespace RtsDemo.Tests
{
    public class AtlasAirTransportTests
    {
        // 北侧海面只留一块四米见方的陆地。岛上能站下一台攻城机甲，却走不出一个机身直径。
        static CombatTestWorld Scenario(params ushort[] roster) => new(new[]
        {
            CombatTestWorld.Funded(0, 3, 3, roster), CombatTestWorld.Funded(4, 34, 3, 175, 129)
        }, 38, 20, (x, z) => new MapCell(z < 10 || x == 16 && z == 12
            ? ElevationTier.Plains : ElevationTier.Seabed), unit =>
        {
            if (unit.UnitId != 124) unit.Weapon = default;
            if (!AtlasContainerRules.IsAirTransport(unit.UnitId)) unit.Combat.MoveSpeed = 0;
        }, reverseAllocation: true);

        static T Read<T>(CombatTestWorld w, int i) where T : unmanaged, IComponentData =>
            w.Manager.GetComponentData<T>(w.Units[i]);
        static uint Id(CombatTestWorld w, int i) => Read<SimId>(w, i).Value;
        static bool Aboard(CombatTestWorld w, int i) => w.Manager.HasComponent<EmbarkedState>(w.Units[i]);
        static DynamicBuffer<AtlasTransportTaskEntry> Queue(CombatTestWorld w, int i) =>
            w.Manager.GetBuffer<AtlasTransportTaskEntry>(w.Units[i]);
        static DynamicBuffer<EmbarkedPassenger> Cabin(CombatTestWorld w, int i) =>
            w.Manager.GetBuffer<EmbarkedPassenger>(w.Units[i]);

        static void Place(CombatTestWorld w, int i, float x, float z, float heading = 0)
        {
            w.Place(w.Units[i], x, z);
            var pose = w.Pose(i);
            pose.HeadingRadians = heading;
            w.Manager.SetComponentData(w.Units[i], pose);
        }

        static void Request(CombatTestWorld w, int host, AtlasTransportCommandKind kind, int passenger = 0,
            int sequence = 0, bool relocate = false, float2? target = null) =>
            w.Manager.GetBuffer<AtlasTransportCommand>(w.Match).Add(new AtlasTransportCommand
            {
                TransportSimId = Id(w, host), Kind = kind, TargetPosition = target ?? w.Pose(host).Position,
                PassengerSimId = passenger == 0 ? 0 : Id(w, passenger), Sequence = sequence,
                Append = sequence > 0, AllowRelocate = relocate
            });

        static void SeedCabin(CombatTestWorld w, int host, params int[] passengers)
        {
            for (int i = 0; i < passengers.Length; i++)
                w.Manager.GetBuffer<AtlasHandoverCommand>(w.Match).Add(new AtlasHandoverCommand
                {
                    HostSimId = Id(w, host), PassengerSimId = Id(w, passengers[i]), Sequence = i
                });
        }

        static void Hit(CombatTestWorld w, int target, uint shot, float damage, CombatDomainMask mask) =>
            w.Manager.GetBuffer<Projectile>(w.Match).Add(new Projectile
            {
                SourceId = Id(w, w.Units.Length - 1), SourceSeat = 4, Team = 1, ShotId = shot,
                LaunchTick = w.State.Tick + 1, Origin = w.Pose(target).Center, TargetDomains = mask,
                Lifetime = 1, Damage = damage
            });

        [Test]
        public void ThreeTierMixedReservationsBatchCadenceAndSkipOversized()
        {
            using var w = Scenario(175, 129, 133, 139, 102, 118, 111, 106, 111, 111, 111, 111, 124, 111);
            Place(w, 1, 38, 18);
            Place(w, 2, 62, 18);
            Place(w, 3, 86, 18);
            Place(w, 4, 40, 18);
            Place(w, 5, 46, 18);
            Place(w, 6, 36, 18);
            Place(w, 7, 38, 20);
            Place(w, 8, 65, 18);
            Place(w, 9, 59, 18);
            Place(w, 10, 89, 18);
            Place(w, 11, 83, 18);
            Place(w, 12, 86, 21);
            Place(w, 13, 86, 15);
            Place(w, 15, 86, 33);
            w.Manager.SetComponentData(w.Units[12], new WeaponState { NextFireTick = 16 });
            Request(w, 2, Load, 4);
            Request(w, 2, Load, 9, 1);
            Request(w, 2, Load, 8, 2);
            for (int i = 10; i <= 13; i++) Request(w, 3, Load, i, i - 10);
            for (int i = 8; i >= 4; i--) Request(w, 1, Load, i, i - 4);
            w.Step(15);
            Assert.That(Queue(w, 1).Length, Is.EqualTo(3));
            Assert.That(Queue(w, 1)[1].PassengerSimId, Is.EqualTo(Id(w, 6)));
            Assert.That(Queue(w, 2).Length, Is.EqualTo(2));
            Assert.That(Read<AtlasTransportBayState>(w, 1).DoorsOpen);
            Assert.That(Read<AtlasTransportBayState>(w, 1).Transferring, Is.False);
            w.Step();
            Assert.That(Queue(w, 1)[0].InActiveBatch);
            Assert.That(Queue(w, 1)[1].InActiveBatch, Is.False);
            Assert.That(Read<AtlasTransportBayState>(w, 3).Transferring);
            Hit(w, 4, 1, 20, CombatDomainMask.Land);
            w.Step(13);
            Assert.That(Read<Health>(w, 4).Current, Is.EqualTo(1580));
            Assert.That(Read<WeaponState>(w, 12).ShotCount, Is.Zero);
            Assert.That(Cabin(w, 1).Length, Is.Zero);
            w.Step();
            Assert.That(Cabin(w, 1).Length, Is.EqualTo(1));
            Assert.That(Cabin(w, 2).Length, Is.EqualTo(2));
            Assert.That(Cabin(w, 2)[0].PassengerSimId, Is.EqualTo(Id(w, 9)));
            Assert.That(Cabin(w, 3).Length, Is.EqualTo(4));
            Assert.That(Read<AtlasTransportBayState>(w, 3).LastTransferTick, Is.EqualTo(30));
            w.Step(15);
            StreamingEconomyTests.Assign(w, 7, 1);
            w.Step();
            Assert.That(Read<WorkAssignment>(w, 7).OrderId, Is.Zero);
            w.Step(14);
            Assert.That(AtlasContainerRules.UsedCapacity(Cabin(w, 1)), Is.EqualTo(4));
            Assert.That(Aboard(w, 5), Is.False);
            Request(w, 2, Unload, 8);
            w.Step(29);
            Assert.That(Aboard(w, 8));
            w.Step();
            Assert.That(Aboard(w, 8), Is.False);
            Assert.That(Aboard(w, 9));
        }

        [Test]
        public void DropSpotSelectionCorridorExitAndWaterBoundary()
        {
            using var w = Scenario(175, 133, 118, 106, 111, 175);
            Place(w, 1, 46, 58);
            Place(w, 5, 110, 18);
            SeedCabin(w, 1, 2, 3, 4);
            w.Step();
            Request(w, 1, Unload);
            w.Step(30);
            Assert.That(Aboard(w, 2));
            Assert.That(Aboard(w, 3), Is.False);
            Assert.That(Read<UnitIdentity>(w, 3).Domain, Is.EqualTo(CombatDomain.SeaSurface));
            Assert.That(Aboard(w, 4));
            Place(w, 1, 66, 46);
            Request(w, 1, Unload);
            w.Step(31);
            Assert.That(Aboard(w, 2));
            Assert.That(Aboard(w, 4), Is.False);
            Assert.That(w.Pose(4).Position.y, Is.GreaterThanOrEqualTo(48.6f));
            Place(w, 1, 46, 18);
            // 建筑距机身中心约 1.37 米，运输机可以悬停，但机甲的交接通道被屋顶挡住。
            Place(w, 5, 50.7f, 18);
            Request(w, 1, Unload);
            w.Step(31);
            Assert.That(Aboard(w, 2));
            Assert.That(Read<AtlasTransportState>(w, 1).BlockedUnloadTicks, Is.EqualTo(15));
            Place(w, 5, 110, 18);
            w.Step(15);
            Assert.That(Aboard(w, 2), Is.False);
            float2 offset = w.Pose(2).Position - w.Pose(1).Position;
            Assert.That(math.length(offset), Is.InRange(2.7f, 4f));
            Assert.That(offset.x, Is.EqualTo(0).Within(.001));
            Assert.That(offset.y, Is.Positive);
        }

        [Test]
        public void BlockedUnloadRelocatesAfterOneSecondAndTwoTransportsArbitrateLastSpot()
        {
            using var w = Scenario(175, 129, 129, 111, 111);
            // 两个半径三米的投送圈都只能碰到小岛西南角，任意两处候选点间距小于一辆坦克直径。
            Place(w, 1, 61.65f, 48.6f, math.PI / 2);
            Place(w, 2, 64.6f, 45.65f);
            SeedCabin(w, 2, 4);
            SeedCabin(w, 1, 3);
            w.Step();
            Request(w, 2, Unload, relocate: true);
            Request(w, 1, Unload);
            w.Step(30);
            Assert.That(Aboard(w, 3), Is.False);
            Assert.That(Aboard(w, 4));
            Assert.That(Read<AtlasTransportState>(w, 2).BlockedUnloadTicks, Is.EqualTo(15));
            w.Step(14);
            Assert.That(Read<AtlasTransportState>(w, 2).RelocateAttempts, Is.Zero);
            w.Step();
            var task = Read<AtlasTransportState>(w, 2);
            Assert.That(task.LastBlockedTick, Is.EqualTo(w.State.Tick));
            Assert.That(task.RelocateAttempts, Is.EqualTo(1));
            Assert.That(task.Phase, Is.EqualTo(AtlasTransportPhase.Approaching));
            Assert.That(math.distance(task.TargetPosition, task.RelocateOrigin), Is.EqualTo(4).Within(.001));
            Assert.That(Read<AtlasTransportBayState>(w, 2).DoorsOpen, Is.False);
            Assert.That(Aboard(w, 4));
        }

        [Test]
        public void DryLandLandingRepairLowAirTargetingAndTakeoffCancellation()
        {
            using var w = Scenario(175, 129, 169, 169, 111);
            Place(w, 1, 46, 58);
            Place(w, 2, 42, 18);
            Place(w, 3, 50, 18);
            w.Manager.SetComponentData(w.Units[1], new Health { Current = 90 });
            w.Manager.SetComponentData(w.Units[4], new Health { Current = 100 });
            SeedCabin(w, 1, 4);
            w.Step();
            Request(w, 1, LandForRepair);
            w.Step();
            Assert.That(Read<AtlasTransportState>(w, 1).LandingBlocked);
            Place(w, 1, 46, 18);
            float hover = w.Pose(1).Elevation;
            Place(w, 2, 46, 18);
            Request(w, 1, LandForRepair);
            w.Step(2);
            Assert.That(Read<AtlasTransportState>(w, 1).LandingBlocked);
            Place(w, 2, 42, 18);
            w.Step(14);
            Assert.That(Read<AtlasTransportLandingState>(w, 1).ReadyForGroundRepair, Is.False);
            Assert.That(Read<AtlasTransportBayState>(w, 1).LandingProgress, Is.EqualTo(14f / 15).Within(.0001));
            w.Step();
            Assert.That(Read<AtlasTransportLandingState>(w, 1).ReadyForGroundRepair);
            Assert.That(w.Pose(1).Elevation, Is.EqualTo(w.Map.Elevations.PlainsY + .55f).Within(.001));
            Assert.That(Read<UnitIdentity>(w, 1).Domain, Is.EqualTo(CombatDomain.Air));
            Hit(w, 1, 1, 10, CombatDomainMask.Air);
            w.Step();
            Assert.That(Read<Health>(w, 1).Current, Is.EqualTo(80));
            w.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Repair, TargetId = Id(w, 1) });
            StreamingEconomyTests.Assign(w, 2, 1);
            StreamingEconomyTests.Assign(w, 3, 1);
            w.StepEconomy(3);
            float hp = Read<Health>(w, 1).Current;
            Assert.That(hp, Is.EqualTo(80 + 180 * 2f / 25).Within(.001));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(6).Within(.001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(20).Within(.001));
            Assert.That(Read<Health>(w, 4).Current, Is.EqualTo(100));
            Request(w, 1, TakeOff);
            w.Step();
            Assert.That(Read<AtlasTransportLandingState>(w, 1).ReadyForGroundRepair, Is.False);
            Assert.That(w.Pose(1).Elevation, Is.LessThan(hover));
            w.StepEconomy();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(Read<Health>(w, 1).Current, Is.EqualTo(hp));
            w.Step(13);
            Assert.That(w.Pose(1).Elevation, Is.EqualTo(hover).Within(.001));
            Assert.That(Read<AtlasTransportBayState>(w, 1).LandingProgress, Is.Zero);
        }

        [Test]
        public void SameTickRealBatchHandoverAndShootdownCollateralAccounting()
        {
            using var w = Scenario(175, 129, 111, 106, 129, 111);
            Place(w, 1, 38, 18);
            Place(w, 2, 40, 18);
            Place(w, 3, 36, 18);
            Place(w, 4, 66, 18);
            Place(w, 5, 68, 18);
            Request(w, 1, Load, 2);
            Request(w, 1, Load, 3, 1);
            w.Step(45);
            Assert.That(Cabin(w, 1).Length, Is.EqualTo(2));
            Request(w, 1, Unload);
            Request(w, 4, Load, 5);
            w.Step(29);
            Assert.That(Aboard(w, 2));
            Assert.That(Aboard(w, 5), Is.False);
            Hit(w, 1, 1, 1000, CombatDomainMask.Air);
            Hit(w, 4, 2, 1000, CombatDomainMask.Air);
            w.Step();
            Assert.That(Aboard(w, 2), Is.False);
            Assert.That(Read<Health>(w, 2).Current, Is.EqualTo(280));
            var audit = w.Manager.GetBuffer<AtlasCollateralLoss>(w.Match);
            Assert.That(audit.Length, Is.EqualTo(2));
            Assert.That(audit[0].PassengerSimId, Is.EqualTo(Id(w, 3)));
            Assert.That(audit[1].PassengerSimId, Is.EqualTo(Id(w, 5)));
            Assert.That(audit[1].Tick, Is.EqualTo(w.State.Tick));
            Assert.That(Read<Wreckage>(w, 3).MassValue, Is.EqualTo(17.5f));
            Assert.That(Read<Wreckage>(w, 5).MassValue, Is.EqualTo(60));
            var ledger = w.Manager.GetBuffer<SeatLedger>(w.Match);
            Assert.That(ledger[1].Killed, Is.EqualTo(2));
            Assert.That(ledger[1].TotalDamageDealt, Is.EqualTo(360));
            Assert.That(ledger[0].Lost, Is.EqualTo(4));
        }

        [Test]
        public void FogOfWarMasksTransportStateAndRelocateNeverPeeksHiddenEnemies()
        {
            foreach (bool visible in new[] { false, true })
            {
                using var w = Scenario(175, 129, 111);
                Place(w, 1, 42, 46, math.PI);
                Place(w, 4, 42, 42);
                SeedCabin(w, 1, 2);
                w.Step();
                Request(w, 1, Unload, relocate: true);
                w.Step(44);
                var ids = new List<uint>();
                Assert.That(AtlasIntelBoundary.TryInspectTransportState(w.Manager, w.Units[1], 0, out var own, ids));
                Assert.That(own.BlockedUnloadTicks, Is.EqualTo(15));
                CollectionAssert.AreEqual(new[] { Id(w, 2) }, ids);
                Assert.That(AtlasIntelBoundary.TryInspectTransportState(w.Manager, w.Units[1], 1, out var hidden, ids), Is.False);
                Assert.That(hidden, Is.EqualTo(default(AtlasTransportState)));
                Assert.That(ids, Is.Empty);
                w.Manager.SetComponentData(w.Units[4], new TeamIntel
                {
                    Team0 = new IntelEcho { Position = w.Pose(4).Position, Mask = visible ? IntelMask.Optical : IntelMask.None }
                });
                w.Step();
                var task = Read<AtlasTransportState>(w, 1);
                Assert.That(task.RelocateAttempts, Is.EqualTo(1));
                Assert.That(math.distance(task.TargetPosition, w.Pose(4).Position) > .01f, Is.EqualTo(visible));
            }
        }
    }
}
