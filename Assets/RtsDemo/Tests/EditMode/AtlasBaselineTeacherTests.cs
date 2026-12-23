using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public sealed class AtlasBaselineTeacherTests
    {
        static uint SimIdOf(CombatTestWorld w, int index) =>
            w.Manager.GetComponentData<SimId>(w.Units[index]).Value;

        static MapBlueprint CoastMap()
        {
            var cells = new MapCell[32 * 32];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / 32 >= 8 || i % 32 < 13 ? ElevationTier.Plains :
                    i % 32 < 18 ? ElevationTier.Shallows : ElevationTier.Seabed);
            return new MapBlueprint(new int2(32, 32), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>());
        }

        static CombatTestWorld CreateColossusWorld(float colossusX, float colossusZ)
        {
            var seat0 = CombatTestWorld.Funded(0, 3, 12, 175, 122, 170, 170, 106);
            seat0.StartingMass = 1200;
            seat0.StartingEnergy = 4000;
            var w = new CombatTestWorld(CoastMap(), new MatchSetup
            {
                Seats = new[] { seat0, CombatTestWorld.Funded(4, 28, 28, 175) }
            }, unit =>
            {
                if (unit.UnitId == 175)
                {
                    unit.Economy.MassStorage = 1200;
                    unit.Economy.EnergyStorage = 4000;
                }
            });
            w.Place(w.Units[0], 14, 54);
            w.Place(w.Units[1], colossusX, colossusZ);
            w.Place(w.Units[2], 14, 66);
            w.Place(w.Units[3], 22, 66);
            w.Place(w.Units[4], 22, 54);
            w.Place(w.Units[5], 114, 114);
            return w;
        }

        [Test]
        public void ColossusMobileFactoryDemonstratesSingleLandProductionAndSkipsWading()
        {
            using (var dryWorld = CreateColossusWorld(62, 54))
            {
                uint colossusId = SimIdOf(dryWorld, 1);
                dryWorld.EnableAi(7, 0);
                dryWorld.StepAiFull();

                var initialOrders = dryWorld.Orders.AsNativeArray().ToArray()
                    .Where(o => o.SeatIndex == 0 && o.ProducerId == colossusId && o.Kind == WorkKind.Production)
                    .ToArray();
                Assert.That(initialOrders.Length, Is.EqualTo(1));
                Assert.That(AtlasColossusFactory.CanProduce(initialOrders[0].UnitId), Is.True);
                Assert.That(initialOrders[0].Progress, Is.GreaterThan(0f));
                Assert.That(dryWorld.Manager.GetComponentData<AtlasColossusBayState>(dryWorld.Units[1]).Assembling, Is.True);

                float firstProgress = initialOrders[0].Progress;
                for (int i = 0; i < 15; i++) dryWorld.StepAiFull();

                var activeOrders = dryWorld.Orders.AsNativeArray().ToArray()
                    .Where(o => o.SeatIndex == 0 && o.ProducerId == colossusId &&
                        o.Kind == WorkKind.Production && o.Status <= WorkStatus.Paused)
                    .ToArray();
                Assert.That(activeOrders.Length, Is.EqualTo(1));
                Assert.That(activeOrders[0].Progress, Is.GreaterThan(firstProgress));
            }

            using (var wadingWorld = CreateColossusWorld(62, 14))
            {
                uint colossusId = SimIdOf(wadingWorld, 1);
                Assert.That(AtlasColossusFactory.IsWading(ref wadingWorld.Map,
                    wadingWorld.Catalog.GetByIndex(
                        wadingWorld.Manager.GetComponentData<UnitIdentity>(wadingWorld.Units[1]).CatalogIndex),
                    wadingWorld.Pose(1)), Is.True);

                wadingWorld.EnableAi(7, 0);
                for (int i = 0; i < 16; i++) wadingWorld.StepAiFull();

                var wadingOrders = wadingWorld.Orders.AsNativeArray().ToArray()
                    .Where(o => o.SeatIndex == 0 && o.ProducerId == colossusId && o.Kind == WorkKind.Production)
                    .ToArray();
                Assert.That(wadingOrders.Length, Is.Zero);
            }
        }

        [Test]
        public void AirTransportDemonstratesCrossWaterLoadAndUnloadUsingTeamIntel()
        {
            var seat0 = CombatTestWorld.Funded(0, 4, 8, 175, 129, 111, 130);
            var seat4 = CombatTestWorld.Funded(4, 26, 8, 175);
            using var w = new CombatTestWorld(new[] { seat0, seat4 }, 32, 16,
                (x, _) => new MapCell(x is >= 12 and < 20 ? ElevationTier.Seabed : ElevationTier.Plains));

            w.Place(w.Units[0], 18, 32);
            w.Place(w.Units[1], 34, 32);
            w.Place(w.Units[2], 36, 32);
            w.Place(w.Units[3], 98, 32);
            w.Place(w.Units[4], 106, 32);

            // 先结算 1 刻视野，确保敌方核心通过合法侦察进入本队光学情报。
            w.StepFull();
            Assert.That(w.Manager.GetComponentData<TeamIntel>(w.Units[4]).Team0.Mask & IntelMask.Optical,
                Is.Not.EqualTo(IntelMask.None));

            w.EnableAi(11, 0);

            bool sawLoad = false;
            bool boarded = false;
            bool sawUnloadAcrossWater = false;
            bool landedOnEastIsland = false;

            for (int tick = 0; tick < 450 && !landedOnEastIsland; tick++)
            {
                w.StepAiFull();
                var transportState = w.Manager.GetComponentData<AtlasTransportState>(w.Units[1]);
                bool embarked = w.Manager.HasComponent<EmbarkedState>(w.Units[2]);
                if (transportState.Mode == AtlasTransportMode.Load) sawLoad = true;
                if (embarked) boarded = true;
                if (transportState.Mode == AtlasTransportMode.Unload && transportState.TargetPosition.x >= 80f)
                    sawUnloadAcrossWater = true;
                if (boarded && !embarked && w.Pose(2).Position.x >= 80f)
                    landedOnEastIsland = true;
            }

            Assert.That(sawLoad, Is.True, "Transport should issue Load for land unit blocked by water.");
            Assert.That(boarded, Is.True, "Land unit should embark onto transport.");
            Assert.That(sawUnloadAcrossWater, Is.True, "Transport should issue cross-water Unload on dry land.");
            Assert.That(landedOnEastIsland, Is.True, "Land unit should disembark on the enemy-side dry island.");
        }

        [Test]
        public void AircraftCarrierDemonstratesDamagedAircraftReturnDockAndExcludesTransports()
        {
            var seat0 = CombatTestWorld.Funded(0, 2, 10, 175, 143, 131, 131, 129);
            seat0.StartingMass = 2000;
            seat0.StartingEnergy = 6000;
            var seat4 = CombatTestWorld.Funded(4, 28, 10, 175);
            using var w = new CombatTestWorld(new[] { seat0, seat4 }, 32, 20,
                (x, _) => new MapCell(x is >= 6 and < 26 ? ElevationTier.Seabed : ElevationTier.Plains),
                unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = 2000;
                        unit.Economy.EnergyStorage = 6000;
                    }
                });

            w.Place(w.Units[0], 10, 40);
            w.Place(w.Units[1], 60, 40);
            w.Place(w.Units[2], 60, 34); // 受损战斗机，位于航母舰尾航道
            w.Place(w.Units[3], 54, 40); // 满血战斗机，距航母同等距离
            w.Place(w.Units[4], 64, 40); // 受损运输机，距航母更近但必须被排除
            w.Place(w.Units[5], 114, 40);

            w.Manager.SetComponentData(w.Units[2], new Health { Current = 200f });
            w.Manager.SetComponentData(w.Units[4], new Health { Current = 50f });

            uint damagedFighterId = SimIdOf(w, 2);
            uint fullFighterId = SimIdOf(w, 3);
            uint damagedTransportId = SimIdOf(w, 4);

            w.EnableAi(13, 0);
            w.StepAiFull();

            var carrierState = w.Manager.GetComponentData<AtlasCarrierState>(w.Units[1]);
            var queue = w.Manager.GetBuffer<AtlasCarrierQueueEntry>(w.Units[1], true);
            bool damagedRequested = carrierState.ActiveAircraftSimId == damagedFighterId ||
                queue.AsNativeArray().ToArray().Any(q => q.AircraftSimId == damagedFighterId);
            Assert.That(damagedRequested, Is.True, "Carrier should accept RequestDock for damaged fighter.");
            Assert.That(queue.AsNativeArray().ToArray().Any(q => q.AircraftSimId == fullFighterId), Is.False);
            Assert.That(queue.AsNativeArray().ToArray().Any(q => q.AircraftSimId == damagedTransportId), Is.False);

            // 跨越下一次 AI 决策刻，确认不会重复刷单且受损战机顺利着舰进入维修。
            bool docked = false;
            for (int tick = 0; tick < 75; tick++)
            {
                w.StepAiFull();
                var currentQueue = w.Manager.GetBuffer<AtlasCarrierQueueEntry>(w.Units[1], true);
                Assert.That(currentQueue.Length, Is.LessThanOrEqualTo(1));
                Assert.That(currentQueue.AsNativeArray().ToArray().Any(q =>
                    q.AircraftSimId == fullFighterId || q.AircraftSimId == damagedTransportId), Is.False);
                if (w.Manager.HasComponent<EmbarkedState>(w.Units[2]))
                {
                    docked = true;
                    break;
                }
            }

            Assert.That(docked, Is.True, "Damaged fighter should complete carrier landing and embark.");
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[3]), Is.False);
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[4]), Is.False);
        }

        [Test]
        public void StrategicSiloDemonstratesSingleSlotProductionKnownTargetLaunchAndAntiMissileDefense()
        {
            var deposits = new[] { new int2(4, 3), new int2(7, 3), new int2(10, 3) };
            var seat0 = CombatTestWorld.Funded(0, 5, 8,
                175, 162, 108, 108, 108, 171, 171, 107, 107, 107, 168, 106, 106, 106, 130);
            seat0.StartingMass = 4000;
            seat0.StartingEnergy = 12000;
            var seat4 = CombatTestWorld.Funded(4, 36, 8, 175, 162);

            using var w = new CombatTestWorld(new[] { seat0, seat4 }, 48, 24,
                deposits: deposits, configure: unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = 4000;
                        unit.Economy.EnergyStorage = 12000;
                    }
                });

            w.Place(w.Units[0], 22, 34);  // Core 175
            w.Place(w.Units[1], 48, 36);  // Tactical Missile Silo 162
            w.Place(w.Units[2], 22, 54);  // Factory 108
            w.Place(w.Units[3], 38, 54);  // Factory 108
            w.Place(w.Units[4], 54, 54);  // Factory 108
            w.Place(w.Units[5], 8, 32);   // T3 Generator 171 (2x2)
            w.Place(w.Units[6], 8, 44);   // T3 Generator 171 (2x2)
            w.Place(w.Units[7], 18, 14);  // Extractor 107 on (4,3)
            w.Place(w.Units[8], 30, 14);  // Extractor 107 on (7,3)
            w.Place(w.Units[9], 42, 14);  // Extractor 107 on (10,3)
            w.Place(w.Units[10], 32, 34); // T2 Engineer 168 near Core
            w.Place(w.Units[11], 22, 66); // Engineer 106
            w.Place(w.Units[12], 38, 66); // Engineer 106
            w.Place(w.Units[13], 54, 66); // Engineer 106
            w.Place(w.Units[14], 10, 82); // Scout Plane 130 far from enemy
            w.Place(w.Units[15], 142, 34); // Enemy Core 175 (distance ~94m <= 120m)
            w.Place(w.Units[16], 156, 36); // Enemy Silo 162

            // 先跑 1 刻经济刷新发电与采矿统计。
            w.StepFull();
            Assert.That(w.Economy[0].ActiveExtractors, Is.EqualTo(3));
            Assert.That(w.Manager.GetComponentData<TeamIntel>(w.Units[15]).Team0.Mask, Is.EqualTo(IntelMask.None));

            w.EnableAi(19, 0);
            for (int i = 0; i < 16; i++) w.StepAiFull();

            var silo = w.Manager.GetComponentData<AtlasMissileSiloState>(w.Units[1]);
            Assert.That(silo.ProducingMissile, Is.True, "Silo should begin single-slot missile production.");
            Assert.That(silo.ProductionProgress, Is.GreaterThan(0f));

            // 模拟备弹就绪但敌方仍在战争迷雾内：绝不发射。
            silo.ProducingMissile = false;
            silo.LoadedMissiles = 1;
            w.Manager.SetComponentData(w.Units[1], silo);
            for (int i = 0; i < 16; i++) w.StepAiFull();

            Assert.That(w.Manager.GetComponentData<TeamIntel>(w.Units[15]).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(w.Manager.GetComponentData<AtlasMissileSiloState>(w.Units[1]).LoadedMissiles, Is.EqualTo(1));
            Assert.That(w.Manager.GetBuffer<Projectile>(w.Match).Length, Is.Zero);

            // 将己方侦察机移至敌方上空取得合法光学情报：触发已知目标单发 + 工程兵补建反导（164/165）。
            w.Place(w.Units[14], 138, 34);
            bool launched = false;
            for (int i = 0; i < 16; i++)
            {
                w.StepAiFull();
                if (w.Manager.GetBuffer<Projectile>(w.Match).AsNativeArray().ToArray()
                    .Any(p => p.SourceSeat == 0 && p.StrategicTier == StrategicMissileTier.Tactical))
                    launched = true;
            }

            Assert.That(w.Manager.GetComponentData<AtlasMissileSiloState>(w.Units[1]).LoadedMissiles, Is.Zero);
            Assert.That(launched, Is.True, "Silo should launch tactical missile once target is legally observed.");
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o =>
                o.SeatIndex == 0 && o.Kind == WorkKind.Construction && o.UnitId is 164 or 165), Is.True,
                "T2 engineer should construct anti-missile defense (164/165) upon spotting enemy missile silo.");
        }

        [Test]
        public void ElasticTeacherRespectsFogOfWarAndSeatIsolation()
        {
            var seat0 = CombatTestWorld.Funded(0, 4, 7, 175, 129, 111, 162, 143, 170, 170, 130);
            seat0.StartingMass = 2000;
            seat0.StartingEnergy = 6000;
            var seat1 = CombatTestWorld.Funded(1, 4, 15, 175, 122, 129, 131, 162);
            seat1.StartingMass = 2000;
            seat1.StartingEnergy = 6000;
            var seat4 = CombatTestWorld.Funded(4, 32, 7, 175);
            var seat5 = CombatTestWorld.Funded(5, 32, 15, 175);

            using var w = new CombatTestWorld(new[] { seat0, seat1, seat4, seat5 }, 40, 20,
                (x, _) => new MapCell(x is >= 14 and < 24 ? ElevationTier.Seabed : ElevationTier.Plains),
                unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = 2000;
                        unit.Economy.EnergyStorage = 6000;
                    }
                });

            // Seat 0 (AI-controlled)
            w.Place(w.Units[0], 18, 30); // Core 175
            w.Place(w.Units[1], 36, 30); // Transport 129
            w.Place(w.Units[2], 38, 30); // Tank 111
            w.Place(w.Units[3], 28, 32); // Silo 162 (pre-loaded)
            w.Place(w.Units[4], 76, 30); // Carrier 143 in water channel
            w.Place(w.Units[5], 10, 42); // Generator 170
            w.Place(w.Units[6], 18, 42); // Generator 170
            w.Place(w.Units[7], 10, 10); // Scout 130 kept far away in fog phase

            // Seat 1 (Allied seat on Team 0, NOT AI-controlled)
            w.Place(w.Units[8], 18, 62);  // Core 175
            w.Place(w.Units[9], 42, 62);  // Colossus 122
            w.Place(w.Units[10], 50, 62); // Transport 129
            w.Place(w.Units[11], 76, 24); // Damaged Fighter 131 right behind Seat 0's carrier
            w.Place(w.Units[12], 28, 64); // Silo 162 (pre-loaded)

            // Seat 4 / Seat 5 (Enemy on East Island, within 120m missile range of Seat 0 Silo, in fog of war)
            w.Place(w.Units[13], 126, 30); // Enemy Core 175
            w.Place(w.Units[14], 126, 62); // Enemy Core 175 (Seat 5)

            w.Manager.SetComponentData(w.Units[3], new AtlasMissileSiloState { LoadedMissiles = 1 });
            w.Manager.SetComponentData(w.Units[12], new AtlasMissileSiloState { LoadedMissiles = 1 });
            w.Manager.SetComponentData(w.Units[11], new Health { Current = 100f });

            uint seat1ColossusId = SimIdOf(w, 9);

            // 仅托管 Seat 0，Seat 1 与 Seat 4 不由 AI 接管。
            w.EnableAi(23, 0);
            for (int i = 0; i < 32; i++) w.StepAiFull();

            // 1. 战争迷雾隔离：未探测敌方不得触发运输机跨水装载或导弹井发射。
            Assert.That(w.Manager.GetComponentData<TeamIntel>(w.Units[13]).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(w.Manager.GetComponentData<AtlasTransportState>(w.Units[1]).Mode, Is.EqualTo(AtlasTransportMode.Idle));
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[2]), Is.False);
            Assert.That(w.Manager.GetComponentData<AtlasMissileSiloState>(w.Units[3]).LoadedMissiles, Is.EqualTo(1));
            Assert.That(w.Manager.GetBuffer<Projectile>(w.Match).Length, Is.Zero);

            // 2. 席位隔离：Seat 0 航母不得接管 Seat 1 受损战机，Seat 0 AI 不得操控 Seat 1 的巨像、运输机或导弹井。
            Assert.That(w.Manager.GetBuffer<AtlasCarrierQueueEntry>(w.Units[4], true).Length, Is.Zero);
            Assert.That(w.Manager.GetComponentData<AtlasCarrierState>(w.Units[4]).ActiveAircraftSimId, Is.Zero);
            Assert.That(w.Manager.HasComponent<EmbarkedState>(w.Units[11]), Is.False);
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.ProducerId == seat1ColossusId), Is.False);
            Assert.That(w.Manager.GetComponentData<AtlasTransportState>(w.Units[10]).Mode, Is.EqualTo(AtlasTransportMode.Idle));
            Assert.That(w.Manager.GetComponentData<AtlasMissileSiloState>(w.Units[12]).LoadedMissiles, Is.EqualTo(1));

            // 3. 取得合法视野后，仅 Seat 0 发射井与运输机响应，Seat 1 仍保持严格隔离。
            w.Place(w.Units[7], 118, 30);
            for (int i = 0; i < 16; i++) w.StepAiFull();

            Assert.That(w.Manager.GetComponentData<AtlasMissileSiloState>(w.Units[3]).LoadedMissiles, Is.Zero);
            Assert.That(w.Manager.GetComponentData<AtlasMissileSiloState>(w.Units[12]).LoadedMissiles, Is.EqualTo(1));
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.ProducerId == seat1ColossusId), Is.False);
            Assert.That(w.Manager.GetComponentData<AtlasTransportState>(w.Units[10]).Mode, Is.EqualTo(AtlasTransportMode.Idle));
        }
    }
}
