using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class CompetitiveMapTests
    {
        private static BlobAssetReference<UnitCatalogBlob> DefaultCatalog()
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try { return UnitCatalogBlob.Create(asset, Allocator.Persistent); }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }

        [Test]
        public void OpeningMapAndOrdersAreIndependentOfHiddenEnemyAnchor()
        {
            using var catalog = DefaultCatalog();
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.CanisFjord, 42);
            var map = config.BuildMap();
            var original = Observe(70);
            var moved = Observe(69);
            CollectionAssert.AreEqual(original.cells, moved.cells);
            CollectionAssert.AreEqual(original.events, moved.events);

            (List<int2> cells, RtsDemo.AI.AiDoctrineEvent[] events) Observe(int enemyX)
            {
                var setup = config.BuildMatchSetup(map, catalog);
                setup.Seats[1].Anchor = new int2(enemyX, 32);
                using var world = new CombatTestWorld(map, setup);
                var cells = new List<int2>();
                IntelQuery.CollectDeposits(ref world.Map, cells);
                CollectionAssert.AreEqual(map.MassDeposits.ToArray(), cells);
                Assert.That(world.Map.PossibleStarts.Length, Is.EqualTo(2));
                Assert.That(world.Map.PossibleStarts[0].Min, Is.EqualTo(new int2(11, 22)));
                Assert.That(world.Map.PossibleStarts[0].Max, Is.EqualTo(new int2(18, 32)));
                Assert.That(world.Map.PossibleStarts[1].Min, Is.EqualTo(new int2(65, 27)));
                Assert.That(world.Map.PossibleStarts[1].Max, Is.EqualTo(new int2(72, 37)));
                Assert.That(MapQuery.TryGetElevationTier(ref world.Map, new int2(72, 37), out var tier), Is.True);
                Assert.That(tier, Is.EqualTo(map[new int2(72, 37)].Tier));
                world.EnableAi(42, 0);
                world.Ai.Update();
                Assert.That(world.Events, Is.Not.Empty);
                return (cells, world.Events);
            }
        }

        [Test]
        public void MatchLaunchConfigSupportsAllCompetitivePresetsAcrossAllTeamScales()
        {
            using var catalog = DefaultCatalog();
            var presets = new[]
            {
                MapPreset.CanisFjord, MapPreset.IsisCaldera, MapPreset.CrossfireCanal, MapPreset.SetonsIsthmus
            };
            foreach (var preset in presets)
            {
                Assert.That(MapPresetSpec.TryGetCompetitiveDefinition(preset, out var definition), Is.True);
                for (int seatsPerTeam = 1; seatsPerTeam <= 4; seatsPerTeam++)
                {
                    string match = $"{seatsPerTeam}v{seatsPerTeam} on {preset}";
                    var config = MatchLaunchConfig.CreateDefault(seatsPerTeam, preset, 42);
                    Assert.That(config.Validate(out _), Is.True, match);
                    var map = config.BuildMap();
                    var setup = config.BuildMatchSetup(map, catalog);
                    Assert.That(setup.Seats.Length, Is.EqualTo(seatsPerTeam * 2), match);

                    var anchors = setup.Seats.Select(seat => seat.Anchor).ToArray();
                    Assert.That(anchors, Is.Unique, match);
                    var deposits = new HashSet<int2>(map.MassDeposits.ToArray());
                    foreach (var anchor in anchors)
                    {
                        Assert.That(map[anchor].Tier, Is.EqualTo(ElevationTier.Plains), $"{match} at {anchor}");
                        Assert.That(map[anchor].Ramp, Is.EqualTo(RampDirection.None), $"{match} at {anchor}");
                        Assert.That(deposits.Contains(anchor), Is.False, $"{match} at {anchor}");
                    }

                    if (seatsPerTeam == definition.SeatsPerTeam)
                        Assert.That(setup.Seats.Where(seat => seat.TeamIndex == 0).Select(seat => seat.Anchor),
                            Is.EqualTo(definition.SeatAnchors.Select(anchor => anchor.AlphaCell)), match);
                }
            }
        }

        [Test]
        public void FjordKeepsOriginalBasesDepositsAndBothLandingRoutes()
        {
            var spec = CompetitiveMaps.Get(CompetitiveMapId.CanisFjord1v1);
            var map = spec.BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            using var catalog = DefaultCatalog();
            ref var root = ref blob.Value;
            Assert.AreEqual(new int2(84, 60), root.Size);
            Assert.AreEqual(4, root.CellSize);
            Assert.AreEqual(new int2(13, 27), spec.SeatAnchors.Single().AlphaCell);
            Assert.AreEqual(new int2(70, 32), spec.SeatAnchors.Single().BravoCell);
            var half = new[] { new int2(11, 22), new int2(11, 32), new int2(18, 27), new int2(11, 8),
                new int2(13, 45), new int2(24, 55), new int2(41, 49), new int2(29, 21) };
            Assert.AreEqual(16, root.MassDeposits.Length);
            for (int i = 0; i < half.Length; i++)
            for (int team = 0; team < 2; team++)
            {
                var cell = team == 0 ? half[i] : root.Size - 1 - half[i];
                var zone = i < 3 ? MassZoneKind.Spawn : i < 6 ? MassZoneKind.Expansion : MassZoneKind.Contested;
                Assert.AreEqual(cell, root.MassDeposits[2 * i + team]);
                Assert.AreEqual(zone, spec.Deposits[2 * i + team].Zone);
                CheckSite(ref root, ref catalog.Value, 107, cell * 3 + 1, i == 6 ? ElevationTier.Plateau : ElevationTier.Plains);
            }
            foreach (ushort id in new ushort[] { 106, 203, 122 })
            {
                Assert.IsTrue(catalog.Value.TryGetById(id, out var unit));
                for (int bank = 0; bank < 2; bank++)
                {
                    float2 sea = new float2(206, 82), land = new float2(154, 82);
                    if (bank == 1)
                    {
                        sea = (float2)root.HeightField.Size - sea;
                        land = (float2)root.HeightField.Size - land;
                    }
                    var arrival = UnitPlacement.Sweep(ref root, unit, sea, land);
                    Assert.IsTrue(arrival.Allowed, $"{id} {arrival.Reason} {arrival.BlockedAt}");
                    Assert.IsTrue(UnitPlacement.Sweep(ref root, unit, land, sea).Allowed);
                }
            }
        }

        [Test]
        public void FjordColossusBuildSitesAndHeavyFactoryExitsReachBothFronts()
        {
            var spec = CompetitiveMaps.Get(CompetitiveMapId.CanisFjord1v1);
            using var blob = MapBlueprintBlob.Create(spec.BuildBlueprint(), Allocator.Persistent);
            using var catalog = DefaultCatalog();
            ref var map = ref blob.Value;
            for (int team = 0; team < 2; team++)
            {
                float2 Center(int x, int z)
                {
                    var point = new float2(4 * x + 2, 4 * z + 2);
                    return team == 0 ? point : new float2(336, 240) - point;
                }

                CheckHeavyRoutes(ref map, ref catalog.Value, (byte)(team * 4), spec.SeatAnchors.Single().ForTeam(team),
                    Center(15, 24), Center(17, 24), Center(17, 22),
                    new[] { Center(21, 24), Center(21, 15), Center(42, 15) },
                    new[] { Center(21, 24), Center(21, 35), Center(10, 35), Center(10, 53),
                        Center(50, 53), Center(50, 44), Center(41, 44) });
            }
        }

        [Test]
        public void IsisKeepsAllStartingBasesDepositsAndBothLandingRoutes()
        {
            var spec = CompetitiveMaps.Get(CompetitiveMapId.IsisCaldera2v2);
            using var blob = MapBlueprintBlob.Create(spec.BuildBlueprint(), Allocator.Persistent);
            using var catalog = DefaultCatalog();
            ref var map = ref blob.Value;
            Assert.AreEqual(new int2(104, 76), map.Size);
            Assert.AreEqual(4, map.CellSize);
            Assert.AreEqual(2, spec.SeatAnchors.Count);
            Assert.AreEqual(4, map.PossibleStarts.Length);
            var west = new[] { new int2(11, 52), new int2(11, 62), new int2(20, 57),
                new int2(11, 14), new int2(11, 24), new int2(20, 19),
                new int2(14, 71), new int2(31, 65), new int2(27, 46),
                new int2(18, 6), new int2(28, 25), new int2(32, 26),
                new int2(44, 71), new int2(49, 58), new int2(46, 46), new int2(37, 40) };
            Assert.AreEqual(32, map.MassDeposits.Length);
            for (int team = 0; team < 2; team++)
            {
                for (int slot = 0; slot < 2; slot++)
                {
                    int z = slot == 0 ? 57 : 19;
                    var home = new int2(team == 0 ? 14 : 89, z);
                    Assert.AreEqual(home, spec.SeatAnchors[slot].ForTeam(team));
                    var region = map.PossibleStarts[2 * slot + team];
                    Assert.AreEqual(new int2(team == 0 ? 11 : 83, z - 5), region.Min);
                    Assert.AreEqual(new int2(team == 0 ? 20 : 92, z + 5), region.Max);
                    CheckSite(ref map, ref catalog.Value, 175, home * 3 + 1);
                }
                for (int i = 0; i < west.Length; i++)
                {
                    var cell = team == 0 ? west[i] : new int2(103 - west[i].x, west[i].y);
                    int index = 2 * i + team;
                    Assert.AreEqual(cell, map.MassDeposits[index]);
                    var zone = i < 6 ? MassZoneKind.Spawn : i < 12 ? MassZoneKind.Expansion : MassZoneKind.Contested;
                    Assert.AreEqual(zone, spec.Deposits[index].Zone);
                    Assert.AreEqual(i < 6 ? 3 + 2 * (i / 3) + team : 0, spec.Deposits[index].Cluster);
                    CheckSite(ref map, ref catalog.Value, 107, cell * 3 + 1,
                        i is 7 or 13 ? ElevationTier.Plateau : ElevationTier.Plains);
                }
                var sea = new float2(team == 0 ? 182 : 234, 102);
                var land = new float2(team == 0 ? 138 : 278, 102);
                foreach (ushort id in new ushort[] { 106, 203, 122 })
                {
                    Assert.IsTrue(catalog.Value.TryGetById(id, out var unit));
                    var arrival = UnitPlacement.Sweep(ref map, unit, sea, land);
                    Assert.IsTrue(arrival.Allowed, $"{id} {arrival.Reason} {arrival.BlockedAt}");
                    Assert.IsTrue(UnitPlacement.Sweep(ref map, unit, land, sea).Allowed);
                }
            }
        }

        [Test]
        public void IsisColossusBuildSitesAndHeavyFactoryExitsReachCentralFront()
        {
            var spec = CompetitiveMaps.Get(CompetitiveMapId.IsisCaldera2v2);
            using var blob = MapBlueprintBlob.Create(spec.BuildBlueprint(), Allocator.Persistent);
            using var catalog = DefaultCatalog();
            foreach (var anchor in spec.SeatAnchors)
            for (int team = 0; team < 2; team++)
            {
                float2 Center(int x, int z) => new float2(4 * (team == 0 ? x : 103 - x) + 2, 4 * z + 2);
                var home = anchor.ForTeam(team);
                int row = home.y - 3;
                // 南北两翼在各自一侧的平原汇合，沿火山口湾与中央高台之间的通道越过中线。
                CheckHeavyRoutes(ref blob.Value, ref catalog.Value, (byte)(2 * team + anchor.SlotIndex), home,
                    Center(16, row), Center(18, row), Center(18, row - 2),
                    new[] { Center(23, row), Center(23, 45), Center(52, 45) });
            }
        }

        [Test]
        public void SetonsKeepsEightBasesAllDepositsAndBothLandingRoutes()
        {
            var spec = CompetitiveMaps.Get(CompetitiveMapId.SetonsIsthmus4v4);
            using var blob = MapBlueprintBlob.Create(spec.BuildBlueprint(), Allocator.Persistent);
            using var catalog = DefaultCatalog();
            ref var map = ref blob.Value;
            Assert.AreEqual(new int2(144, 104), map.Size);
            Assert.AreEqual(4, map.CellSize);
            Assert.AreEqual(4, spec.SeatAnchors.Count);
            Assert.AreEqual(8, map.PossibleStarts.Length);
            Assert.AreEqual(64, map.MassDeposits.Length);
            var homes = new[] { new int2(29, 68), new int2(45, 48), new int2(21, 44), new int2(27, 23) };
            var west = new[]
            {
                new int2(25, 69), new int2(29, 74), new int2(35, 68),
                new int2(41, 44), new int2(41, 52), new int2(51, 48),
                new int2(19, 39), new int2(19, 49), new int2(27, 44),
                new int2(22, 23), new int2(27, 17), new int2(33, 23),
                new int2(14, 44), new int2(17, 32), new int2(18, 58), new int2(20, 75),
                new int2(37, 80), new int2(43, 83), new int2(49, 88), new int2(53, 92),
                new int2(16, 24), new int2(36, 32), new int2(45, 24), new int2(53, 22),
                new int2(56, 55), new int2(62, 47), new int2(66, 49), new int2(69, 53),
                new int2(59, 20), new int2(63, 20), new int2(49, 62), new int2(47, 92)
            };
            for (int team = 0; team < 2; team++)
            {
                int2 Cell(int2 westCell) => team == 0 ? westCell : new int2(143, 103) - westCell;
                for (int slot = 0; slot < homes.Length; slot++)
                {
                    Assert.AreEqual(slot, spec.SeatAnchors[slot].SlotIndex);
                    Assert.AreEqual(Cell(homes[slot]), spec.SeatAnchors[slot].ForTeam(team));
                    CheckSite(ref map, ref catalog.Value, 175, Cell(homes[slot]) * 3 + 1);
                    var region = map.PossibleStarts[2 * slot + team];
                    int2 a = Cell(west[3 * slot]), b = Cell(west[3 * slot + 1]), c = Cell(west[3 * slot + 2]);
                    Assert.AreEqual(math.min(a, math.min(b, c)), region.Min);
                    Assert.AreEqual(math.max(a, math.max(b, c)), region.Max);
                }
                for (int i = 0; i < west.Length; i++)
                {
                    int index = 2 * i + team;
                    Assert.AreEqual(Cell(west[i]), map.MassDeposits[index]);
                    var zone = i < 12 ? MassZoneKind.Spawn : i < 24 ? MassZoneKind.Expansion : MassZoneKind.Contested;
                    Assert.AreEqual(zone, spec.Deposits[index].Zone);
                    Assert.AreEqual(i < 12 ? 13 + 2 * (i / 3) + team : 0, spec.Deposits[index].Cluster);
                    CheckSite(ref map, ref catalog.Value, 107, Cell(west[i]) * 3 + 1,
                        i is 12 or 15 or 17 or 20 or 24 ? ElevationTier.Plateau : ElevationTier.Plains);
                }
                float2 sea = new float2(218, 146), land = new float2(174, 146);
                if (team == 1)
                {
                    sea = (float2)map.HeightField.Size - sea;
                    land = (float2)map.HeightField.Size - land;
                }
                foreach (ushort id in new ushort[] { 106, 203, 122 })
                {
                    Assert.IsTrue(catalog.Value.TryGetById(id, out var unit));
                    var arrival = UnitPlacement.Sweep(ref map, unit, sea, land);
                    Assert.IsTrue(arrival.Allowed, $"{id} {arrival.Reason} {arrival.BlockedAt}");
                    Assert.IsTrue(UnitPlacement.Sweep(ref map, unit, land, sea).Allowed);
                }
            }
        }

        [Test]
        public void SetonsColossusBuildSitesAndHeavyFactoryExitsReachCentralIsthmus()
        {
            var spec = CompetitiveMaps.Get(CompetitiveMapId.SetonsIsthmus4v4);
            using var blob = MapBlueprintBlob.Create(spec.BuildBlueprint(), Allocator.Persistent);
            using var catalog = DefaultCatalog();
            foreach (var anchor in spec.SeatAnchors)
            for (int team = 0; team < 2; team++)
            {
                float2 Center(int x, int z)
                {
                    var p = new float2(4 * x + 2, 4 * z + 2);
                    return team == 0 ? p : new float2(576, 416) - p;
                }
                int homeX = anchor.AlphaCell.x;
                int row = anchor.AlphaCell.y - 3;
                // 西侧前锋从基地南侧进入地峡，其余三路先沿内陆平原汇合。东侧路线旋转半周。
                int turn = anchor.SlotIndex == 1 ? 54 : 37;
                CheckHeavyRoutes(ref blob.Value, ref catalog.Value, (byte)(4 * team + anchor.SlotIndex),
                    anchor.ForTeam(team), Center(homeX + 2, row), Center(homeX + 4, row), Center(homeX + 4, row - 2),
                    new[] { Center(turn, row), Center(turn, 51), Center(72, 51) });
            }
        }

        private static void CheckHeavyRoutes(ref MapBlueprintBlob map, ref UnitCatalogBlob catalog, byte seat,
            int2 home, float2 yard, float2 sitePoint, float2 builderPoint, params float2[][] routes)
        {
            Assert.IsTrue(catalog.TryGetById(175, out var core));
            Assert.IsTrue(catalog.TryGetById(108, out var factory));
            Assert.IsTrue(catalog.TryGetById(169, out var engineer));
            Assert.IsTrue(catalog.TryGetById(122, out var colossus));
            Assert.IsTrue(catalog.TryGetById(118, out var heavy));
            factory.Identity.Tier = TechTier.T3;
            AtlasBuilding.ApplyTier(ref factory);
            Assert.IsTrue(factory.Identity.IsUniversalFactory && heavy.Identity.Tier <= factory.Identity.Tier);
            Assert.IsTrue(UniversalFactoryMath.ModuleMatchesDomain(FactoryModuleKind.Land, heavy.Identity.Domain));
            var basePoint = ((float2)home + .5f) * map.CellSize;
            CheckSite(ref map, ref catalog, 175, home * 3 + 1);
            CheckSite(ref map, ref catalog, 108, (int2)(yard / map.CellSize) * 3 + 1);
            Assert.IsTrue(AtlasFactoryExit.HasSiteExit(ref map, ref catalog, 175, basePoint));
            Assert.IsTrue(AtlasFactoryExit.HasSiteExit(ref map, ref catalog, 108, yard));
            Assert.IsTrue(AtlasFactoryExit.CanStart(ref map, 108, yard, heavy));
            var coreBody = new UnitOccupancy(core, UnitPlacement.At(ref map, core, basePoint));
            var factoryBody = new UnitOccupancy(factory, UnitPlacement.At(ref map, factory, yard));
            Assert.IsFalse(coreBody.Conflicts(factoryBody));

            // 实验级巨像由 T3 两栖工程兵在厂外建造。开工时两者都要能站稳且互不占位。
            var site = UnitPlacement.At(ref map, colossus, sitePoint);
            var builder = UnitPlacement.At(ref map, engineer, builderPoint);
            Assert.IsTrue(site.Allowed && BuildingGrid.FitsColossus(ref map, site));
            Assert.IsTrue(builder.Allowed && engineer.Identity.Tier == TechTier.T3 && engineer.Economy.BuildPower > 0);
            Assert.LessOrEqual(math.distance(builder.Center.xz, site.Center.xz), engineer.Economy.WorkRange);
            var giant = new UnitOccupancy(colossus, site);
            var worker = new UnitOccupancy(engineer, builder);
            Assert.IsFalse(worker.Conflicts(giant) || worker.Conflicts(coreBody) || worker.Conflicts(factoryBody));
            Assert.IsFalse(giant.Conflicts(coreBody) || giant.Conflicts(factoryBody));

            // T3 攻城机甲单独出厂，保留真实厂内起步姿态和首个离厂路点。
            using var buildings = new NativeList<AtlasFactoryExit.Obstacle>(Allocator.Temp);
            buildings.Add(new AtlasFactoryExit.Obstacle(1, seat, factory, factoryBody.Pose, map.CellSize));
            buildings.Add(new AtlasFactoryExit.Obstacle(2, seat, core, coreBody.Pose, map.CellSize));
            int group = AtlasFactoryExit.Connect(buildings, 0);
            Assert.IsTrue(AtlasFactoryExit.TryLaunch(ref map, buildings[0].Box, site.Center.xz,
                heavy, buildings, group, out var start, out var first));
            var exit = Advance(ref map, heavy, start, first, coreBody, factoryBody, true);
            exit = Advance(ref map, heavy, exit, site.Center.xz, coreBody, factoryBody, true);
            Assert.IsFalse(new UnitOccupancy(heavy, exit).Conflicts(factoryBody));

            foreach (var route in routes)
            {
                var a = giant.Pose;
                var b = exit;
                foreach (var target in route)
                {
                    a = Advance(ref map, colossus, a, target, coreBody, factoryBody);
                    b = Advance(ref map, heavy, b, target, coreBody, factoryBody);
                }
            }
        }

        private static UnitPose Advance(ref MapBlueprintBlob map, UnitDefinitionBlob unit, UnitPose from,
            float2 to, UnitOccupancy core, UnitOccupancy factory, bool departing = false)
        {
            float2 delta = to - from.Position;
            float heading = math.atan2(delta.x, delta.y);
            var turn = DomainMovement.Sweep(ref map, unit, from, from.Position, heading);
            Assert.IsTrue(turn.Allowed, $"无法在 {from.Position} 转向 {to}");
            from.HeadingRadians = heading;
            var result = DomainMovement.Sweep(ref map, unit, from, to, heading);
            Assert.IsTrue(result.Allowed, $"{unit.Identity.UnitId} {from.Position} → {to} {result.Reason} {result.BlockedAt}");
            var body = new UnitOccupancy(unit, from);
            Assert.IsFalse(body.Sweep(ref map, to, core, out _));
            if (!departing) Assert.IsFalse(body.Sweep(ref map, to, factory, out _));
            return new UnitPose { Position = to, Elevation = result.Center.y, HeadingRadians = heading };
        }

        [Test]
        public void CanalLandingKeepsExpansionStorageAndFactoryExitsClear()
        {
            var spec = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3);
            var map = spec.BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            using var catalog = DefaultCatalog();
            ref var root = ref blob.Value;
            foreach (int2 mine in new[] { new int2(34, 28), new int2(89, 61) })
            {
                Assert.IsTrue(spec.Deposits.Any(d => d.Zone == MassZoneKind.Expansion && d.Cell.Equals(mine)));
                CheckSite(ref root, ref catalog.Value, 107, mine * 3 + 1);
                foreach (int2 step in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                    CheckSite(ref root, ref catalog.Value, 172, mine * 3 + 1 + step);
            }
            foreach (var seat in spec.SeatAnchors)
            for (int team = 0; team < 2; team++)
            {
                int2 home = seat.ForTeam(team);
                int2 forward = new int2(team == 0 ? 1 : -1, 0);
                int2 factory = home + forward * 2;
                CheckSite(ref root, ref catalog.Value, 175, home * 3 + 1);
                CheckSite(ref root, ref catalog.Value, 108, factory * 3 + 1);
                // 母厂向地图内侧留出一整格出口，左右各留一格。
                for (int side = -1; side <= 1; side++)
                {
                    int2 exit = factory + forward + new int2(0, side);
                    Assert.IsTrue(MapQuery.CanTraverse(ref root, exit - forward, exit));
                    Assert.AreEqual(root.Elevations.PlainsY, root.HeightField.Macros[exit.y * root.Size.x + exit.x].MinY);
                    Assert.AreEqual(root.Elevations.PlainsY, root.HeightField.Macros[exit.y * root.Size.x + exit.x].MaxY);
                    Assert.IsTrue(BuildingGrid.FitsDeposit(ref root, 108, new BuildingFootprint(exit * 3, 3)));
                }
            }
        }

        private static void CheckSite(ref MapBlueprintBlob map, ref UnitCatalogBlob catalog, ushort id, int2 center,
            ElevationTier expected = ElevationTier.Plains)
        {
            Assert.IsTrue(catalog.TryGetById(id, out var def));
            float2 position = new BuildingFootprint(center, 1).Center(map.CellSize);
            var box = BuildingGrid.At(id, position, map.CellSize);
            Assert.IsTrue(BuildingGrid.Terrain(ref map, def, position).Allowed);
            Assert.IsTrue(BuildingGrid.FitsDeposit(ref map, id, box));
            int2 lo = box.Min / 3, hi = (box.Max - 1) / 3;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var macro = map.HeightField.Macros[z * map.Size.x + x];
                Assert.AreEqual(map.Elevations[expected], macro.MinY);
                Assert.AreEqual(map.Elevations[expected], macro.MaxY);
            }
        }

        [TestCase(CompetitiveMapId.CanisFjord1v1, 1, 16)]
        [TestCase(CompetitiveMapId.IsisCaldera2v2, 2, 32)]
        [TestCase(CompetitiveMapId.CrossfireCanal3v3, 3, 48)]
        [TestCase(CompetitiveMapId.SetonsIsthmus4v4, 4, 64)]
        public void CompetitiveBlueprintsSatisfySymmetryConnectivityAndLandOnlyDepositRules(
            CompetitiveMapId id, int expectedSeatsPerTeam, int expectedDeposits)
        {
            var spec = CompetitiveMaps.Get(id);
            Assert.That(spec.SeatsPerTeam, Is.EqualTo(expectedSeatsPerTeam));
            Assert.That(spec.SeatAnchors.Count, Is.EqualTo(expectedSeatsPerTeam));
            Assert.That(spec.Deposits.Count, Is.EqualTo(expectedDeposits));

            var map = spec.BuildBlueprint();
            Assert.That(MapValidator.Validate(map), Is.Empty);
            Assert.That(map.MassDeposits.Length, Is.EqualTo(expectedDeposits));

            // Q321-Q322: All natural Mass Deposits must sit on flat buildable dry land (Plains or Plateau).
            foreach (var deposit in spec.Deposits)
            {
                var cell = map[deposit.Cell];
                Assert.That(cell.Tier, Is.GreaterThanOrEqualTo(ElevationTier.Plains),
                    $"{spec.DisplayName} deposit at {deposit.Cell} must be on dry land.");
                Assert.That(cell.Ramp, Is.EqualTo(RampDirection.None),
                    $"{spec.DisplayName} deposit at {deposit.Cell} cannot sit on a ramp.");
            }

            // Economic distribution: 8 deposits/seat = 3 Spawn + 3 Expansion + 2 Contested.
            int totalSeats = expectedSeatsPerTeam * 2;
            Assert.That(spec.Deposits.Count(d => d.Zone == MassZoneKind.Spawn), Is.EqualTo(3 * totalSeats));
            Assert.That(spec.Deposits.Count(d => d.Zone == MassZoneKind.Expansion), Is.EqualTo(3 * totalSeats));
            Assert.That(spec.Deposits.Count(d => d.Zone == MassZoneKind.Contested), Is.EqualTo(2 * totalSeats));

            // 02B Weapon-Range Scale Guardrails:
            // Every opposing spawn pair must exceed T3 Long-Range Stationary Artillery (176m) by a safe margin (>= 200m),
            // preventing home-base artillery from sniping enemy bases without advancing onto contested mid-map ground.
            const float t3LongRangeArtillerySafeMin = 200f;
            foreach (var alpha in spec.SeatAnchors)
            foreach (var bravo in spec.SeatAnchors)
            {
                float worldMeters = math.distance((float2)alpha.AlphaCell * map.CellSize,
                    (float2)bravo.BravoCell * map.CellSize);
                Assert.That(worldMeters, Is.GreaterThanOrEqualTo(t3LongRangeArtillerySafeMin),
                    $"{spec.DisplayName} seats A{alpha.SlotIndex + 1} and B{bravo.SlotIndex + 1} are too close ({worldMeters:F1}m < {t3LongRangeArtillerySafeMin}m).");
            }
        }

        [TestCase(CompetitiveMapId.CanisFjord1v1)]
        [TestCase(CompetitiveMapId.IsisCaldera2v2)]
        [TestCase(CompetitiveMapId.CrossfireCanal3v3)]
        [TestCase(CompetitiveMapId.SetonsIsthmus4v4)]
        public void AllThreeFactionsAndWideChassisRostersReachOpposingBasesAndDeepWater(CompetitiveMapId id)
        {
            var spec = CompetitiveMaps.Get(id);
            var map = spec.BuildBlueprint();
            using var catalog = DefaultCatalog();
            int2 alphaDeepGoal = FindHalfSeabedGoal(map, eastHalf: true);

            foreach (var faction in new[] { Faction.Atlas, Faction.Lattice, Faction.Amalgam })
            {
                var landMobiles = NonNavalMobiles(ref catalog.Value, faction);
                Assert.That(catalog.Value.TryGetCommandCore(faction, out var core), Is.True);
                var extra = landMobiles
                    .Where(u => !u.Identity.IsCommandCore)
                    .OrderByDescending(u => u.ChassisRadius)
                    .Select(u => new StartingUnit { UnitId = u.Identity.UnitId, Count = 1 })
                    .ToArray();
                var loadout = new[] { new StartingUnit { UnitId = core.Identity.UnitId, Count = 1 } }
                    .Concat(extra).ToArray();

                var setup = new MatchSetup { Seats = new SeatSetup[spec.SeatsPerTeam * 2] };
                bool usesEnergy = faction != Faction.Amalgam;
                for (int slot = 0; slot < spec.SeatsPerTeam; slot++)
                {
                    var anchor = spec.SeatAnchors[slot];
                    setup.Seats[slot] = new SeatSetup
                    {
                        SeatIndex = (byte)slot, TeamIndex = 0, OverrideTeam = true, Faction = faction,
                        Anchor = anchor.AlphaCell, MassStorageCap = 210, StartingMass = 210,
                        EnergyStorageCap = usesEnergy ? 720 : 0, StartingEnergy = usesEnergy ? 720 : 0,
                        Loadout = loadout
                    };
                    setup.Seats[spec.SeatsPerTeam + slot] = new SeatSetup
                    {
                        SeatIndex = (byte)(4 + slot), TeamIndex = 1, OverrideTeam = true, Faction = faction,
                        Anchor = anchor.BravoCell, MassStorageCap = 210, StartingMass = 210,
                        EnergyStorageCap = usesEnergy ? 720 : 0, StartingEnergy = usesEnergy ? 720 : 0,
                        Loadout = loadout
                    };
                }

                using var world = new CombatTestWorld(map, setup);
                foreach (var entity in world.Units)
                {
                    var unitId = world.Manager.GetComponentData<UnitIdentity>(entity);
                    var owner = world.Manager.GetComponentData<UnitSeatTeam>(entity);
                    var pose = world.Manager.GetComponentData<UnitPose>(entity);
                    var def = world.Catalog.GetByIndex(unitId.CatalogIndex);
                    if (unitId.IsStructure)
                    {
                        Assert.That(UnitPlacement.At(ref world.Map, def, pose.Position).Allowed, Is.True);
                        continue;
                    }
                    if (unitId.IsMotherMass)
                        def.ChassisRadius = MotherMassRules.Radius(
                            world.Manager.GetComponentData<MotherMassState>(entity).CurrentMass);

                    int slot = owner.SeatIndex % 4;
                    int2 enemyBase = owner.TeamIndex == 0
                        ? spec.SeatAnchors[slot].BravoCell
                        : spec.SeatAnchors[slot].AlphaCell;
                    var report = MapReachability.Check(ref world.Map, def, pose.Position, enemyBase);
                    Assert.That(report.Reachable, Is.True,
                        report.Describe($"{spec.DisplayName} {faction}", owner.SeatIndex, "spawn"));

                    if (unitId.Hover || unitId.IsAmphibious)
                    {
                        int2 seaGoal = owner.TeamIndex == 0
                            ? alphaDeepGoal
                            : MapSymmetryTransform.Apply(map.Symmetry, map.Size, alphaDeepGoal);
                        var seaReport = MapReachability.Check(ref world.Map, def, pose.Position, seaGoal);
                        Assert.That(seaReport.Reachable, Is.True,
                            seaReport.Describe($"{spec.DisplayName} {faction} sea", owner.SeatIndex, "spawn"));
                    }
                }
            }
        }

        private static List<UnitDefinitionBlob> NonNavalMobiles(ref UnitCatalogBlob catalog, Faction faction)
        {
            var list = new List<UnitDefinitionBlob>();
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.GetByIndex(i);
                if (def.Identity.Faction != faction || def.Identity.IsStructure)
                    continue;
                if (def.Identity.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged &&
                    !def.Identity.Hover && !def.Identity.IsAmphibious)
                    continue;
                list.Add(def);
            }
            return list;
        }

        private static int2 FindHalfSeabedGoal(MapBlueprint map, bool eastHalf)
        {
            int xStart = eastHalf ? map.Size.x / 2 : 1;
            int xEnd = eastHalf ? map.Size.x - 1 : map.Size.x / 2;
            for (int z = 1; z < map.Size.y - 1; z++)
            for (int x = xStart; x < xEnd; x++)
            {
                var p = new int2(x, z);
                if (map[p].Tier == ElevationTier.Seabed && map[p].Ramp == RampDirection.None)
                    return p;
            }
            Assert.Fail($"No flat Seabed goal found on {map.Size}.");
            return default;
        }
    }
}
