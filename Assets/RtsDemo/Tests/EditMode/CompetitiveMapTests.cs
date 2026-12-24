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

        private static void CheckSite(ref MapBlueprintBlob map, ref UnitCatalogBlob catalog, ushort id, int2 center)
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
                Assert.AreEqual(map.Elevations.PlainsY, macro.MinY);
                Assert.AreEqual(map.Elevations.PlainsY, macro.MaxY);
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
