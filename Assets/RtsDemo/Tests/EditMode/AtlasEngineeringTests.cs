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
    public class AtlasEngineeringTests
    {
        static void Assign(CombatTestWorld w, int unit, uint order = 0, uint wreck = 0) =>
            w.Manager.SetComponentData(w.Units[unit], new WorkAssignment { OrderId = order, WreckId = wreck });

        static void Build(CombatTestWorld w, uint order, ushort unit, float2 position, byte seat = 0) =>
            w.Orders.Add(new WorkOrder
            {
                Id = order, Kind = WorkKind.Construction, UnitId = unit, Position = position, SeatIndex = seat
            });

        [Test]
        public void ConstructionOutputOnlyIncludesPaidEngineersWithinRangeThisTick()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106, 168),
                CombatTestWorld.Funded(4, 14, 3) });
            w.Manager.AddBuffer<ConstructionOutput>(w.Match);
            w.Place(w.Units[1], 16, 16);
            w.Place(w.Units[2], 32, 16);
            Build(w, 1, 170, new float2(24, 16));
            Assign(w, 1, 1);
            Assign(w, 2, 1);
            w.StepEconomy();
            var output = w.Manager.GetBuffer<ConstructionOutput>(w.Match);
            Assert.That(output.Length, Is.EqualTo(2));
            Assert.That(output[0].Power + output[1].Power, Is.EqualTo(4).Within(.00001));
            Assert.That(output[0].SiteId, Is.EqualTo(w.Orders[0].SiteId));
            Assert.That(output[0].Tick, Is.EqualTo(w.State.Tick));

            w.Place(w.Units[2], 32.01f, 16);
            w.StepEconomy();
            output = w.Manager.GetBuffer<ConstructionOutput>(w.Match);
            Assert.That(output.Length, Is.EqualTo(1));
            Assert.That(output[0].EngineerId, Is.EqualTo(w.Manager.GetComponentData<SimId>(w.Units[1]).Value));
            Assert.That(output[0].Power, Is.EqualTo(1).Within(.00001));
            float progress = w.Orders[0].Progress;
            w.Orders.ElementAt(0).Status = WorkStatus.Paused;
            w.StepEconomy();
            Assert.That(w.Manager.GetBuffer<ConstructionOutput>(w.Match).Length, Is.Zero);
            Assert.That(w.Orders[0].Progress, Is.EqualTo(progress));
            w.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            w.StepEconomy();
            Assert.That(w.Manager.GetBuffer<ConstructionOutput>(w.Match).Length, Is.Zero);
        }

        [Test]
        public void PaidSiteKeepsDamageWhenTheSeniorEngineerDiesAndCancellationReleasesItsGround()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106, 168),
                CombatTestWorld.Funded(4, 14, 3) });
            w.Place(w.Units[1], 16, 16);
            w.Place(w.Units[2], 32.01f, 16);
            Build(w, 1, 170, new float2(24, 16));
            Assign(w, 1, 1);
            Assign(w, 2, 1);
            w.StepEconomy();
            Assert.That(w.Orders[0].SiteId, Is.Zero);
            Assert.That(w.Economy[0].MassSpent, Is.Zero);

            w.Place(w.Units[2], 32, 16);
            w.StepEconomy();
            var site = w.Find(w.Orders[0].SiteId);
            Assert.That(site, Is.Not.EqualTo(Entity.Null));
            Assert.That(w.Manager.GetComponentData<AtlasBuilding>(site).IsSite, Is.True);
            Assert.That(w.Orders[0].CompletedWork, Is.EqualTo(4d / 30).Within(.00001));
            Assert.That(w.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(28d / 9).Within(.0001));
            w.Manager.SetComponentData(site, new Health { Current = 19f / 9 });
            w.Kill(2);
            w.StepEconomy();
            Assert.That(w.Orders[0].CompletedWork, Is.EqualTo(5d / 30).Within(.00001));
            Assert.That(w.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(26d / 9).Within(.0001));

            w.Orders.ElementAt(0).Status = WorkStatus.Paused;
            w.StepEconomy();
            Assert.That(w.Economy[0].MassSpent, Is.Zero);
            Assert.That(w.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(26d / 9).Within(.0001));
            w.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            Build(w, 2, 109, new float2(23, 15));
            Assign(w, 1, 2);
            w.StepEconomy();
            Assert.That(w.Manager.HasComponent<Health>(site), Is.False);
            Assert.That(w.Manager.GetComponentData<Wreckage>(site).MassValue, Is.EqualTo(35d / 72).Within(.00001));
            Assert.That(w.Orders[1].SiteId, Is.Not.Zero);
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(35d / 180).Within(.00001));
        }

        [Test]
        public void EachSeatGetsOneChanceAndOnlyTheWinningOrderPays()
        {
            byte Contest(bool duplicate, bool reverse)
            {
                using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106, 106),
                    CombatTestWorld.Funded(4, 14, 3, 175, 106) }, reverseAllocation: reverse);
                w.Place(w.Units[1], 18, 14);
                w.Place(w.Units[2], 22, 10);
                w.Place(w.Units[4], 26, 14);
                var position = new float2(22, 14);
                Build(w, 3, 109, position, 4);
                Build(w, 1, 109, position);
                Assign(w, 4, 3);
                Assign(w, 1, 1);
                if (duplicate)
                {
                    Build(w, 2, 109, position);
                    Assign(w, 2, 2);
                }
                w.StepEconomy();
                Assert.That(w.State.NextSimId, Is.EqualTo(6));
                Assert.That(w.Economy[0].MassSpent + w.Economy[1].MassSpent, Is.EqualTo(35d / 180).Within(.00001));
                var owner = w.Manager.GetComponentData<UnitSeatTeam>(w.Find(6)).SeatIndex;
                foreach (var order in w.Orders)
                {
                    if (order.SiteId == 6)
                    {
                        Assert.That(order.SeatIndex, Is.EqualTo(owner));
                        Assert.That(order.Id, Is.EqualTo(owner == 0 ? 1 : 3));
                        Assert.That(order.InvestedEnergy, Is.EqualTo(2d / 3).Within(.00001));
                    }
                    else
                    {
                        Assert.That(order.Status, Is.EqualTo(WorkStatus.Active));
                        Assert.That(order.ExitBlocked, Is.True);
                        Assert.That(order.InvestedMass, Is.Zero);
                        Assert.That(order.InvestedEnergy, Is.Zero);
                    }
                }
                w.StepEconomy();
                foreach (var order in w.Orders)
                    if (order.SiteId == 0)
                    {
                        Assert.That(order.Status, Is.EqualTo(WorkStatus.Active));
                        Assert.That(order.ExitBlocked, Is.True);
                        Assert.That(order.InvestedMass, Is.Zero);
                        Assert.That(order.InvestedEnergy, Is.Zero);
                    }
                return owner;
            }

            byte winner = Contest(false, false);
            Assert.That(Contest(true, true), Is.EqualTo(winner));
        }

        [Test]
        public void UnfundedFirstPaymentKeepsItsDemandWithoutReservingTheGround()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106),
                CombatTestWorld.Funded(4, 14, 3, 175, 106) });
            w.Place(w.Units[1], 18, 14);
            w.Place(w.Units[3], 26, 14);
            w.Economy.ElementAt(0).EnergyStalled = true;
            Build(w, 1, 109, new float2(22, 14));
            Assign(w, 1, 1);
            w.StepEconomy(2);
            Assert.That(w.Orders[0].SiteId, Is.Zero);
            Assert.That(w.Economy[0].EnergyStalled, Is.True);
            Assert.That(w.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(20).Within(.0001));
            Build(w, 2, 109, new float2(22, 14), 4);
            Assign(w, 3, 2);
            w.StepEconomy();
            Assert.That(w.Orders[1].SiteId, Is.Not.Zero);
            Assert.That(w.Orders[0].InvestedMass, Is.Zero);
            Assert.That(w.Orders[0].InvestedEnergy, Is.Zero);
        }

        [Test]
        public void AnOffshoreEngineerBuildsOnAPublicDepositBeyondSight()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 169, 106),
                CombatTestWorld.Funded(4, 22, 3, 175, 106) }, width: 24,
                terrain: (x, z) => new MapCell(x < 8 ? ElevationTier.Shallows : ElevationTier.Plains),
                deposits: new[] { new int2(8, 3) },
                configure: unit => { if (unit.UnitId == 169) unit.Combat.OpticalRange = 4; });
            if (!w.Manager.HasBuffer<DepositSettlement>(w.Match)) w.Manager.AddBuffer<DepositSettlement>(w.Match);
            w.Place(w.Units[1], 25.99f, 14);
            w.Place(w.Units[4], 34, 18);
            Build(w, 1, 107, new float2(34, 14));
            Assign(w, 1, 1);
            w.StepEconomy();
            Assert.That(w.Orders[0].ExitBlocked, Is.False);
            w.Place(w.Units[1], 26, 14);
            w.StepEconomy();
            Assert.That(w.Orders[0].ExitBlocked, Is.False);
            Assert.That(w.Orders[0].InvestedMass, Is.Positive);
            w.StepEconomy(8);
            var site = w.Find(w.Orders[0].SiteId);
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Units[1]).Domain, Is.EqualTo(CombatDomain.SeaSurface));
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(site).Domain, Is.EqualTo(CombatDomain.Land));
            Assert.That(w.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(175).Within(.0001));
            Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[0].UnitsBuilt, Is.Zero);
            w.Manager.SetComponentData(site, new Health { Current = 150 });
            w.StepEconomy(9);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(36).Within(.0001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(120).Within(.0001));
            Assert.That(w.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(325).Within(.001));
            Assert.That(w.Manager.GetComponentData<AtlasBuilding>(site).IsSite, Is.False);
            Assert.That(w.Manager.GetBuffer<DepositSettlement>(w.Match)[0].CompletedOrderId, Is.EqualTo(1));
            Assert.That(w.Economy[0].TotalMassMined, Is.Zero);
            w.StepEconomy();
            Assert.That(w.Manager.GetBuffer<SeatLedger>(w.Match)[0].UnitsBuilt, Is.EqualTo(1));
            Assert.That(w.State.NextSimId, Is.EqualTo(6));
            Assert.That(w.Economy[0].TotalMassMined, Is.EqualTo(4d / 30).Within(.0001));
        }

        [Test]
        public void RemoteOrdersCompeteOnlyOnArrivalAndOnlyOneExtractorIsPaid()
        {
            foreach (bool occupied in new[] { false, true })
            {
                var enemy = occupied ? CombatTestWorld.Funded(4, 14, 3, 175, 106, 107) :
                    CombatTestWorld.Funded(4, 14, 3, 175, 106);
                using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106), enemy },
                    deposits: new[] { new int2(7, 3) }, configure: unit =>
                    {
                        unit.Combat.OpticalRange = unit.Combat.RadarRange = 0;
                    });
                Build(w, 1, 107, new float2(30, 14));
                Build(w, 2, 107, new float2(30, 14), 4);
                Assign(w, 1, 1);
                Assign(w, 3, 2);
                w.StepEconomy();
                foreach (var order in w.Orders)
                {
                    Assert.That(order.ExitBlocked, Is.False);
                    Assert.That(order.SiteId, Is.Zero);
                    Assert.That(order.InvestedMass + order.InvestedEnergy, Is.Zero);
                }
                w.Place(w.Units[1], 26, 14);
                w.Place(w.Units[3], 34, 14);
                w.StepEconomy(2);
                int sites = 0;
                foreach (var order in w.Orders)
                {
                    if (order.SiteId == 0)
                    {
                        Assert.That(order.ExitBlocked, Is.True);
                        Assert.That(order.InvestedMass + order.InvestedEnergy, Is.Zero);
                    }
                    else
                    {
                        sites++;
                        Assert.That(order.InvestedMass, Is.Positive);
                        Assert.That(order.InvestedEnergy, Is.Positive);
                    }
                }
                Assert.That(sites, Is.EqualTo(occupied ? 0 : 1));
                if (occupied)
                    Assert.That(w.Manager.GetComponentData<TeamIntel>(w.Units[4]).Team0.Mask, Is.EqualTo(IntelMask.None));
            }
        }

        [Test]
        public void TheDepositCenterIsReservedAndAUnitsCornerOverlapStopsPayment()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 168),
                CombatTestWorld.Funded(4, 14, 3, 175, 106) }, deposits: new[] { new int2(5, 3) });
            w.Place(w.Units[1], 18, 14);
            Build(w, 1, 170, new float2(23, 15));
            Assign(w, 1, 1);
            w.StepEconomy();
            Assert.That(w.Orders[0].ExitBlocked, Is.True);
            Assert.That(w.Economy[0].MassSpent, Is.Zero);

            w.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            Build(w, 2, 107, new float2(23, 14));
            Assign(w, 1, 2);
            w.StepEconomy();
            Assert.That(w.Orders[1].ExitBlocked, Is.True);
            Assert.That(w.Economy[0].EnergySpent, Is.Zero);

            w.Orders.ElementAt(1).Status = WorkStatus.Canceled;
            w.Place(w.Units[3], 25.5f, 17.5f);
            Build(w, 3, 170, new float2(24, 16));
            Assign(w, 1, 3);
            w.StepEconomy();
            Assert.That(w.Orders[2].ExitBlocked, Is.True);
            Assert.That(w.Orders[2].InvestedMass, Is.Zero);
            w.Place(w.Units[3], 30, 18);
            w.StepEconomy();
            Assert.That(w.Orders[2].SiteId, Is.Not.Zero);
        }

        [Test]
        public void RepairsExcludeTheTargetAndChargeHalfOfCompletedInvestmentOnly()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106, 169, 169),
                CombatTestWorld.Funded(4, 14, 3, 175, 106) });
            var target = w.Units[1];
            w.Place(target, 22, 14);
            w.Place(w.Units[2], 18, 14);
            w.Place(w.Units[3], 22, 10);
            w.Place(w.Units[5], 26, 14);
            w.Manager.SetComponentData(target, new Health { Current = 70 });
            w.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Repair, TargetId = 2 });
            w.Orders.Add(new WorkOrder { Id = 2, Kind = WorkKind.Repair, TargetId = 2, SeatIndex = 4 });
            Assign(w, 1, 1);
            Assign(w, 5, 2);
            w.StepEconomy();
            Assert.That(w.Manager.GetComponentData<Health>(target).Current, Is.EqualTo(70));
            Assert.That(w.Economy[0].MassSpent + w.Economy[1].MassSpent, Is.Zero);

            Assign(w, 2, 1);
            Assign(w, 3, 1);
            w.StepEconomy();
            Assert.That(w.Manager.GetComponentData<Health>(target).Current, Is.EqualTo(70d + 140d / 9).Within(.0001));
            w.StepEconomy(4);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(8.75).Within(.0001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(30).Within(.0001));
            Assert.That(w.Manager.GetComponentData<Health>(target).Current, Is.EqualTo(140));
            w.Kill(1);
            w.StepEconomy();
            Assert.That(w.Manager.GetComponentData<Wreckage>(target).MassValue, Is.EqualTo(17.5));
        }

        [Test]
        public void ReclaimSharesTheLastScrapOnceAndCanFundConstructionOnTheSameTick()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106, 106, 106, 106),
                CombatTestWorld.Funded(4, 14, 3, 175, 106) });
            w.Economy.ElementAt(0).MassStored = 0;
            w.Place(w.Units[1], 18, 14);
            w.Place(w.Units[2], 22, 10);
            w.Place(w.Units[3], 26, 14);
            w.Place(w.Units[4], 18, 18);
            w.Place(w.Units[6], 22, 18);
            var wreck = w.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
            w.Manager.SetComponentData(wreck, new SimId { Value = 100 });
            w.Manager.SetComponentData(wreck, new UnitPose { Position = new float2(22, 14) });
            w.Manager.SetComponentData(wreck, new Wreckage { MassValue = .3f });
            Build(w, 1, 109, new float2(18, 10));
            Build(w, 2, 109, new float2(14, 18));
            Assign(w, 1, 1, 100);
            Assign(w, 2, wreck: 100);
            Assign(w, 3, wreck: 100);
            Assign(w, 4, 2);
            Assign(w, 6, wreck: 100);
            w.StepEconomy();
            Assert.That(w.Manager.Exists(wreck), Is.False);
            Assert.That(w.Economy[0].TotalMassReclaimed, Is.EqualTo(.2).Within(.00001));
            Assert.That(w.Economy[1].TotalMassReclaimed, Is.EqualTo(.1).Within(.00001));
            Assert.That(w.Orders[0].InvestedMass, Is.Zero);
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(35d / 180).Within(.00001));
            w.StepEconomy();
            Assert.That(w.Economy[0].TotalMassReclaimed + w.Economy[1].TotalMassReclaimed,
                Is.EqualTo(.3).Within(.00001));
        }

        [Test]
        public void FactoriesCanSpanTheCoastButNotRampsOrCliffs()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3),
                CombatTestWorld.Funded(4, 14, 3) }, terrain: (x, z) =>
            {
                if (x < 6) return new MapCell(ElevationTier.Shallows);
                if (x == 6 && z == 4) return new MapCell(ElevationTier.Plains, RampDirection.PositiveZ);
                if (x == 6 && z == 5) return new MapCell(ElevationTier.Plateau);
                return new MapCell(ElevationTier.Plains);
            });
            Assert.That(w.Catalog.TryGetById(108, out var factory), Is.True);
            Assert.That(w.Catalog.TryGetById(170, out var generator), Is.True);
            Assert.That(w.Catalog.TryGetById(175, out var core), Is.True);
            var offshore = UnitPlacement.At(ref w.Map, factory, new float2(23, 14));
            var onshore = UnitPlacement.At(ref w.Map, factory, new float2(25, 14));
            Assert.That(offshore.Allowed && onshore.Allowed, Is.True);
            Assert.That(offshore.Space.Band, Is.EqualTo(HeightBand.SeaSurface));
            Assert.That(onshore.Space.Band, Is.EqualTo(HeightBand.Ground));
            Assert.That(UnitPlacement.At(ref w.Map, generator, new float2(24, 14)).Allowed, Is.False);
            Assert.That(UnitPlacement.At(ref w.Map, core, new float2(23, 14)).Allowed, Is.False);
            Assert.That(UnitPlacement.At(ref w.Map, factory, new float2(23, 18)).Allowed, Is.False);
            Assert.That(UnitPlacement.At(ref w.Map, factory, new float2(25, 22)).Allowed, Is.False);
        }

        [Test]
        public void EngineersCrossTheShoreInBothDirectionsAndRetainTheirSurfaceBand()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 106, 168, 169),
                CombatTestWorld.Funded(4, 14, 3) },
                terrain: (x, z) => new MapCell(x < 5 ? ElevationTier.Shallows : ElevationTier.Plains));
            for (int i = 1; i <= 3; i++)
            {
                int z = 2 * i - 1;
                var start = new float2(14, z * 4 + 2);
                w.Place(w.Units[i], start.x, start.y);
                var identity = w.Manager.GetComponentData<UnitIdentity>(w.Units[i]);
                var def = w.Catalog.GetByIndex(identity.CatalogIndex);
                var water = UnitPlacement.At(ref w.Map, def, start);
                Assert.That(water.Space.Band, Is.EqualTo(HeightBand.SeaSurface));
                w.Manager.SetComponentData(w.Units[i], new LandOrder { HasGoal = true, GoalCell = new int2(5, z) });
            }
            w.Step(50);
            for (int i = 1; i <= 3; i++)
            {
                Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Units[i]).Domain, Is.EqualTo(CombatDomain.Land));
                Assert.That(w.Pose(i).Position.x, Is.GreaterThanOrEqualTo(20));
                w.Manager.SetComponentData(w.Units[i], new LandOrder { HasGoal = true, GoalCell = new int2(3, 2 * i - 1) });
            }
            w.Step(50);
            for (int i = 1; i <= 3; i++)
            {
                Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Units[i]).Domain, Is.EqualTo(CombatDomain.SeaSurface));
                Assert.That(w.Pose(i).Elevation, Is.EqualTo(3.6f).Within(.0001));
            }
        }

        [Test]
        public void AlliedBuildingsKeepOnlyBasicSightWhenOfflineAndSitesCannotScout()
        {
            foreach (var (site, disconnected) in new[] { (true, false), (false, true), (false, false) })
            {
                var deposit = new int2(8, 3);
                using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 2, 175, 106),
                    CombatTestWorld.Funded(1, 1, 6, 175, 109), CombatTestWorld.Funded(4, 22, 2, 175, 106),
                    CombatTestWorld.Funded(5, 22, 6) }, width: 24, height: 9, deposits: new[] { deposit },
                    configure: unit =>
                    {
                        if (unit.UnitId == 109) unit.Combat.RadarRange = unit.Combat.SonarRange = 30;
                        else unit.Combat.OpticalRange = 0;
                    });
                w.Place(w.Units[1], 26, 14);
                w.Place(w.Units[3], 38, 14);
                w.Place(w.Units[5], 42, 14);
                if (site)
                {
                    w.Manager.SetComponentData(w.Units[3], new AtlasBuilding { SiteOrderId = 1 });
                    w.Orders.Add(new WorkOrder { Id = 1, UnitId = 109, SeatIndex = 1, SiteId = 4,
                        Kind = WorkKind.Construction, Status = WorkStatus.Paused });
                }
                else if (disconnected)
                    w.Manager.AddComponentData(w.Units[3], new LatticeConnection { Hops = -1 });
                else
                    w.Manager.AddComponentData(w.Units[3], new EnergyConsumer { Paused = true });
                var wreck = w.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
                w.Manager.SetComponentData(wreck, new SimId { Value = 100 });
                w.Manager.SetComponentData(wreck, new UnitPose { Position = new float2(34, 14) });
                w.Manager.SetComponentData(wreck, new Wreckage { MassValue = 1 });
                Assign(w, 1, wreck: 100);
                var observer = new StrategicIntelTests.PlanOverride(Faction.Atlas);
                w.Ai.Registry.Register(observer);
                w.EnableAi(7, 0);
                w.Ai.Update();
                Assert.That(observer.Observation.Deposit.HasValue, Is.True);
                Assert.That(observer.Observation.Wreck.HasValue, Is.EqualTo(!site));
                w.StepEconomy();
                Assert.That(w.Economy[0].TotalMassReclaimed, Is.EqualTo(site ? 0 : .2).Within(.00001));
                var echo = w.Manager.GetComponentData<TeamIntel>(w.Units[5]).Team0;
                Assert.That(echo.Mask, Is.EqualTo(site ? IntelMask.None : IntelMask.Optical));
            }
        }

        [Test]
        public void OnlyShallowSubmarinesSeeWrecksAtHalfRangeAndBothKnowPublicDeposits()
        {
            foreach (ushort submarine in new ushort[] { 104, 120 })
            foreach (float distance in new[] { 9f, 9.01f })
            {
                using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 1, 175, 106, submarine),
                    CombatTestWorld.Funded(4, 14, 1) }, terrain: (x, z) =>
                    new MapCell(z >= 3 ? ElevationTier.Seabed : ElevationTier.Plains),
                    deposits: new[] { new int2(5, 2) }, configure: unit =>
                    {
                        if (unit.UnitId != submarine) unit.Combat.OpticalRange = 0;
                    });
                w.Place(w.Units[2], 22, 14);
                var wreck = w.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
                w.Manager.SetComponentData(wreck, new SimId { Value = 100 });
                w.Manager.SetComponentData(wreck, new UnitPose { Position = new float2(22 + distance, 14) });
                w.Manager.SetComponentData(wreck, new Wreckage { MassValue = 1 });
                w.Place(w.Units[1], 34, 18);
                Assign(w, 1, wreck: 100);
                var observer = new StrategicIntelTests.PlanOverride(Faction.Atlas);
                w.Ai.Registry.Register(observer);
                w.EnableAi(7, 0);
                w.Ai.Update();
                bool visible = submarine == 104 && distance == 9;
                Assert.That(observer.Observation.Deposit.HasValue, Is.True);
                Assert.That(observer.Observation.Wreck.HasValue, Is.EqualTo(visible));
                w.StepEconomy();
                Assert.That(w.Economy[0].TotalMassReclaimed, Is.EqualTo(visible ? .2 : 0).Within(.00001));
            }
        }

        [Test]
        public void AHiddenWreckNeedsCurrentOpticalSightFromAnActiveAlly()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 2, 175, 106),
                CombatTestWorld.Funded(1, 1, 6, 175, 106), CombatTestWorld.Funded(4, 22, 2),
                CombatTestWorld.Funded(5, 22, 6) }, width: 24, height: 9,
                terrain: (x, z) => new MapCell(x == 7 ? ElevationTier.Plateau : ElevationTier.Plains));
            w.Place(w.Units[1], 26, 14);
            w.Place(w.Units[3], 38, 14);
            var wreck = w.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
            w.Manager.SetComponentData(wreck, new SimId { Value = 100 });
            w.Manager.SetComponentData(wreck, new UnitPose { Position = new float2(34, 14), Elevation = 4.5f });
            w.Manager.SetComponentData(wreck, new Wreckage { MassValue = 1 });
            Assign(w, 1, wreck: 100);
            w.Manager.AddComponentData(w.Units[3], new EnergyConsumer { Paused = true });
            w.StepEconomy();
            Assert.That(w.Manager.GetComponentData<Wreckage>(wreck).MassValue, Is.EqualTo(1));
            w.Manager.SetComponentData(w.Units[3], new EnergyConsumer());
            w.StepEconomy();
            Assert.That(w.Economy[0].TotalMassReclaimed, Is.EqualTo(.2).Within(.00001));
            w.Place(w.Units[3], 14, 26);
            w.StepEconomy();
            Assert.That(w.Manager.GetComponentData<Wreckage>(wreck).MassValue, Is.EqualTo(.8).Within(.00001));
        }

        [Test]
        public void AnUnattendedSiteCannotBeRepairedOrResumeAfterDestruction()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 169),
                CombatTestWorld.Funded(4, 14, 3) });
            w.Place(w.Units[1], 18, 14);
            Build(w, 1, 109, new float2(22, 14));
            Assign(w, 1, 1);
            w.StepEconomy();
            var site = w.Find(w.Orders[0].SiteId);
            w.Orders.Add(new WorkOrder { Id = 2, Kind = WorkKind.Repair, TargetId = w.Orders[0].SiteId });
            Assign(w, 1, 2);
            w.StepEconomy();
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(w.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(140d / 9).Within(.0001));

            w.Manager.SetComponentData(site, new Health());
            Assign(w, 1, 1);
            w.StepEconomy(2);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(35d / 18).Within(.00001));
            Assert.That(w.Manager.GetComponentData<Wreckage>(site).MassValue, Is.EqualTo(35d / 36).Within(.00001));
            Assert.That(w.State.NextSimId, Is.EqualTo(4));
        }

        [Test]
        public void RepairCostsChangeOnlyWhenTheStorageUpgradeHasFinished()
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 1, 3, 175, 172, 169),
                CombatTestWorld.Funded(4, 14, 3) });
            w.Place(w.Units[1], 22, 14);
            w.Place(w.Units[2], 18, 14);
            w.Manager.SetComponentData(w.Units[1], new Health { Current = 70 });
            w.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.BuildingUpgrade, ProducerId = 2, UnitId = 172, UpgradeTier = TechTier.T2
            });
            w.Orders.Add(new WorkOrder { Id = 2, Kind = WorkKind.Repair, TargetId = 2 });
            Assign(w, 1, 1);
            Assign(w, 2, 2);
            w.StepEconomy(2);
            Assert.That(w.Orders[0].InvestedMass, Is.GreaterThan(0));
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(2).Within(.00001));
            Assert.That(w.Orders[1].InvestedEnergy, Is.EqualTo(20d / 3).Within(.00001));

            w.Orders.ElementAt(1).Status = WorkStatus.Canceled;
            Assign(w, 2, 1);
            w.StepEconomy(149);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            w.Orders.Add(new WorkOrder { Id = 3, Kind = WorkKind.Repair, TargetId = 2 });
            Assign(w, 2, 3);
            w.StepEconomy();
            Assert.That(w.Orders[2].InvestedMass, Is.EqualTo(.6).Within(.00001));
            Assert.That(w.Orders[2].InvestedEnergy, Is.EqualTo(2).Within(.00001));
        }
    }
}
