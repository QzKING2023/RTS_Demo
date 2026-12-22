using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasTechnologyTests
    {
        static CombatTestWorld Base(ushort engineer = 106)
        {
            var home = CombatTestWorld.Funded(0, 4, 6, 175, 106, engineer, 107, 107, 109, 108, 108);
            var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 32, 6, 175) },
                40, 16, deposits: new[] { new int2(8, 2), new int2(8, 10) },
                configure: unit =>
                {
                    if (unit.UnitId == 107) unit.Economy.ExtractionRate = 80;
                    if (unit.UnitId == 109) unit.Economy.EnergyGeneration = 600;
                });
            world.Place(world.Units[3], 34, 10);
            world.Place(world.Units[4], 34, 42);
            world.Place(world.Units[6], 50, 14);
            world.Place(world.Units[7], 50, 42);
            world.EnableAi(73, 0);
            world.StepEconomy(15);
            return world;
        }

        static WorkOrder[] Decide(CombatTestWorld world)
        {
            world.StepAiFull();
            var orders = world.Orders.AsNativeArray().ToArray();
            world.StepEconomy(14);
            return orders;
        }

        [Test]
        public void MineUpgradeMatchesOfficialTierBuildPowerAndRates()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3),
                CombatTestWorld.Funded(4, 12, 3) });
            Assert.That(world.Catalog.TryGetById(107, out var mine), Is.True);
            foreach (var tier in new[] { TechTier.T2, TechTier.T3 })
            {
                bool second = tier == TechTier.T2;
                mine.Identity.Tier = second ? TechTier.T1 : TechTier.T2;
                new AtlasBuilding().Apply(ref mine, mine.Identity);
                Assert.That(mine.Economy.BuildPower, Is.EqualTo(second ? 2f : 6f));
                Assert.That(AtlasBuilding.QuoteUpgrade(107, tier, out float mass, out float energy, out float work), Is.True);
                float seconds = work / mine.Economy.BuildPower;
                Assert.That(seconds, Is.EqualTo(second ? 30f : 60f));
                Assert.That(mass / seconds, Is.EqualTo(second ? 200f / 30f : 1200f / 60f));
                Assert.That(energy / seconds, Is.EqualTo(second ? 720f / 30f : 4320f / 60f));
            }
        }

        sealed class UpgradeProbe : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine doctrine = new();
            public Faction Faction => Faction.Atlas;
            public uint Reserved;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                doctrine.Apply(plan, context);
                uint pending = context.Observation.Influence.PendingFactoryUpgrade;
                if (pending != 0) Reserved = pending;
            }
        }

        [Test]
        public void ProactivePowerAndPendingUpgradeAllowFactoryTier2AlongsideMineUpgrades()
        {
            using var world = Base();
            var probe = new UpgradeProbe();
            world.Ai.Registry.Register(probe);
            var first = Decide(world);
            Assert.That(first.Any(o => o.Kind == WorkKind.Construction && o.UnitId == 109 &&
                o.InvestedMass > 0), Is.True);
            var tank = first.FirstOrDefault(o => o.Kind == WorkKind.Production && o.UnitId == 111);
            for (int round = 0; round < 15 && tank.Id == 0; round++)
                tank = Decide(world).FirstOrDefault(o => o.Kind == WorkKind.Production && o.UnitId == 111);
            Assert.That(tank.Id, Is.Not.Zero);
            for (int round = 1; round < 20; round++)
                Assert.That(Decide(world).Any(o => o.Kind == WorkKind.FactoryUpgrade), Is.False);
            var orders = Decide(world);
            var factory = orders.Single(o => o.Kind == WorkKind.FactoryUpgrade);
            Assert.That(probe.Reserved, Is.EqualTo(factory.ProducerId));
            Assert.That(factory.UpgradeTier, Is.EqualTo(TechTier.T2));
            Assert.That(factory.InvestedMass, Is.Positive);
            Assert.That(orders.Single(o => o.Id == tank.Id).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(orders.Any(o => o.Kind == WorkKind.BuildingUpgrade && o.UnitId == 107 &&
                o.Status == WorkStatus.Active && o.InvestedMass > 0), Is.True);
        }

        static CombatTestWorld Expansion(bool naval)
        {
            uint seed = Enumerable.Range(0, 200).Select(i => (uint)i).First(i =>
            {
                var profile = AtlasSeatProfile.Resolve(i, 0);
                return !profile.ProactiveBaseDefense && profile.ExtraFactoryMineLead <= 0 &&
                    (profile.FactoryRoll(1) >= .7f) == naval;
            });
            var home = CombatTestWorld.Funded(0, 4, 6, 175, 106, 107, 107, 109, 108);
            var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 36, 6, 175) }, 40, 16,
                terrain: (x, y) => new MapCell(!naval || x < 18 || x >= 30 ? ElevationTier.Plains :
                    x == 18 ? ElevationTier.Shallows : ElevationTier.Seabed),
                deposits: new[] { new int2(8, 2), new int2(8, 10), new int2(32, 12) },
                configure: unit =>
                {
                    if (unit.UnitId == 107) unit.Economy.ExtractionRate = 10;
                    if (unit.UnitId == 109) unit.Economy.EnergyGeneration = 180;
                });
            world.Place(world.Units[1], 38, 26);
            world.Place(world.Units[2], 34, 10);
            world.Place(world.Units[3], 34, 42);
            world.Place(world.Units[5], 50, 14);
            world.EnableAi(seed, 0);
            world.StepEconomy(15);
            return world;
        }

        [Test]
        public void SurplusEconomyBuildsSecondFactoryBeforeDistantMines()
        {
            using var world = Expansion(false);
            Assert.That(world.Economy[0].ActiveExtractors, Is.EqualTo(2));
            var site = Decide(world).Single(o => o.Kind == WorkKind.Construction);
            Assert.That(site.UnitId, Is.EqualTo(108));
            Assert.That(site.SiteId, Is.Positive);
        }

        [Test]
        public void NavalSecondaryRollWalksToCoastAndBuildsNavalFactory()
        {
            using var world = Expansion(true);
            var orders = Decide(world);
            Assert.That(orders.Any(o => o.Kind == WorkKind.Construction), Is.False);
            var worker = world.Units[1];
            for (int step = 0; step < 12 && !orders.Any(o => o.UnitId == 108); step++)
            {
                var move = world.Manager.GetComponentData<LandOrder>(worker);
                Assert.That(move.HasGoal, Is.True);
                Assert.That(move.GoalCell.x, Is.GreaterThanOrEqualTo(10));
                var position = ((float2)move.GoalCell + .5f) * world.Map.CellSize;
                world.Place(worker, position.x, position.y);
                orders = Decide(world);
            }
            var site = orders.Single(o => o.Kind == WorkKind.Construction && o.UnitId == 108);
            Assert.That(site.InitialModule, Is.EqualTo(FactoryModuleKind.Naval));
            Assert.That(site.SiteId, Is.Positive);
            Assert.That(world.Catalog.TryGetById(114, out var ship), Is.True);
            Assert.That(AtlasFactoryExit.CanStart(ref world.Map, 108, site.Position, ship), Is.True);
        }

        [Test]
        public void SustainedSurplusStartsOnePaidMineUpgradeAlongsideProduction()
        {
            using var world = Base();
            // 普通席位每半秒决策一次，持续盈余门槛由种子决定，不能写死为标准档的三秒。
            var profile = AtlasSeatProfile.Resolve(73, 0);
            int holdRounds = (int)math.ceil(profile.TechHoldSeconds * 2f);
            TestContext.WriteLine($"Seed 73 hold={profile.TechHoldSeconds}s, rounds={holdRounds}");
            for (int round = 0; round < holdRounds; round++)
                Assert.That(Decide(world).Any(o => o.IsBuildingChange), Is.False);
            var orders = Decide(world);
            var mine = orders.Single(o => o.Kind == WorkKind.BuildingUpgrade);
            Assert.That(mine.UnitId, Is.EqualTo(107));
            Assert.That(mine.UpgradeTier, Is.EqualTo(TechTier.T2));
            Assert.That(mine.InvestedMass, Is.Positive);
            // 已交付的订单保留投入记录。核对两座母厂此刻各自的订单，避免把历史交付算成并行生产。
            var production = orders.Where(o => o.Kind == WorkKind.Production).ToArray();
            foreach (var order in production)
                TestContext.WriteLine($"factory={order.ProducerId} order={order.Id} unit={order.UnitId} status={order.Status} paid={order.InvestedMass}");
            var factories = new[] { 6, 7 }.Select(i => world.Manager.GetComponentData<SimId>(world.Units[i]).Value).ToArray();
            var current = production.Where(o => o.Status <= WorkStatus.Paused && factories.Contains(o.ProducerId)).ToArray();
            CollectionAssert.AreEquivalent(factories, current.Select(o => o.ProducerId).ToArray());
            foreach (var order in current)
            {
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Active));
                Assert.That(order.InvestedMass, Is.Positive);
            }
        }

        [Test]
        public void FactoryWaitsForItsPaidTankBeforeUpgrading()
        {
            using var world = Base();
            for (int i = 3; i <= 4; i++)
            {
                var identity = world.Manager.GetComponentData<UnitIdentity>(world.Units[i]);
                identity.Tier = TechTier.T3;
                world.Manager.SetComponentData(world.Units[i], identity);
            }
            world.StepEconomy(15);
            WorkOrder first = default;
            for (int round = 0; round < 15 && first.Id == 0; round++)
                first = Decide(world).FirstOrDefault(o => o.Kind == WorkKind.Production && o.UnitId == 111);
            Assert.That(first.Id, Is.Not.Zero);
            // 首辆轻型坦克按正常建造速度耗时十秒。
            for (int round = 1; round < 20; round++)
                Assert.That(Decide(world).Any(o => o.Kind == WorkKind.FactoryUpgrade), Is.False);
            var orders = Decide(world);
            var upgrade = orders.Single(o => o.Kind == WorkKind.FactoryUpgrade);
            Assert.That(orders.Single(o => o.Id == first.Id).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(upgrade.UpgradeTier, Is.EqualTo(TechTier.T2));
            Assert.That(upgrade.InvestedMass, Is.Positive);
            Assert.That(Decide(world).Any(o => o.ProducerId == upgrade.ProducerId &&
                o.Kind == WorkKind.Production && o.Status == WorkStatus.Active), Is.False);
            Assert.That(orders.Any(o => o.Kind == WorkKind.Production && o.Status == WorkStatus.Active &&
                o.ProducerId != upgrade.ProducerId), Is.True);
        }

        [Test]
        public void VisibleEnemyCoreStartsOneColossusSiteWithAdvancedEngineer()
        {
            using var world = Base(169);
            world.Place(world.Units[2], 102, 26);
            int holdRounds = (int)math.ceil(AtlasSeatProfile.Resolve(73, 0).TechHoldSeconds * 2f);
            for (int round = 0; round <= holdRounds; round++)
            {
                world.Manager.SetComponentData(world.Units[8], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = world.Pose(8).Position }
                });
                Decide(world);
            }
            var giant = world.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 122);
            Assert.That(giant.Kind, Is.EqualTo(WorkKind.Construction));
            Assert.That(giant.ProducerId, Is.EqualTo(3));
            Assert.That(giant.SiteId, Is.Not.Zero);
            Assert.That(giant.InvestedMass, Is.Positive);
        }
    }
}
