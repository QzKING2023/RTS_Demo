using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.SpaceLab;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class MapReachabilityTests
    {
        static BlobAssetReference<UnitCatalogBlob> DefaultCatalog()
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try { return UnitCatalogBlob.Create(asset, Allocator.Persistent); }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }

        [TestCase((ushort)104, false, true)]
        [TestCase((ushort)120, false, false)]
        [TestCase((ushort)120, true, true)]
        public void BasinAccessAgreesWithActualArrival(ushort unitId, bool open, bool expected)
        {
            var source = DiveChannel.Create(open);
            // The fixture intentionally separates the two dry strips. Water must remain connected.
            Assert.That(MapValidator.Validate(source), Is.EqualTo(new[] { "Dry battlefield must form a single connected region." }));
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, unitId),
                CombatTestWorld.Seat(4, 8, 1, troops: 0)
            }, 9, 5, (x, z) => source[new int2(x, z)], unit =>
            {
                unit.Weapon = default;
                if (unit.UnitId == unitId) unit.Combat.MoveSpeed = 30;
            });
            Assert.That(world.Catalog.TryGetById(unitId, out var def));
            Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(6)));
            var report = MapReachability.Check(ref world.Map, def, world.Pose(1).Position, DiveChannel.Goal);
            string summary = report.Describe($"DiveChannel 9x5 open={open}", 0, "spawn");
            TestContext.WriteLine(summary);
            Assert.That(report.Reachable, Is.EqualTo(expected), summary);
            if (!expected)
            {
                Assert.That(report.Reason, Is.EqualTo(PlacementBlock.DiveBed));
                Assert.That(report.BlockedAt.x, Is.EqualTo(12.4f).Within(.001f));
                Assert.That(report.BlockedAt.y, Is.EqualTo(6));
                Assert.That(summary, Does.Contain("DiveChannel 9x5 open=False").And.Contain("seat 0")
                    .And.Contain("Unit ID 120").And.Contain("spawn").And.Contain("DiveBed"));
            }
            var goal = new float2(30, 6);
            world.Manager.SetComponentData(world.Units[1], new LandOrder
            {
                HasGoal = true, GoalCell = DiveChannel.Goal, HasDestination = true, Destination = goal
            });
            for (int i = 0; i < 72 && !world.Pose(1).Position.Equals(goal); i++) world.Step();
            TestContext.WriteLine($"Tick {world.State.Tick} at {world.Pose(1).Position}");
            Assert.That(world.State.Tick, Is.EqualTo(!expected ? 72 : open ? 45 : 24));
            Assert.That(world.Pose(1).Position, Is.EqualTo(expected ? goal : new float2(6)));
        }

        [Test]
        public void TemporaryExitOccupancyDoesNotHideStaticConnectivity()
        {
            var source = DiveChannel.Create(true);
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 120, 108),
                CombatTestWorld.Seat(4, 8, 1, troops: 0)
            }, 9, 5, (x, z) => source[new int2(x, z)], unit =>
            {
                StreamingEconomyTests.Quiet(unit);
                unit.Combat.BuildTime = .01f;
                unit.Combat.MassCost = unit.Combat.EnergyCost = 1;
            });
            Assert.That(world.Catalog.TryGetById(120, out var def));
            var exit = world.Pose(1).Position;
            var report = MapReachability.Check(ref world.Map, def, exit, DiveChannel.Goal,
                new[] { new UnitOccupancy(def, world.Pose(1)) });
            Assert.That(report.Reachable);
            Assert.That(report.StartOccupied);
            Assert.That(report.Describe("DiveChannel open", 0, "factory exit"), Does.Contain("occupied"));
            world.Manager.SetComponentData(world.Units[2], new UniversalFactoryState { BaseTier = TechTier.T3 });
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 3, NewOrderId = 1, ExitPosition = exit,
                TargetUnitId = 120
            });
            world.StepEconomy(3);
            Assert.That(world.Orders[0].Progress, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            world.Place(world.Units[1], 6, 14);
            report = MapReachability.Check(ref world.Map, def, exit, DiveChannel.Goal,
                new[] { new UnitOccupancy(def, world.Pose(1)) });
            Assert.That(report.Reachable);
            Assert.That(report.StartOccupied, Is.False);
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Manager.GetComponentData<UnitPose>(world.Find(5)).Position, Is.EqualTo(exit));
        }

        [TestCase(MapPreset.TwinStraits, 1)]
        [TestCase(MapPreset.SplitBasin, 1)]
        [TestCase(MapPreset.HighCliffs, 1)]
        [TestCase(MapPreset.TwinStraits, 4)]
        [TestCase(MapPreset.SplitBasin, 4)]
        [TestCase(MapPreset.HighCliffs, 4)]
        public void OfficialOpeningsAndMobileRostersCanLeaveTheirSpawns(MapPreset preset, int perTeam)
        {
            var config = MatchLaunchConfig.CreateDefault(perTeam, preset, 42);
            var source = config.BuildMap();
            Assert.That(MapValidator.Validate(source), Is.Empty);
            Assert.That(source.MassDeposits.Length, Is.EqualTo(perTeam == 1 ? 12 : 76));
            using var catalog = DefaultCatalog();
            var setup = config.BuildMatchSetup(source, catalog);
            byte[] seats = perTeam == 1 ? new byte[] { 0, 4 } : new byte[] { 0, 1, 2, 3, 4, 5, 6, 7 };
            Assert.That(setup.Seats.Select(s => s.SeatIndex), Is.EqualTo(seats));
            string label = $"{preset} {source.Size}, seed 42, {perTeam}v{perTeam}";
            CheckSpawns(source, setup, label + " opening", perTeam == 1 ? 2 : 6);
            foreach (var faction in new[] { Faction.Atlas, Faction.Lattice, Faction.Amalgam })
            {
                foreach (byte seat in seats) config.SetSeatFaction(seat, faction);
                setup = config.BuildMatchSetup(source, catalog);
                int mobiles = AddRoster(setup, catalog, faction, wideFirst: true);
                CheckSpawns(source, setup, label + " " + faction, mobiles * seats.Length);
            }
        }

        static int AddRoster(MatchSetup setup, BlobAssetReference<UnitCatalogBlob> catalog, Faction faction, bool wideFirst)
        {
            var mobiles = Mobiles(ref catalog.Value, faction);
            var extra = mobiles.Where(id => !id.IsCommandCore);
            if (wideFirst) extra = extra.OrderByDescending(id => catalog.Value.GetByIndex(id.CatalogIndex).ChassisRadius);
            for (int i = 0; i < setup.Seats.Length; i++)
                setup.Seats[i].Loadout = setup.Seats[i].Loadout.Concat(extra
                    .Select(id => new StartingUnit { UnitId = id.UnitId, Count = 1 })).ToArray();
            return mobiles.Count;
        }

        static List<UnitIdentity> Mobiles(ref UnitCatalogBlob catalog, Faction faction)
        {
            var result = new List<UnitIdentity>();
            for (int i = 0; i < catalog.Count; i++)
            {
                var id = catalog.GetByIndex(i).Identity;
                if (id.Faction == faction && !id.IsStructure) result.Add(id);
            }
            Assert.That(result.Count, Is.EqualTo(faction == Faction.Atlas ? 18 : faction == Faction.Lattice ? 10 : 9));
            return result;
        }

        static void CheckSpawns(MapBlueprint source, MatchSetup setup, string label, int expected)
        {
            using var world = new CombatTestWorld(source, setup);
            var checkedUnits = new HashSet<(byte, ushort)>();
            foreach (var entity in world.Units)
            {
                var id = world.Manager.GetComponentData<UnitIdentity>(entity);
                byte seat = world.Manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex;
                var pose = world.Manager.GetComponentData<UnitPose>(entity);
                if (id.IsStructure)
                {
                    Assert.That(id.UnitId, Is.EqualTo(201));
                    Assert.That(UnitPlacement.At(ref world.Map, world.Catalog.GetByIndex(id.CatalogIndex), pose.Position).Allowed);
                    continue;
                }
                Assert.That(checkedUnits.Add((seat, id.UnitId)));
                CheckAccess(world, source, entity, label, "spawn");
            }
            Assert.That(checkedUnits.Count, Is.EqualTo(expected), label);
            TestContext.WriteLine($"{label}: {checkedUnits.Count} mobile spawns");
        }

        static void CheckAccess(CombatTestWorld world, MapBlueprint source, Entity entity, string label, string kind)
        {
            var owner = world.Manager.GetComponentData<UnitSeatTeam>(entity);
            var id = world.Manager.GetComponentData<UnitIdentity>(entity);
            var def = world.Catalog.GetByIndex(id.CatalogIndex);
            if (id.IsMotherMass)
                def.ChassisRadius = MotherMassRules.Radius(world.Manager.GetComponentData<MotherMassState>(entity).CurrentMass);
            var pose = world.Manager.GetComponentData<UnitPose>(entity);
            bool acrossX = source.Symmetry != MapSymmetry.MirrorZ;
            int across = acrossX ? source.Size.x : source.Size.y;
            bool water = id.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged;
            bool dual = id.Hover || id.IsAmphibious;
            if (!water || dual) Require(new int2(across - 4, 2), ElevationTier.Plains);
            if (water || dual) Require(new int2(across / 2 + 2, (acrossX ? source.Size.y : source.Size.x) / 2),
                ElevationTier.Seabed);

            void Require(int2 goal, ElevationTier tier)
            {
                if (!acrossX) goal = goal.yx;
                if (owner.TeamIndex == 1) goal = MapSymmetryTransform.Apply(source.Symmetry, source.Size, goal);
                var report = MapReachability.Check(ref world.Map, def, pose.Position, goal);
                var message = report.Describe(label, owner.SeatIndex, kind);
                Assert.That(source[goal].Tier, Is.EqualTo(tier), message);
                Assert.That(report.Reachable, message);
                Assert.That(pose.Elevation, Is.EqualTo(UnitPlacement.At(ref world.Map, def, pose.Position).Center.y), message);
                Assert.That(math.distance(pose.Position, ((float2)goal + .5f) * source.CellSize), Is.GreaterThan(source.CellSize), message);
            }
        }

        [TestCase(MapPreset.TwinStraits, 1)]
        [TestCase(MapPreset.SplitBasin, 1)]
        [TestCase(MapPreset.HighCliffs, 1)]
        [TestCase(MapPreset.TwinStraits, 4)]
        [TestCase(MapPreset.SplitBasin, 4)]
        [TestCase(MapPreset.HighCliffs, 4)]
        public void CommittedShoreProductionExitsReachTheOperatingArea(MapPreset preset, int perTeam)
        {
            var config = MatchLaunchConfig.CreateDefault(perTeam, preset, 42);
            var source = config.BuildMap();
            using var catalog = DefaultCatalog();
            string label = $"{preset} {source.Size}, seed 42, {perTeam}v{perTeam}";
            int count = 0;
            foreach (var faction in new[] { Faction.Atlas, Faction.Lattice, Faction.Amalgam })
            {
                foreach (var seat in config.GetAiControlledSeatIndices()) config.SetSeatFaction(seat, faction);
                var setup = config.BuildMatchSetup(source, catalog);
                ushort producer = faction switch { Faction.Atlas => 108, Faction.Lattice => 208, _ => 301 };
                for (int i = 0; i < setup.Seats.Length; i++)
                {
                    ref var seat = ref setup.Seats[i];
                    seat.Anchor = Shore(source, seat, perTeam);
                    seat.StartingMass = seat.MassStorageCap = seat.StartingEnergy = seat.EnergyStorageCap = 50000;
                    if (producer != 301)
                        seat.Loadout = new[] { new StartingUnit { UnitId = producer, Count = 1 }, seat.Loadout[0] };
                }
                using var world = new CombatTestWorld(source, setup, unit =>
                {
                    unit.Weapon = default;
                    unit.Combat.MoveSpeed = 0;
                    unit.Combat.BuildTime = .01f;
                });
                var producers = world.Units.Where(e => world.Manager.GetComponentData<UnitIdentity>(e).UnitId == producer)
                    .ToDictionary(e => world.Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex);
                uint order = 0;
                foreach (var product in Mobiles(ref catalog.Value, faction).Where(id => id.UnitId != 101)
                    .OrderBy(id => id.IsCommandCore))
                {
                    var exits = new Dictionary<byte, float2>();
                    foreach (var seat in setup.Seats)
                    {
                        var actor = producers[seat.SeatIndex];
                        var start = world.Manager.GetComponentData<UnitPose>(actor).Position;
                        Assert.That(start, Is.EqualTo(((float2)seat.Anchor + .5f) * source.CellSize));
                        var exit = Exit(source, seat, product);
                        Assert.That(math.distance(start, exit), Is.LessThanOrEqualTo(12));
                        var def = world.Catalog.GetByIndex(product.CatalogIndex);
                        if (product.IsMotherMass) def.ChassisRadius = MotherMassRules.Radius(280);
                        var site = UnitPlacement.At(ref world.Map, def, exit);
                        Assert.That(site.Allowed, $"{label}, seat {seat.SeatIndex}, Unit ID {product.UnitId}, " +
                            $"exit from {producer} XZ {exit}: {site.Reason} at XZ {site.BlockedAt}");
                        exits.Add(seat.SeatIndex, exit);
                        QueueProduction(world, actor, seat.SeatIndex, product, exit, ++order);
                    }
                    uint first = world.State.NextSimId + 1;
                    world.StepFull();
                    string context = $"{label} producer {producer} product {product.UnitId}";
                    Assert.That(world.State.NextSimId, Is.EqualTo(first + exits.Count - 1), context);
                    for (uint i = first; i <= world.State.NextSimId; i++)
                    {
                        var entity = world.Find(i);
                        byte seat = world.Manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex;
                        Assert.That(world.Manager.GetComponentData<UnitIdentity>(entity).UnitId, Is.EqualTo(product.UnitId), context);
                        Assert.That(world.Manager.GetComponentData<UnitPose>(entity).Position, Is.EqualTo(exits[seat]), context);
                        exits.Remove(seat);
                        CheckAccess(world, source, entity, label, $"exit from {producer}");
                        count++;
                        world.Manager.DestroyEntity(entity);
                    }
                    Assert.That(exits, Is.Empty);
                }
            }
            Assert.That(count, Is.EqualTo(36 * 2 * perTeam), label);
            TestContext.WriteLine($"{label}: {count} committed production exits");
        }

        static int2 Shore(MapBlueprint source, SeatSetup seat, int perTeam)
        {
            bool acrossX = source.Symmetry != MapSymmetry.MirrorZ;
            int along = acrossX ? source.Size.y : source.Size.x;
            int2 Axis(int x, int z) => acrossX ? new int2(x, z) : new int2(z, x);
            int rim = 0;
            while (source[Axis(rim, along / 2)].Tier != ElevationTier.Shallows) rim++;
            int slot = seat.SeatIndex % 4;
            var cell = Axis(rim - 1, rim + 2 + (along - 2 * rim - 4) * slot / perTeam);
            return seat.TeamIndex == 0 ? cell : MapSymmetryTransform.Apply(source.Symmetry, source.Size, cell);
        }

        static float2 Exit(MapBlueprint source, SeatSetup seat, UnitIdentity product)
        {
            bool wet = product.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged;
            int depth = (wet ? 2 : -1) * (seat.TeamIndex == 0 ? 1 : -1);
            int2 Position(int lateral) => seat.Anchor + (source.Symmetry != MapSymmetry.MirrorZ ?
                new int2(depth, lateral) : new int2(lateral, depth));
            var cell = Position(1);
            if (source[cell].Ramp != RampDirection.None) cell = Position(-1);
            return ((float2)cell + .5f) * source.CellSize;
        }

        static void QueueProduction(CombatTestWorld world, Entity actor, byte seat, UnitIdentity product,
            float2 exit, uint order)
        {
            var manager = world.Manager;
            uint id = manager.GetComponentData<SimId>(actor).Value;
            switch (product.Faction)
            {
                case Faction.Atlas:
                    manager.SetComponentData(actor, new UniversalFactoryState { BaseTier = TechTier.Experimental });
                    manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
                    {
                        FactorySimId = id, NewOrderId = order,
                        ExitPosition = exit, TargetUnitId = product.UnitId
                    });
                    break;
                case Faction.Lattice:
                    manager.SetComponentData(actor, new WarGateState { Tier = TechTier.Experimental });
                    world.Orders.Add(new WorkOrder
                    {
                        Id = order, SeatIndex = seat, ProducerId = id, Kind = WorkKind.Production,
                        Position = exit, UnitId = product.UnitId
                    });
                    break;
                case Faction.Amalgam:
                    manager.SetComponentData(actor, new Health { Current = 600 });
                    manager.SetComponentData(actor, new MotherMassState
                        { CurrentMass = 600, CurrentTier = TechTier.Experimental, PeakTier = TechTier.Experimental });
                    manager.GetBuffer<AmalgamFissionCommand>(world.Match).Add(new AmalgamFissionCommand
                    {
                        MotherSimId = id, Sequence = order, UnitId = product.UnitId,
                        SpawnCell = (int2)(exit / world.Map.CellSize), SplitMass = 280
                    });
                    break;
            }
        }

        [TestCase(MapPreset.SplitBasin, 1, 4, 217, 150, 38)]
        [TestCase(MapPreset.HighCliffs, 1, 4, 217, 86, 126)]
        [TestCase(MapPreset.HighCliffs, 4, 2, 122, 150, 6)]
        public void CatalogOrderCanStrandAWideChassisOnAPlateau(MapPreset preset, int perTeam,
            int seat, int unitId, int x, int z)
        {
            var config = MatchLaunchConfig.CreateDefault(perTeam, preset, 42);
            var source = config.BuildMap();
            var faction = unitId == 217 ? Faction.Lattice : Faction.Atlas;
            foreach (byte index in config.GetAiControlledSeatIndices()) config.SetSeatFaction(index, faction);
            using var catalog = DefaultCatalog();
            foreach (bool wideFirst in new[] { false, true })
            {
                var setup = config.BuildMatchSetup(source, catalog);
                AddRoster(setup, catalog, faction, wideFirst);
                using var world = new CombatTestWorld(source, setup, unit =>
                {
                    unit.Weapon = default;
                    if (unit.UnitId != unitId) unit.Combat.MoveSpeed = 0;
                });
                var actor = world.Units.Single(e => world.Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex == seat &&
                    world.Manager.GetComponentData<UnitIdentity>(e).UnitId == unitId);
                var start = world.Manager.GetComponentData<UnitPose>(actor).Position;
                if (!wideFirst)
                {
                    Assert.That(start, Is.EqualTo(new float2(x, z)));
                    Assert.That(source[(int2)(start / source.CellSize)].Tier, Is.EqualTo(ElevationTier.Plateau));
                }
                // Clear nearby bodies before giving the order so no other unit can block the ramp.
                foreach (var e in world.Units)
                {
                    if (e == actor) continue;
                    if (world.Manager.GetComponentData<UnitIdentity>(e).IsCommandCore)
                        world.Place(e, 2 + 4 * world.Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex, 2);
                    else world.Manager.DestroyEntity(e);
                }
                var goal = preset == MapPreset.SplitBasin ? new int2(3, 2) :
                    seat == 4 ? new int2(2, 3) : new int2(2, 48);
                Assert.That(world.Catalog.TryGetById((ushort)unitId, out var def));
                var report = MapReachability.Check(ref world.Map, def, start, goal);
                TestContext.WriteLine(report.Describe($"{preset} {perTeam}v{perTeam} seed 42 wideFirst={wideFirst}", (byte)seat, "spawn"));
                Assert.That(report.Reason, Is.EqualTo(wideFirst ? PlacementBlock.None : PlacementBlock.Edge));
                // Confirm that it can leave for the local open plain with other bodies out of the way.
                var local = preset == MapPreset.SplitBasin ? new int2(34, 9) :
                    seat == 4 ? new int2(21, 29) : new int2(37, 6);
                Assert.That(source[local].Tier, Is.EqualTo(ElevationTier.Plains));
                Assert.That(MapReachability.Check(ref world.Map, def, start, local).Reachable, Is.EqualTo(wideFirst));
                world.Manager.SetComponentData(actor, new LandOrder { HasGoal = true, GoalCell = local });
                world.Step(480);
                var end = world.Manager.GetComponentData<UnitPose>(actor).Position;
                TestContext.WriteLine($"Tick {world.State.Tick}, XZ {end}");
                if (wideFirst) Assert.That((int2)(end / source.CellSize), Is.EqualTo(local));
                else Assert.That(source[(int2)(end / source.CellSize)].Tier, Is.EqualTo(ElevationTier.Plateau));
            }
        }
    }
}
