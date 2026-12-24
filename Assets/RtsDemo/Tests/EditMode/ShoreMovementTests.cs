using System;
using System.Reflection;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ShoreMovementTests
    {
        static UnitDefinitionBlob Unit(ushort id) => new()
        {
            Identity = new UnitIdentity
            {
                UnitId = id, Faction = id == 302 ? Faction.Amalgam : id == 203 ? Faction.Lattice : Faction.Atlas,
                Domain = id is 114 or 203 ? CombatDomain.SeaSurface : CombatDomain.Land,
                Flags = id == 106 ? UnitIdentity.AmphibiousFlag : id == 203 ? (byte)16 : (byte)0
            },
            ChassisRadius = id switch { 106 => .6f, 203 => .75f, 122 => 4f, _ => .4f },
            Space = new UnitSpace { BodyHeight = 1, ClearanceBelow = id == 114 ? .25f : 0 }
        };

        // 西侧 X=8 为水陆分界或坡脚，坡顶 X=12。东侧镜像。
        static BlobAssetReference<MapBlueprintBlob> Shore(float shallows = -3, float plains = 4,
            bool ramp = false, bool bake = true) =>
            MapBlueprintBlob.Create(ShoreMap(shallows, plains, ramp, bake), Allocator.Persistent);

        static MapBlueprint ShoreMap(float shallows, float plains, bool ramp, bool bake = true)
        {
            var cells = new MapCell[8 * 4];
            for (int i = 0; i < cells.Length; i++)
            {
                int x = i % 8;
                cells[i] = ramp && x is 2 or 5
                    ? new MapCell(ElevationTier.Shallows, x == 2 ? RampDirection.PositiveX : RampDirection.NegativeX)
                    : new MapCell(x is < 2 or > 5 ? ElevationTier.Shallows : ElevationTier.Plains);
            }
            return new MapBlueprint(new int2(8, 4), 4, new MapElevations(-11, shallows, 3, plains, math.max(6, plains + 1)),
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: bake);
        }

        static void Edge(ref MapBlueprintBlob map, UnitDefinitionBlob def, bool pass)
        {
            var from = new float2(6, 6);
            var to = new float2(10, 6);
            var pose = new UnitPose { Position = from, HeadingRadians = math.PI * .5f };
            Assert.AreEqual(pass, TraversalCell.Evaluate(ref map, def, new int2(1, 1)).CanCross(0));
            Assert.AreEqual(pass, TraversalCell.Departure(ref map, def, from + new float2(.25f, 0)).CanCross(0));
            Assert.AreEqual(pass, UnitPlacement.Sweep(ref map, def, from, to).Allowed);
            Assert.AreEqual(pass, UnitPlacement.Sweep(ref map, def, to, from).Allowed);
            Assert.AreEqual(pass, DomainMovement.Sweep(ref map, def, pose, to, pose.HeadingRadians).Allowed);
        }

        [Test]
        public void CliffRejectsGraphPlacementAndWholeStep()
        {
            using var blob = Shore();
            foreach (ushort id in new ushort[] { 106, 203 })
            {
                var def = Unit(id);
                Edge(ref blob.Value, def, false);
                Assert.IsTrue(UnitPlacement.At(ref blob.Value, def, new float2(6, 6)).Allowed);
                Assert.IsTrue(UnitPlacement.At(ref blob.Value, def, new float2(10, 6)).Allowed);
                Assert.AreEqual(PlacementBlock.Edge, UnitPlacement.At(ref blob.Value, def, new float2(7.75f, 6)).Reason);
                Assert.IsFalse(DomainMovement.CanCross(ref blob.Value, new int2(1), new int2(2, 1),
                    def.Identity.Domain, def.Identity.Hover, def.Identity.IsAmphibious));
            }
        }

        [Test]
        public void HoverAndEngineerMeasureDifferentStepsAboveWater()
        {
            using var low = Shore(plains: 3.375f);
            using var mid = Shore(plains: 3.75f);
            Edge(ref low.Value, Unit(106), true);
            Edge(ref mid.Value, Unit(106), false);
            Edge(ref mid.Value, Unit(203), true);
            // 同高的陡坡和垂直岸壁适用同一上限，含恰好达到能力的情况。
            foreach (float top in new[] { 3.05f, 3.375f, 3.75f })
            {
                using var slope = Shore(-3, top, ramp: true);
                foreach (ushort id in new ushort[] { 106, 203 })
                {
                    bool pass = id == 203 || top <= 3.375f;
                    var def = Unit(id);
                    Assert.AreEqual(pass, UnitPlacement.Sweep(ref slope.Value, def, new float2(6), new float2(14, 6)).Allowed);
                    Assert.AreEqual(pass, TraversalCell.Evaluate(ref slope.Value, def, new int2(2, 1)).CanCross(0));
                }
            }
        }

        [Test]
        public void GentleUntaggedShoreAllowsBothDirections()
        {
            using var blob = Shore(2, ramp: true);
            foreach (ushort id in new ushort[] { 106, 203 })
            {
                var def = Unit(id);
                Edge(ref blob.Value, def, true);
                Assert.IsTrue(UnitPlacement.Sweep(ref blob.Value, def, new float2(6), new float2(14, 6)).Allowed);
                Assert.IsTrue(UnitPlacement.Sweep(ref blob.Value, def, new float2(14, 6), new float2(6)).Allowed);
            }
        }

        [Test]
        public void SteepTriangleOnlyBlocksExposedPortion()
        {
            using var blob = Shore(ramp: true);
            foreach (ushort id in new ushort[] { 106, 203 })
            {
                var def = Unit(id);
                Edge(ref blob.Value, def, true);
                Assert.AreEqual(PlacementBlock.GroundClearance,
                    UnitPlacement.Sweep(ref blob.Value, def, new float2(6), new float2(14, 6)).Reason);
                Assert.IsFalse(UnitPlacement.At(ref blob.Value, def, new float2(11.25f, 6)).Allowed);
                Assert.IsFalse(TraversalCell.Evaluate(ref blob.Value, def, new int2(2, 1)).CanCross(0));
                float2 p = new float2(10, 6);
                for (int i = 0; i < 32; i++)
                {
                    float2 next = p + new float2(.125f, 0);
                    if (!UnitPlacement.Sweep(ref blob.Value, def, p, next).Allowed) break;
                    p = next;
                }
                Assert.That(p.x, Is.GreaterThan(10).And.LessThan(12));
            }
        }

        [Test]
        public void LandHoverOrdersDepartFromLegalOffsetsWhenCenterIsBlocked()
        {
            foreach (ushort id in new ushort[] { 217, 202 })
            {
                bool east = id == 217;
                var map = east ? ShoreMap(-3, 4, false) : ShoreMap(2, 6, true);
                var seat = CombatTestWorld.Seat(0, 3, 3, 201);
                seat.Loadout[1].UnitId = id;
                var setup = new MatchSetup { Seats = new[] { seat, CombatTestWorld.Seat(4, 4, 3, 201, troops: 0) } };
                using var world = new CombatTestWorld(map, setup, asset => asset.Weapon.Mode = WeaponMode.None);
                var unit = world.Units[1];
                float x = east ? 10.5f : 8.2f;
                world.Place(unit, x, 6);
                Assert.IsTrue(world.Catalog.TryGetById(id, out var def));
                Assert.IsTrue(UnitPlacement.At(ref world.Map, def, world.Pose(1).Position).Allowed);
                Assert.IsFalse(TraversalCell.Evaluate(ref world.Map, def, new int2(2, 1)).Allowed);
                Assert.IsTrue(TraversalCell.Departure(ref world.Map, def, world.Pose(1).Position).CanCross(east ? 0 : 2));
                world.Manager.SetComponentData(unit, new LandOrder { HasGoal = true, GoalCell = new int2(east ? 3 : 1, 1) });
                world.Step();
                Assert.Greater((world.Pose(1).Position.x - x) * (east ? 1 : -1), 0);
            }
        }

        delegate void UpdateDomain(ref MapBlueprintBlob map, ref Body body);

        [Test]
        public void EngineerDomainMatchesPlacementAtCanalWaterlineAndOnLegacyMap()
        {
            var update = (UpdateDomain)typeof(LandCombatSystem)
                .GetMethod("SetCoastalDomain", BindingFlags.NonPublic | BindingFlags.Static)
                .CreateDelegate(typeof(UpdateDomain));
            using var canal = MapBlueprintBlob.Create(
                CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint(), Allocator.Persistent);
            using var legacy = Shore(bake: false);
            var body = new Body { Def = Unit(106) };
            foreach (var p in new[] { new float2(149, 114), new float2(148, 114), new float2(147, 114),
                new float2(6, 6), new float2(14, 6) })
            {
                var blob = p.y == 114 ? canal : legacy;
                body.Pose.Position = p;
                var site = UnitPlacement.At(ref blob.Value, body.Def, p);
                Assert.IsTrue(site.Allowed);
                update(ref blob.Value, ref body);
                Assert.AreEqual(site.Space.Band, body.Def.Space.Band);
                Assert.AreEqual(p.x == 149 || p.x == 6 ? CombatDomain.SeaSurface : CombatDomain.Land,
                    body.Def.Identity.Domain);
            }
        }

        [Test]
        public void WadingLimitUsesLowestContactAndPreservesDryChassis()
        {
            using var shallow = Shore(2.5f);
            using var deep = Shore(2.5f - TerrainHeightField.Quantum);
            var p = new float2(6);
            Assert.IsTrue(UnitPlacement.At(ref shallow.Value, Unit(302), p).Allowed);
            Assert.IsFalse(UnitPlacement.At(ref deep.Value, Unit(302), p).Allowed);
            Assert.IsFalse(UnitPlacement.At(ref shallow.Value, Unit(111), p).Allowed);
        }

        [Test]
        public void KeelChecksBowAndClearanceOnSlopingBed()
        {
            using var blob = Shore(2, ramp: true);
            var ship = Unit(114);
            // 海床从 X=8 开始每米升半米。吃水和净空共需 .65 米，船头不能越过 X=8.7。
            var start = new UnitPose { Position = new float2(5, 6), HeadingRadians = math.PI * .5f };
            Assert.IsTrue(DomainMovement.Sweep(ref blob.Value, ship, start, new float2(6.9f, 6), start.HeadingRadians).Allowed);
            Assert.IsFalse(DomainMovement.Sweep(ref blob.Value, ship, start, new float2(7, 6), start.HeadingRadians).Allowed);
            Assert.IsFalse(UnitPlacement.At(ref blob.Value, ship, new float2(9, 6)).Allowed);
            Edge(ref blob.Value, ship, false);
        }

        [Test]
        public void BothCanalLandingsRemainOpenFromDeepWater()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            // 同一地图中段的平原和浅滩直接相邻，X=216 处没有登陆坡。
            foreach (ushort id in new ushort[] { 106, 203 })
            {
                Assert.IsFalse(TraversalCell.Evaluate(ref blob.Value, Unit(id), new int2(54, 45)).CanCross(2));
                Assert.AreEqual(PlacementBlock.Edge, UnitPlacement.Sweep(ref blob.Value, Unit(id),
                    new float2(218, 182), new float2(214, 182)).Reason);
            }
            foreach (ushort id in new ushort[] { 106, 203, 122 })
            for (int bank = 0; bank < 2; bank++)
            {
                float2 sea = new float2(184, 114), land = new float2(140, 114);
                if (bank == 1)
                {
                    sea = (float2)blob.Value.HeightField.Size - sea;
                    land = (float2)blob.Value.HeightField.Size - land;
                }
                var def = Unit(id);
                var site = UnitPlacement.Sweep(ref blob.Value, def, sea, land);
                Assert.IsTrue(site.Allowed, $"{id} {site.Reason} {site.BlockedAt}");
                Assert.AreEqual(4, site.BottomY, .0001f);
                Assert.IsTrue(TraversalCell.Evaluate(ref blob.Value, def,
                    bank == 0 ? new int2(37, 28) : new int2(86, 61)).CanCross(bank == 0 ? 2 : 0));
            }
        }

        [Test]
        public void LegacyShoreKeepsTierRules()
        {
            using var blob = Shore(bake: false);
            Edge(ref blob.Value, Unit(106), true);
            Edge(ref blob.Value, Unit(203), true);
        }
    }
}
