using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasColossusMobileFactoryTests
    {
        // 海岸沿 z = 32 展开。两席只执行显式移动命令，保留正常索敌和射击。
        static CombatTestWorld Coast(params ushort[] extra)
        {
            var roster = new ushort[extra.Length + 4];
            roster[0] = 175;
            roster[1] = 122;
            roster[2] = 172;
            roster[3] = 173;
            extra.CopyTo(roster, 4);
            var owner = CombatTestWorld.Funded(0, 3, 4, roster);
            owner.StartingMass = 510;
            owner.StartingEnergy = 1920;
            var cells = new MapCell[32 * 32];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / 32 >= 8 || i % 32 < 13 ? ElevationTier.Plains :
                    i % 32 < 18 ? ElevationTier.Shallows : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(32), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
            var w = new CombatTestWorld(map, new MatchSetup
                { Seats = new[] { owner, CombatTestWorld.Funded(4, 28, 28, 175) } });
            var controlled = w.Manager.AddBuffer<AiControlledSeat>(w.Match);
            controlled.Add(new AiControlledSeat { SeatIndex = 0 });
            controlled.Add(new AiControlledSeat { SeatIndex = 4 });
            w.Manager.AddBuffer<FactoryRetoolReceipt>(w.Match);
            w.Manager.AddBuffer<ProductionDelivery>(w.Match);
            w.Place(w.Units[1], 62, 54);
            return w;
        }

        static AtlasColossusBayState Bay(CombatTestWorld w) =>
            w.Manager.GetComponentData<AtlasColossusBayState>(w.Units[1]);

        static void Assign(CombatTestWorld w, int index, uint id) =>
            w.Manager.SetComponentData(w.Units[index], new WorkAssignment { OrderId = id });

        static void Queue(CombatTestWorld w, uint id, ushort product, float paid = 0, bool paused = false)
        {
            Assert.That(w.Catalog.TryGetById(product, out var def));
            w.Orders.Add(new WorkOrder
            {
                Id = id, Kind = WorkKind.Production, ProducerId = 2, UnitId = product,
                Status = paused ? WorkStatus.Paused : WorkStatus.Active,
                Progress = paid, CompletedWork = def.Combat.BuildTime * paid,
                InvestedMass = def.Combat.MassCost * paid, InvestedEnergy = def.Combat.EnergyCost * paid
            });
            if (paid > 0) Assign(w, 1, id);
        }

        static FactoryRetoolRejection Request(CombatTestWorld w, ushort product, uint id = 2,
            FactoryModuleKind module = FactoryModuleKind.None, TechTier upgrade = default)
        {
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetUnitId = product, TargetModule = module, NewOrderId = id,
                UpgradeBaseTier = upgrade
            });
            w.StepEconomy();
            return w.Manager.GetBuffer<FactoryRetoolReceipt>(w.Match)[0].Rejection;
        }

        static void Drive(CombatTestWorld w, int z) =>
            w.Manager.SetComponentData(w.Units[1], new LandOrder { HasGoal = true, GoalCell = new int2(15, z) });

        [Test]
        public void ColossusProducesSevenLandProductsWhileMovingFiringWithAssistAndRejectsIllegalOrders()
        {
            using var w = Coast(109, 169, 169, 168, 106);
            var manager = w.Manager;
            var host = w.Units[1];
            w.Place(w.Units[4], 68, 54);
            uint id = 0;
            foreach (ushort product in new ushort[] { 111, 113, 123, 124, 102, 115, 116 })
            {
                Queue(w, ++id, product);
                w.StepEconomy();
                int index = (int)id - 1;
                Assert.That(w.Orders[index].CompletedWork, Is.EqualTo(20d / 30).Within(1e-6));
                Assert.That(Bay(w).Assembling);
                if (product is 111 or 113)
                {
                    int ticks = product == 111 ? 30 : 15;
                    w.StepEconomy(ticks - 2);
                    Assert.That(w.Orders[index].DeliveredSimId, Is.Zero);
                }
                else
                {
                    // 跳过已在轻型坦克与侦察车上验证过的逐刻扣费。
                    Assert.That(w.Catalog.TryGetById(product, out var def));
                    ref var paid = ref w.Orders.ElementAt(index);
                    paid.Progress = 1;
                    paid.CompletedWork = def.Combat.BuildTime;
                    paid.InvestedMass = def.Combat.MassCost;
                    paid.InvestedEnergy = def.Combat.EnergyCost;
                }
                w.StepEconomy();
                Assert.That(w.Orders[index].Status, Is.EqualTo(WorkStatus.Complete));
                Entity unit = w.Find(w.Orders[index].DeliveredSimId);
                Assert.That(manager.GetComponentData<UnitIdentity>(unit).UnitId, Is.EqualTo(product));
                w.Place(unit, 10 + id * 4, 82);
                w.Step();
            }

            Queue(w, ++id, 102);
            foreach (ushort product in new ushort[] { 106, 168, 169, 118, 125, 126, 127, 105, 114, 120, 109, 122 })
                Queue(w, ++id, product);
            w.Orders.Add(new WorkOrder { Id = 30, ProducerId = 2, Kind = WorkKind.FactoryUpgrade, UnitId = 122 });
            for (int i = 5; i <= 7; i++) Assign(w, i, 8);
            w.Place(w.Units[5], 54, 54);
            w.Place(w.Units[6], 56, 57);
            w.Place(w.Units[7], 56, 51);
            w.Place(w.Units[8], 62, 60);
            Assign(w, 8, 31);
            w.Orders.Add(new WorkOrder { Id = 31, TargetId = 2, Kind = WorkKind.Repair });
            manager.SetComponentData(host, new Health { Current = 100000 });
            w.Place(w.Units[9], 62, 82);
            Drive(w, 16);
            w.StepEconomy();
            Assert.That(w.Pose(1).Position.y, Is.GreaterThan(54));
            Assert.That(manager.GetComponentData<WeaponState>(host).ShotCount, Is.Positive);
            Assert.That(manager.GetComponentData<Health>(host).Current, Is.GreaterThan(100000));
            Assert.That(w.Orders[7].CompletedWork, Is.EqualTo(40d / 30).Within(1e-6));
            for (int i = 8; i < w.Orders.Length - 1; i++)
                Assert.That(w.Orders[i].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(AtlasIntelBoundary.TryInspectColossusLine(manager, w.Match, host, 0, out var own));
            Assert.That(own.Id, Is.EqualTo(8));
            Assert.That(AtlasIntelBoundary.TryInspectColossusLine(manager, w.Match, host, 1, out var hidden), Is.False);
            Assert.That(hidden, Is.EqualTo(default(WorkOrder)));
            Assert.That(Request(w, 0, 32, upgrade: TechTier.T2), Is.EqualTo(FactoryRetoolRejection.InvalidUpgrade));
            Assert.That(Request(w, 0, 32, FactoryModuleKind.Air), Is.EqualTo(FactoryRetoolRejection.ModuleMismatch));
            Assert.That(w.Orders[7].Status, Is.EqualTo(WorkStatus.Active));

            using var siteWorld = Coast(169);
            siteWorld.Place(siteWorld.Units[4], 36, 54);
            Assign(siteWorld, 4, 1);
            siteWorld.Orders.Add(new WorkOrder
                { Id = 1, Kind = WorkKind.Construction, UnitId = 122, Position = new float2(42, 54) });
            siteWorld.StepEconomy();
            uint site = siteWorld.Orders[0].SiteId;
            Assert.That(site, Is.Positive);
            siteWorld.Orders.Add(new WorkOrder { Id = 2, Kind = WorkKind.Production, ProducerId = site, UnitId = 111 });
            siteWorld.StepEconomy();
            Assert.That(siteWorld.Orders[1].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(siteWorld.Manager.HasComponent<AtlasColossusBayState>(siteWorld.Find(site)), Is.False);
        }

        [Test]
        public void ColossusRetoolsInVehicleWithWorkCapAndRejectsFullPaidOrWadingRetool()
        {
            using (var capped = Coast())
            {
                Queue(capped, 1, 111, .5f, true);
                Assert.That(Request(capped, 102), Is.EqualTo(FactoryRetoolRejection.None));
                var retained = capped.Orders[1];
                Assert.That(retained.CompletedWork, Is.EqualTo(10));
                Assert.That(retained.Progress, Is.EqualTo(10f / 180).Within(1e-6));
                Assert.That(retained.InvestedMass, Is.EqualTo(600f / 18).Within(.001));
                Assert.That(retained.InvestedEnergy, Is.EqualTo(120).Within(.001));
            }
            using var w = Coast(113);
            Queue(w, 1, 102, .5f, true);
            var original = w.Orders[0];
            Assert.That(Request(w, 125), Is.EqualTo(FactoryRetoolRejection.InvalidProduct));
            Assert.That(Request(w, 111, 1), Is.EqualTo(FactoryRetoolRejection.DuplicateOrder));
            Assert.That(w.Orders[0], Is.EqualTo(original));
            w.Place(w.Units[1], 62, 33);
            Assert.That(Request(w, 111), Is.EqualTo(FactoryRetoolRejection.InvalidPlacement));
            w.Place(w.Units[1], 62, 22);
            Assert.That(Request(w, 111), Is.EqualTo(FactoryRetoolRejection.FactoryUnavailable));
            original.ExitBlocked = true;
            Assert.That(w.Orders[0], Is.EqualTo(original));
            w.Place(w.Units[1], 62, 54);
            Assert.That(Request(w, 116, module: FactoryModuleKind.Land), Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            var next = w.Orders[1];
            Assert.That(next.Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(next.CompletedWork, Is.EqualTo(90));
            Assert.That(next.Progress, Is.EqualTo(2f / 3).Within(1e-6));
            Assert.That(next.InvestedMass, Is.EqualTo(300));
            Assert.That(next.InvestedEnergy, Is.EqualTo(1080));
            w.Place(w.Units[4], 62, 49);
            Assert.That(Request(w, 111, 3), Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(w.Orders[2].Progress, Is.EqualTo(1));
            Assert.That(w.Orders[2].PaidTick, Is.EqualTo(w.State.Tick));
            Assert.That(w.Economy[0].TotalMassRetoolLoss, Is.EqualTo(180));
            Assert.That(w.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(680));
            w.Orders.ElementAt(2).Status = WorkStatus.Active;
            Assert.That(Request(w, 113, 4), Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            Assert.That(w.Orders[2].ExitBlocked);
        }

        [Test]
        public void ColossusHoldsFullPaidOrderWhenBlockedAndDeliversOnceWhenCleared()
        {
            using var w = Coast(113, 109);
            w.Place(w.Units[4], 62, 49);
            Queue(w, 1, 111);
            Queue(w, 2, 113);
            w.StepEconomy(30);
            Assert.That(w.Orders[0].Progress, Is.EqualTo(1));
            Assert.That(w.Orders[0].ExitBlocked);
            Assert.That(Bay(w).Assembling, Is.False);
            uint paid = w.State.Tick;
            w.Place(w.Units[4], 42, 42);
            w.Place(w.Units[5], 62, 49);
            w.StepEconomy(3);
            Assert.That(w.Orders[0].PaidTick, Is.EqualTo(paid));
            Assert.That(w.Orders[0].DeliveredSimId, Is.Zero);
            Assert.That(w.Orders[1].CompletedWork, Is.Zero);
            Assert.That(w.Economy[0].MassSpent, Is.Zero);
            Assert.That(w.Economy[0].EnergySpent, Is.Zero);
            Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[0].Land.Built, Is.Zero);
            w.Place(w.Units[5], 42, 54);
            w.StepEconomy();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].ExitBlocked, Is.False);
            Assert.That(w.Manager.GetBuffer<ProductionDelivery>(w.Match).Length, Is.EqualTo(1));
            Assert.That(Bay(w).LastLaunchTick, Is.EqualTo(w.State.Tick));
            Assert.That(Bay(w).BayOccupied);
            w.StepEconomy();
            Assert.That(w.Manager.GetBuffer<ProductionDelivery>(w.Match).Length, Is.Zero);
            Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[0].Land.Built, Is.EqualTo(1));
            Assert.That(w.Orders[1].CompletedWork, Is.Positive);
        }

        [Test]
        public void ColossusEgressGrantsSingleSourceExemptionDetachesOnAdvanceWaitsBeforeWadingAndSurvivesHostDeath()
        {
            using (var w = Coast(113, 109))
            {
                Queue(w, 1, 111, 1);
                w.StepEconomy();
                var recruit = w.Find(w.Orders[0].DeliveredSimId);
                var manager = w.Manager;
                var leaving = manager.GetComponentData<FactoryEgress>(recruit);
                Assert.That(leaving.ProducerId, Is.EqualTo(2));
                Assert.That(manager.GetComponentData<UnitPose>(recruit).Position.y, Is.LessThan(50.3f));
                w.Place(w.Units[4], 62, 49.1f);
                w.Place(w.Units[6], 62, 38);
                // 从车尾外侧命中新兵露出的部分，避免炮弹先撞到来源巨像。
                manager.GetBuffer<Projectile>(w.Match).Add(new Projectile
                {
                    SourceId = 7, SourceSeat = 4, Team = 1, ShotId = 100, LaunchTick = w.State.Tick + 1,
                    Origin = new float3(62, 4.6f, 49.8f), TargetDomains = CombatDomainMask.All, Lifetime = 1, Damage = 10
                });
                w.Step(2);
                Assert.That(manager.GetComponentData<Health>(recruit).Current, Is.EqualTo(270));
                Assert.That(manager.GetComponentData<WeaponState>(recruit).ShotCount, Is.Zero);
                Assert.That(manager.GetComponentData<UnitPose>(recruit).Position.y, Is.GreaterThanOrEqualTo(50.1f));
                w.Place(w.Units[6], 114, 114);
                w.Place(w.Units[4], 42, 54);
                w.Place(w.Units[5], 62, 48.8f);
                w.Step(2);
                Assert.That(manager.HasComponent<FactoryEgress>(recruit));
                Assert.That(manager.GetComponentData<UnitPose>(recruit).Position.y, Is.GreaterThan(50));
                Drive(w, 16);
                w.Step(16);
                Assert.That(w.Pose(1).Position.y, Is.GreaterThan(54.6f));
                Assert.That(manager.HasComponent<FactoryEgress>(recruit), Is.False);
                Assert.That(Bay(w).BayOccupied, Is.False);
            }

            // 单格宽度足以容纳整个底盘，坡道上 z = 54 恰为水线。
            var cells = new MapCell[12 * 12];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = i / 12 == 3 ? new MapCell(ElevationTier.Shallows, RampDirection.PositiveZ)
                    : new MapCell(i / 12 < 3 ? ElevationTier.Shallows : ElevationTier.Plains);
            var ramp = new MapBlueprint(new int2(12), 14, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
            using (var w = new CombatTestWorld(ramp, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 1, 8, 175, 122), CombatTestWorld.Funded(4, 10, 9, 175)
            } }))
            {
                Entity host = w.Units[1];
                w.Place(host, 77, 54.02f);
                var pose = w.Pose(1);
                pose.HeadingRadians = math.PI;
                w.Manager.SetComponentData(host, pose);
                w.Manager.SetComponentData(host, new LandOrder
                {
                    HasGoal = true, GoalCell = new int2(5, 3), HasDestination = true, Destination = new float2(77, 49)
                });
                Queue(w, 1, 111, 1);
                w.StepEconomy();
                Assert.That(Bay(w).BayOccupied);
                Assert.That(w.Pose(1).Position, Is.EqualTo(pose.Position));
                w.Step(8);
                Assert.That(Bay(w).BayOccupied, Is.False);
                Assert.That(w.Pose(1).Position.y, Is.LessThan(54));
            }

            using (var w = Coast())
            {
                Queue(w, 1, 111, 1);
                w.StepEconomy();
                Entity recruit = w.Find(w.Orders[0].DeliveredSimId);
                Queue(w, 2, 111, 1);
                Queue(w, 3, 102);
                w.StepEconomy();
                Assert.That(w.Orders[1].ExitBlocked);
                w.Kill(1);
                w.Step();
                Assert.That(w.Manager.HasComponent<FactoryEgress>(recruit), Is.False);
                Assert.That(w.Manager.GetComponentData<Health>(recruit).Current, Is.Positive);
                Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Canceled));
                Assert.That(w.Orders[2].Status, Is.EqualTo(WorkStatus.Canceled));
                Assert.That(w.Manager.HasComponent<AtlasColossusBayState>(w.Units[1]), Is.False);
                Assert.That(w.Manager.GetComponentData<Wreckage>(w.Units[1]).MassValue, Is.EqualTo(9000));
            }
        }

        [Test]
        public void ColossusFreezesProductionInWaterHoldsWhileTailWetAndResumesAfterLanding()
        {
            foreach (bool full in new[] { false, true })
            {
                using var w = Coast(169);
                var host = w.Units[1];
                Queue(w, 1, 102, full ? 1 : .5f);
                Queue(w, 2, 113, paused: true);
                w.Orders.ElementAt(0).ExitBlocked = full;
                Assign(w, 4, 1);
                var frozen = w.Orders[0];
                var queued = w.Orders[1];
                foreach (float x in new[] { 62f, 82f })
                {
                    w.Place(host, x, 22);
                    w.Place(w.Units[4], x + 6, 22);
                    w.StepEconomy(3);
                    Assert.That(w.Orders[0], Is.EqualTo(frozen));
                    Assert.That(w.Orders[1], Is.EqualTo(queued));
                    Assert.That(w.Economy[0].MassSpent, Is.Zero);
                    Assert.That(w.Economy[0].EnergySpent, Is.Zero);
                    Assert.That(Bay(w).Assembling, Is.False);
                }
                w.Place(host, 62, 33);
                w.StepEconomy();
                Assert.That(w.Orders[0].ExitBlocked);
                Assert.That(w.Orders[0].CompletedWork, Is.EqualTo(full ? 180 : 90));
                Assert.That(w.Orders[0].DeliveredSimId, Is.Zero);
                Assert.That(w.Economy[0].MassSpent, Is.Zero);
                Assert.That(w.Economy[0].EnergySpent, Is.Zero);

                w.Place(host, 62, 54);
                if (full)
                {
                    ref var seat = ref w.Economy.ElementAt(0);
                    seat.MassStored = seat.EnergyStored = 0;
                }
                int ticks = full ? 1 : 135;
                double mass = 0, energy = 0;
                for (int i = 0; i < ticks; i++)
                {
                    Assert.That(w.Orders[0].DeliveredSimId, Is.Zero);
                    w.StepEconomy();
                    mass += w.Economy[0].MassSpent;
                    energy += w.Economy[0].EnergySpent;
                }
                Assert.That(mass, Is.EqualTo(full ? 0 : 300).Within(.001));
                Assert.That(energy, Is.EqualTo(full ? 0 : 1080).Within(.001));
                Assert.That(w.Orders[0].CompletedWork, Is.EqualTo(180));
                Assert.That(w.Orders[0].DeliveredTick, Is.EqualTo(w.State.Tick));
                Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
                w.StepEconomy();
                Assert.That(w.Orders[1], Is.EqualTo(queued));
                Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[0].Land.Built, Is.EqualTo(1));
            }
        }
    }
}
