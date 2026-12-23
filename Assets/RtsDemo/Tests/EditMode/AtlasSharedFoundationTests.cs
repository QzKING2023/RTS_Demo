using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasContainerRules;

namespace RtsDemo.Tests
{
    public class AtlasSharedFoundationTests
    {
        static CombatTestWorld Scenario(params ushort[] roster)
        {
            var size = new int2(38, 18);
            var cells = new MapCell[size.x * size.y];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / size.x >= 10 ? ElevationTier.Seabed : ElevationTier.Plains);
            // 核潜艇需要至少十米水深，使用正式地图的海床标高。
            var map = new MapBlueprint(size, 4, MapElevations.Default, MapSymmetry.MirrorX, cells, System.Array.Empty<int2>());
            var setup = new MatchSetup
            {
                Seats = new[] { CombatTestWorld.Funded(0, 3, 3, roster), CombatTestWorld.Funded(4, 34, 3, 175, 111) }
            };
            return new CombatTestWorld(map, setup, unit =>
            {
                unit.Combat.MoveSpeed = 0;
                if (unit.UnitId == 115) unit.Combat.RadarRange = 32;
                else if (unit.UnitId != 111) unit.Weapon = default;
            });
        }

        static T Read<T>(CombatTestWorld w, int index) where T : unmanaged, IComponentData =>
            w.Manager.GetComponentData<T>(w.Units[index]);

        static uint Id(CombatTestWorld w, int index) => Read<SimId>(w, index).Value;

        static void Transfer(CombatTestWorld w, int host, int passenger, AtlasHandoverKind kind = AtlasHandoverKind.Embark,
            UnitPose pose = default, int sequence = 0) =>
            w.Manager.GetBuffer<AtlasHandoverCommand>(w.Match).Add(new AtlasHandoverCommand
            {
                HostSimId = Id(w, host), PassengerSimId = Id(w, passenger), Kind = kind,
                TargetPose = pose, Sequence = sequence
            });

        static void Hit(CombatTestWorld w, int target, uint shot, float damage = 10000, float splash = 0) =>
            w.Manager.GetBuffer<Projectile>(w.Match).Add(new Projectile
            {
                SourceId = Id(w, w.Units.Length - 1), SourceSeat = 4, Team = 1, ShotId = shot,
                LaunchTick = w.State.Tick + 1, Origin = w.Pose(target).Center, TargetDomains = CombatDomainMask.All,
                Lifetime = 1, Damage = damage, SplashRadius = splash, GroundSplashOnly = splash > 0
            });

        [Test]
        public void EmbarkAndCarrierQualificationEnforcesCapacityWeightsAndExclusions()
        {
            using var w = Scenario(175, 129, 111, 102, 106, 111);
            UnitIdentity Unit(ushort id)
            {
                Assert.That(w.Catalog.TryGetById(id, out var def));
                return def.Identity;
            }
            CollectionAssert.AreEqual(new[] { 4, 12, 32, 8, 24 },
                new ushort[] { 129, 133, 139, 143, 144 }.Select(CapacityOf));
            CollectionAssert.AreEqual(new byte[] { 1, 2, 4, 0 },
                new[] { TechTier.T1, TechTier.T2, TechTier.T3, TechTier.Experimental }.Select(SlotWeightOf));
            var transport = Unit(129);
            bool Load(UnitIdentity passenger, byte seat = 0, bool alive = true, bool site = false,
                bool leaving = false, bool aboard = false) =>
                CanEmbarkTransport(transport, 0, passenger, seat, alive, site, leaving, aboard);
            var engineer = Unit(169);
            engineer.Domain = CombatDomain.SeaSurface;
            Assert.That(Load(engineer));
            Assert.That(Load(engineer, 1) || Load(engineer, 4) || Load(engineer, leaving: true) ||
                Load(engineer, alive: false) || Load(engineer, site: true) || Load(engineer, aboard: true), Is.False);
            foreach (ushort id in new ushort[] { 122, 109, 138, 114, 120 }) Assert.That(Load(Unit(id)), Is.False);
            var carrier = Unit(144);
            bool Dock(ushort id, byte seat = 0, float hp = 50, bool leaving = false) =>
                CanDockCarrier(carrier, 0, Unit(id), seat, true, false, leaving, false, true, hp, 100);
            Assert.That(Dock(138));
            foreach (ushort id in new ushort[] { 129, 133, 139, 111, 114 }) Assert.That(Dock(id), Is.False);
            Assert.That(Dock(138, hp: 100) || Dock(138, 1) || Dock(138, 4) || Dock(138, leaving: true), Is.False);

            for (int i = 5; i >= 2; --i) Transfer(w, 1, i);
            w.Step();
            var manifest = w.Manager.GetBuffer<EmbarkedPassenger>(w.Units[1]);
            Assert.That(UsedCapacity(manifest), Is.EqualTo(4));
            Assert.That(HasRoom(129, manifest, 1), Is.False);
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[5]), Is.False);
        }

        [Test]
        public void SameTickHandoverSettlesBeforeFatalDamageAndSplash()
        {
            using var w = Scenario(175, 129, 111, 143, 105, 129, 111, 111, 111, 138);
            w.Place(w.Units[1], 30, 18);
            w.Place(w.Units[3], 42, 54);
            w.Place(w.Units[5], 54, 18);
            w.Place(w.Units[6], 70, 18);
            w.Place(w.Units[7], 86, 18);
            var landing = w.Pose(7);
            landing.Position.x += 3;
            var launch = w.Pose(4);
            launch.Position = new float2(62, 50);
            launch.Elevation = UnitPlacement.At(ref w.Map, w.Catalog.GetByIndex(Read<UnitIdentity>(w, 4).CatalogIndex),
                launch.Position).Center.y;
            Transfer(w, 1, 2);
            Transfer(w, 3, 4);
            Transfer(w, 3, 9);
            w.Kill(8);
            w.Step();
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[2]));
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[4]));
            Transfer(w, 1, 2, AtlasHandoverKind.Disembark, landing);
            Transfer(w, 3, 4, AtlasHandoverKind.CarrierLaunch, launch);
            Transfer(w, 5, 6);
            Transfer(w, 5, 8);
            Hit(w, 6, 1);
            Hit(w, 7, 2, 20, 4);
            Hit(w, 1, 3);
            Hit(w, 3, 4);
            Hit(w, 5, 5);
            w.Step();
            Assert.That(Read<Health>(w, 2).Current, Is.EqualTo(260));
            Assert.That(w.Pose(2).Position, Is.EqualTo(landing.Position));
            Assert.That(w.Pose(4).Position, Is.EqualTo(launch.Position));
            Assert.That(Read<Health>(w, 4).Current, Is.Positive);
            foreach (int i in new[] { 1, 3, 5, 6, 8 }) Assert.That(w.Manager.HasComponent<Wreckage>(w.Units[i]));
            var losses = w.Manager.GetBuffer<AtlasCollateralLoss>(w.Match);
            Assert.That(losses.Length, Is.EqualTo(2));
            Assert.That(losses[0].PassengerSimId, Is.EqualTo(Id(w, 9)));
            Assert.That(w.Pose(9).Elevation, Is.EqualTo(w.Map.WaterY));
            Assert.That(Read<Wreckage>(w, 9).MassValue, Is.EqualTo(1350));
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[8]), Is.False);
            Assert.That(losses[1].PassengerSimId, Is.EqualTo(Id(w, 6)));
            Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[1].Killed, Is.EqualTo(3));
            Assert.That(w.Manager.GetBuffer<AtlasHandoverCommand>(w.Match).Length, Is.Zero);
        }

        [Test]
        public void HostDestructionAndEliminationAccountCollateralLossAndSeparateWrecks()
        {
            foreach (bool eliminate in new[] { false, true })
            {
                using var w = Scenario(175, 129, 111, 106);
                w.Manager.AddBuffer<BattlefieldLoss>(w.Match);
                w.Place(w.Units[1], 46, 18);
                Transfer(w, 1, 2, sequence: 2);
                Transfer(w, 1, 3, sequence: 1);
                if (eliminate) w.Kill(0);
                else Hit(w, 1, 1);
                w.Step();
                var rows = w.Manager.GetBuffer<SeatLedger>(w.Match);
                Assert.That(rows[1].Killed, Is.EqualTo(eliminate ? 0 : 1));
                Assert.That(rows[1].MassKilled, Is.EqualTo(eliminate ? 0 : 150));
                Assert.That(rows[1].TotalDamageDealt, Is.EqualTo(eliminate ? 0 : 180));
                Assert.That(rows[1].ConfirmedKilled, Is.Zero);
                Assert.That(rows[1].ConfirmedDamageDealt, Is.Zero);
                Assert.That(rows[1].ConfirmedMassKilled, Is.Zero);
                Assert.That(rows[0].Lost, Is.EqualTo(eliminate ? 4 : 3));
                Assert.That(rows[0].Air.Lost, Is.EqualTo(1));
                if (!eliminate)
                {
                    Assert.That(rows[0].Land.Lost, Is.EqualTo(2));
                    Assert.That(rows[0].MassLost, Is.EqualTo(305));
                }
                Assert.That(w.State.Finished, Is.EqualTo(eliminate));
                Assert.That(w.Manager.GetBuffer<BattlefieldLoss>(w.Match).Length, Is.EqualTo(eliminate ? 1 : 3));
                Assert.That(Read<Wreckage>(w, 1).MassValue, Is.EqualTo(75));
                var audit = w.Manager.GetBuffer<AtlasCollateralLoss>(w.Match);
                Assert.That(audit.Length, Is.EqualTo(2));
                Assert.That(MapQuery.TryGetSurfaceHeight(ref w.Map, w.Pose(1).Position, out float ground));
                for (int i = 0; i < 2; i++)
                {
                    int passenger = 3 - i;
                    Assert.That(audit[i].PassengerSimId, Is.EqualTo(Id(w, passenger)));
                    Assert.That(audit[i].PassengerSeat, Is.Zero);
                    Assert.That(audit[i].Tick, Is.EqualTo(w.State.Tick));
                    Assert.That(audit[i].MassCost, Is.EqualTo(i == 0 ? 35 : 120));
                    Assert.That(audit[i].UnitId, Is.EqualTo(Read<UnitIdentity>(w, passenger).UnitId));
                    Assert.That(audit[i].HostSimId, Is.EqualTo(Id(w, 1)));
                    Assert.That(audit[i].ClearedByElimination, Is.EqualTo(eliminate));
                    Assert.That(audit[i].KillerSeat, Is.EqualTo(eliminate ? byte.MaxValue : 4));
                    Assert.That(Read<Wreckage>(w, passenger).MassValue, Is.EqualTo(i == 0 ? 17.5f : 60f));
                    Assert.That(w.Pose(passenger).Position, Is.EqualTo(w.Pose(1).Position));
                    Assert.That(w.Pose(passenger).Elevation, Is.EqualTo(math.max(ground, w.Map.WaterY)));
                    Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[passenger]), Is.False);
                }
            }
        }

        [Test]
        public void EmbarkedUnitFreezesCombatVisionAndEngineeringWhilePreservingCooldownAndBrace()
        {
            using var w = Scenario(175, 129, 115, 106, 111, 111);
            w.Place(w.Units[7], 132, 14);
            w.Place(w.Units[2], 118, 14);
            w.Place(w.Units[3], 118, 18);
            w.Place(w.Units[4], 112, 18);
            w.Place(w.Units[5], 114, 22);
            w.Kill(5);
            w.Manager.SetComponentData(w.Units[4], new Health { Current = 100 });
            var gun = new WeaponState
            {
                NextFireTick = 3, ShotCount = 2, StillTicks = 18, TargetId = Id(w, 6),
                HasPreviousPose = true, PreviousPosition = w.Pose(2).Position
            };
            w.Manager.SetComponentData(w.Units[2], gun);
            w.Manager.SetComponentData(w.Units[2], new LandOrder { HasGoal = true });
            StreamingEconomyTests.Assign(w, 3, 1);
            Transfer(w, 1, 2);
            Transfer(w, 1, 3);
            Hit(w, 2, 1);
            w.Step();
            Assert.That(Read<WorkAssignment>(w, 3).OrderId, Is.Zero);
            Assert.That(Read<LandOrder>(w, 2).HasGoal, Is.False);
            w.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Repair, TargetId = Id(w, 4) });
            StreamingEconomyTests.Assign(w, 3, 1);
            w.StepEconomy();
            Assert.That(Read<Health>(w, 4).Current, Is.EqualTo(100));
            StreamingEconomyTests.AddOrder(w, 2, WorkKind.Construction, 109, new float2(122, 18));
            StreamingEconomyTests.Assign(w, 3, 2);
            w.StepEconomy();
            Assert.That(w.Orders[1].SiteId, Is.Zero);
            w.Manager.SetComponentData(w.Units[3], new WorkAssignment { WreckId = Id(w, 5) });
            w.StepEconomy();
            Assert.That(Read<Wreckage>(w, 5).MassValue, Is.EqualTo(60));
            Assert.That(Read<WeaponState>(w, 2), Is.EqualTo(gun));
            Assert.That(Read<Health>(w, 2).Current, Is.EqualTo(800));
            Assert.That(Read<TeamIntel>(w, 2), Is.EqualTo(default(TeamIntel)));
            Assert.That(Read<TeamIntel>(w, 6).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(Read<TeamIntel>(w, 7).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(Read<WeaponState>(w, 7).TargetId, Is.Zero);
            Assert.That(w.State.Tick, Is.GreaterThan(gun.NextFireTick));
            var landing = w.Pose(2);
            landing.Position = new float2(46, 14);
            Transfer(w, 1, 2, AtlasHandoverKind.Disembark, landing);
            w.Step();
            var released = Read<WeaponState>(w, 2);
            Assert.That(released.StillTicks, Is.EqualTo(19));
            Assert.That(released.NextFireTick, Is.EqualTo(3));
            Assert.That(released.ShotCount, Is.EqualTo(2));
            Assert.That(released.TargetId, Is.Zero);
        }

        [Test]
        public void FogOfWarMasksContainerManifestSiloAmmoAndSubmarineRefitFromEnemies()
        {
            using var w = Scenario(175, 129, 111, 143, 105, 162, 163, 120);
            Transfer(w, 1, 2);
            Transfer(w, 3, 4);
            w.Step();
            var manager = w.Manager;
            var observer = new StrategicIntelTests.PlanOverride(Faction.Atlas);
            w.Ai.Registry.Register(observer);
            w.EnableAi(7, 4);
            // 刻意给在舱单位也写入错误的目视信号，检查观察查询仍会排除它们。
            for (int i = 1; i <= 7; i++)
                manager.SetComponentData(w.Units[i], new TeamIntel
                {
                    Team1 = new IntelEcho { Mask = IntelMask.Optical, Position = w.Pose(i).Position }
                });
            var ids = new List<uint>();
            foreach (int host in new[] { 1, 3 })
            {
                Assert.That(AtlasIntelBoundary.TryInspectContainer(manager, w.Units[host], 0, out int cap, out int used, ids));
                Assert.That(cap, Is.EqualTo(host == 1 ? 4 : 8));
                Assert.That(used, Is.EqualTo(1));
                CollectionAssert.AreEqual(new[] { Id(w, host + 1) }, ids);
                Assert.That(AtlasIntelBoundary.TryInspectContainer(manager, w.Units[host], 1, out cap, out used, ids), Is.False);
                Assert.That(cap, Is.Zero);
                Assert.That(used, Is.Zero);
                Assert.That(ids, Is.Empty);
            }
            var state = w.State;
            state.Tick = 15;
            manager.SetComponentData(w.Match, state);
            w.Ai.Update();
            var visible = observer.Observation.Contacts.ToArray();
            Assert.That(visible.Length, Is.EqualTo(5));
            foreach (int i in new[] { 5, 6 })
            {
                var silo = new AtlasMissileSiloState
                {
                    LoadedMissiles = (byte)(i == 5 ? 1 : 0), ProducingMissile = i == 6,
                    ProductionProgress = i == 6 ? .5f : 0, HasPendingTarget = true, PendingTarget = new float2(90, 12)
                };
                manager.SetComponentData(w.Units[i], silo);
                Assert.That(AtlasIntelBoundary.TryInspectMissileSilo(manager, w.Units[i], 0, out var info));
                Assert.That(info, Is.EqualTo(silo));
                Assert.That(AtlasIntelBoundary.TryInspectMissileSilo(manager, w.Units[i], 1, out info), Is.False);
                Assert.That(info, Is.EqualTo(default(AtlasMissileSiloState)));
            }
            var sub = new AtlasSubmarineStrategicState { RefitUnlocked = true, Refitting = true, RefitProgress = .75f };
            manager.SetComponentData(w.Units[7], sub);
            Assert.That(AtlasIntelBoundary.TryInspectSubmarineStrategic(manager, w.Units[7], 0, out var strategic));
            Assert.That(strategic, Is.EqualTo(sub));
            Assert.That(AtlasIntelBoundary.TryInspectSubmarineStrategic(manager, w.Units[7], 1, out strategic), Is.False);
            Assert.That(strategic, Is.EqualTo(default(AtlasSubmarineStrategicState)));
            state.Tick = 30;
            manager.SetComponentData(w.Match, state);
            w.Ai.Update();
            CollectionAssert.AreEqual(visible, observer.Observation.Contacts);
        }

        [Test]
        public void GroundedTransportOnDryLandRepairsAtHalfCostAndTakeoffStopsRepair()
        {
            using var w = Scenario(175, 139, 169, 111, 138);
            w.Place(w.Units[1], 38, 18);
            w.Place(w.Units[2], 42, 18);
            w.Place(w.Units[4], 46, 18);
            w.Manager.SetComponentData(w.Units[1], new Health { Current = 2400 });
            w.Manager.SetComponentData(w.Units[3], new Health { Current = 100 });
            w.Manager.SetComponentData(w.Units[4], new Health { Current = 100 });
            Transfer(w, 1, 3);
            w.Step();
            void Repair(uint order, int target)
            {
                w.Orders.Add(new WorkOrder { Id = order, Kind = WorkKind.Repair, TargetId = Id(w, target) });
                StreamingEconomyTests.Assign(w, 2, order);
                w.StepEconomy();
            }
            var landed = new AtlasTransportLandingState { LandedOnDryLand = true, Stopped = true };
            w.Manager.SetComponentData(w.Units[1], landed);
            Repair(1, 1);
            w.StepEconomy(2);
            // 三刻恰好完成一份工作量，按半价收取 3240 / 3600 和 10800 / 3600。
            float repaired = Read<Health>(w, 1).Current;
            Assert.That(repaired, Is.EqualTo(2400 + 4800d / 1800).Within(.001));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(.9).Within(.0001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(3).Within(.0001));
            Assert.That(Read<Health>(w, 3).Current, Is.EqualTo(100));
            w.Manager.SetComponentData(w.Units[1], new AtlasTransportLandingState { Stopped = true });
            w.StepEconomy();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(Read<Health>(w, 1).Current, Is.EqualTo(repaired));
            Repair(2, 1);
            Repair(3, 4);
            Repair(4, 3);
            w.Place(w.Units[1], 38, 54);
            w.Place(w.Units[2], 42, 54);
            w.Manager.SetComponentData(w.Units[1], landed);
            Repair(5, 1);
            for (int i = 1; i < 5; i++)
            {
                Assert.That(w.Orders[i].Status, Is.EqualTo(WorkStatus.Canceled));
                Assert.That(w.Orders[i].InvestedMass, Is.Zero);
                Assert.That(w.Orders[i].InvestedEnergy, Is.Zero);
            }
        }
    }
}
