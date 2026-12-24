using System;
using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ContinuousBaselineAiTests
    {
        const int Width = 12, Height = 9;

        static CombatTestWorld Small(bool cliff = false, ushort actor = 111, bool ramp = false, bool channel = false)
        {
            var cells = new MapCell[Width * Height];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(channel && i % Width is >= 2 and <= 9 ? ElevationTier.Seabed :
                    cliff && i == 4 * Width + 5 ? ElevationTier.Plateau : ElevationTier.Plains,
                    ramp && i % Width == 3 ? RampDirection.PositiveX :
                    ramp && i % Width == 4 ? RampDirection.NegativeX : RampDirection.None);
            var map = new MapBlueprint(new int2(Width, Height), 4, new MapElevations(-11, -3, 3, 4, ramp ? 6 : 12),
                MapSymmetry.MirrorZ, cells, Array.Empty<int2>(), bakeCliffs: true);
            return new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 175, actor), CombatTestWorld.Funded(4, 10, 7)
            } });
        }

        static DoctrineContext Context(CombatTestWorld game, float2? position = null)
        {
            game.EnableAi(73, 0);
            var manager = game.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var c = new DoctrineContext
            {
                Manager = manager, Match = game.Match, Tick = 1, Orders = new DecisionOrders(),
                Seat = manager.GetBuffer<SeatState>(game.Match)[0],
                Map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint,
                Catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog,
                Profiles = manager.GetBuffer<TraversalProfile>(game.Match, true),
                Terrain = manager.GetBuffer<TraversalCell>(game.Match),
                Observation = new StrategicObservation { Influence = new StrategicInfluenceMap(game.Map.Size) },
                Movement = new(), AtlasOpening = AtlasOpeningVersion.Encounters
            };
            c.Commands = new DoctrineCommands(c);
            c.Routes = new TerrainRoutes(c.Map);
            var start = position ?? new float2(14, 18);
            game.Place(game.Units[1], start.x, start.y);
            c.Allies.Add(new FriendlyUnit
            {
                Entity = game.Units[1], Id = 2, Health = 280, Pose = game.Pose(1),
                Definition = c.Catalog.Value.GetByIndex(manager.GetComponentData<UnitIdentity>(game.Units[1]).CatalogIndex)
            });
            return c;
        }

        static UnitDefinitionBlob Unit(DoctrineContext c, ushort id)
        {
            Assert.IsTrue(c.Catalog.Value.TryGetById(id, out var def));
            return def;
        }

        [Test]
        public void SubmergedTeacherOrderTakesBypassWithoutSurfacing()
        {
            using var game = ContinuousDiveTests.World(.875f, true, armedBoat: true);
            var c = Context(game, new float2(26, 14));
            var boat = c.Allies[0];
            var goal = new float2(46, 14);
            Assert.IsFalse(UnitPlacement.Sweep(ref game.Map, boat.Definition, boat.Pose.Position, goal).Allowed);
            Assert.IsTrue(c.Routes.CanReach(c, boat, c.Cell(goal)));
            c.Observation.Search = c.Cell(goal);
            AtlasFrontCombat.Run(c);
            var order = c.Manager.GetComponentData<LandOrder>(boat.Entity);
            Assert.IsTrue(order.HasGoal && !order.FocusVisibleCore);
            Assert.AreEqual(c.Cell(goal), order.GoalCell);
            game.Step(15);
            Assert.Greater(game.Pose(1).Position.y, 14);
            Assert.IsFalse(game.Pose(1).Surfaced);
        }

        [Test]
        public void ClosedChannelKeepsPreviousOrderUntilExplicitSurface()
        {
            using var game = ContinuousDiveTests.World(.875f);
            var c = Context(game, new float2(18, 14));
            var boat = c.Allies[0];
            var goal = new float2(46, 14);
            var near = new float2(22, 14);
            Assert.IsTrue(c.Commands.MoveIfChanged(boat, c.Cell(near), AiObjectiveKind.Scout, near));
            Assert.IsFalse(c.Routes.CanReach(c, boat, c.Cell(goal)));
            for (int i = 0; i < 3; i++)
            {
                c.Tick += 15;
                Assert.IsFalse(c.Commands.MoveIfChanged(boat, c.Cell(goal), AiObjectiveKind.Assault, goal));
                Assert.IsTrue(c.Routes.RejectedDive(boat, c.Cell(goal), goal));
                Assert.AreEqual(AiObjectiveKind.Scout, c.Movement[boat.Id].Objective);
                Assert.AreEqual(1u, c.Movement[boat.Id].Tick);
            }
            Assert.IsFalse(c.Commands.MoveIfChanged(boat, c.Cell(near), AiObjectiveKind.Scout, near));
            Assert.AreEqual(1, game.Events.Length);
            Assert.AreEqual(near, c.Manager.GetComponentData<LandOrder>(boat.Entity).Destination);
            Assert.IsFalse(game.Pose(1).Surfaced);
            Assert.IsTrue(DiveOrders.TryChange(c.Manager, boat.Entity, 0, DiveAction.Surface));
            boat.Pose = game.Pose(1);
            boat.Definition.Identity.Domain = CombatDomain.SeaSurface;
            boat.Definition.Space.Band = HeightBand.SeaSurface;
            Assert.IsFalse(c.Routes.RejectedDive(boat, c.Cell(goal), goal));
            Assert.IsTrue(c.Routes.CanReach(c, boat, c.Cell(goal)));
            Assert.IsTrue(c.Commands.MoveIfChanged(boat, c.Cell(goal), AiObjectiveKind.Scout, goal));
            Assert.AreEqual(goal, c.Manager.GetComponentData<LandOrder>(boat.Entity).Destination);
            Assert.IsTrue(game.Pose(1).Surfaced);
        }

        [Test]
        public void TeacherFiltersRejectedReverseInNarrowStrait()
        {
            using var game = ContinuousDiveTests.Strait(false, armedBoat: true);
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            var c = Context(game, new float2(30, 22));
            var boat = c.Allies[0];
            var ahead = new float2(30, 26);
            var astern = new float2(30, 10);
            Assert.IsTrue(c.Commands.MoveIfChanged(boat, c.Cell(ahead), AiObjectiveKind.Defend, ahead));
            OnlyScout(c, c.Cell(astern));
            Assert.IsTrue(c.Routes.CanReach(c, boat, c.Cell(astern)), "连通格心不代表艇身有空间掉头");
            AtlasFrontCombat.Run(c);
            Assert.IsTrue(c.Routes.RejectedDive(boat, c.Cell(astern), astern));
            Assert.AreEqual(1, c.Manager.GetBuffer<AtlasTacticalDecision>(c.Match).Length);
            AtlasFrontCombat.Run(c);
            Assert.AreEqual(1, c.Manager.GetBuffer<AtlasTacticalDecision>(c.Match).Length);
            Assert.AreEqual(ahead, c.Manager.GetComponentData<LandOrder>(boat.Entity).Destination);
            Assert.AreEqual(AiObjectiveKind.Defend, c.Movement[boat.Id].Objective);
            Assert.IsFalse(c.Commands.MoveIfChanged(boat, c.Cell(ahead), AiObjectiveKind.Defend, ahead));
            Assert.AreEqual(1, game.Events.Length);
        }

        [Test]
        public void FailedDetourFiltersOriginalScoutGoalUntilBoatTurns()
        {
            using var game = ContinuousDiveTests.World(.875f, true, armedBoat: true);
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            var c = Context(game, new float2(18, 14));
            var boat = c.Allies[0];
            var nearby = boat;
            nearby.Id = 9;
            nearby.Seat = 1;
            nearby.Pose.Position.y -= 4;
            c.Allies.Add(nearby);
            var goal = new int2(11, 3);
            OnlyScout(c, goal);
            c.Movement[boat.Id] = new MoveProgress { Tick = c.Tick, Detour = true, Objective = AiObjectiveKind.Defend };
            var turn = c.Routes.Waypoint(c, boat, goal);
            Assert.AreNotEqual(goal, turn);
            // 模拟该艇姿态下已有的转向拒绝记录，原目标本身仍有可达航路。
            c.Routes.RejectDive(boat, turn, c.Center(turn));
            AtlasFrontCombat.Run(c);
            Assert.IsTrue(c.Routes.RejectedDive(boat, goal, c.Center(goal)));
            Assert.AreEqual(AiObjectiveKind.Defend, c.Movement[boat.Id].Objective);
            Assert.IsFalse(c.Manager.GetComponentData<LandOrder>(boat.Entity).HasGoal);
            Assert.IsEmpty(game.Events);
            Assert.AreEqual(1, c.Manager.GetBuffer<AtlasTacticalDecision>(c.Match).Length);
            AtlasFrontCombat.Run(c);
            Assert.AreEqual(1, c.Manager.GetBuffer<AtlasTacticalDecision>(c.Match).Length);
            boat.Pose.HeadingRadians = .1f;
            c.Allies[0] = boat;
            c.Manager.SetComponentData(boat.Entity, boat.Pose);
            AtlasFrontCombat.Run(c);
            Assert.AreEqual(1, game.Events.Length);
            Assert.IsTrue(c.Manager.GetComponentData<LandOrder>(boat.Entity).HasGoal);
        }

        static void OnlyScout(DoctrineContext c, int2 target)
        {
            var seen = c.Observation.Influence = new StrategicInfluenceMap(c.Map.Value.Size);
            c.Observation.Search = target;
            for (int i = 0; i < c.Map.Value.Cells.Length; i++)
            {
                int2 cell = new(i % c.Map.Value.Size.x, i / c.Map.Value.Size.x);
                if (math.any(cell != target)) seen.See(cell, c.Tick);
            }
        }

        [Test]
        public void TeacherGuidesColossusPastBothCanalCrests()
        {
            using var game = new CombatTestWorld(
                CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint(), new MatchSetup
                {
                    Seats = new[] { CombatTestWorld.Funded(0, 15, 73, 175, 122), CombatTestWorld.Funded(4, 108, 16) }
                });
            var c = Context(game, new float2(186, 114));
            var vehicle = c.Allies[0];
            foreach (bool rotated in new[] { false, true })
            {
                float2 Point(float x) => rotated ? (float2)game.Map.HeightField.Size - new float2(x, 114) : new float2(x, 114);
                vehicle.Pose.Position = Point(186);
                vehicle.Pose.HeadingRadians = (rotated ? 1 : -1) * math.PI * .5f;
                vehicle.Pose.Elevation = game.Map.Elevations.SeabedY + vehicle.Definition.Space.HalfHeight;
                vehicle.Definition.Identity.Domain = CombatDomain.Submerged;
                c.Allies[0] = vehicle;
                c.Manager.SetComponentData(vehicle.Entity, vehicle.Pose);
                var target = c.Cell(Point(142));
                OnlyScout(c, target);
                // 坡道标记不能替代实际通行边。
                int slot = c.Profiles[vehicle.Definition.Identity.CatalogIndex].Offset + target.y * game.Map.Size.x + target.x;
                var original = c.Terrain[slot];
                c.Terrain[slot] = default;
                Assert.IsFalse(c.Routes.TryLanding(c, vehicle, target, out _));
                c.Terrain[slot] = original;
                AtlasFrontCombat.Run(c);
                var order = c.Manager.GetComponentData<LandOrder>(vehicle.Entity);
                Assert.IsTrue(order.HasGoal && order.HasDestination && !order.FocusVisibleCore);
                Assert.AreEqual(Point(130), order.Destination, "近坡顶目标仍须越过矿心驶上干地");

                var mine = Unit(c, 107);
                var minePose = new UnitPose { Position = Point(138), Elevation = game.Map.Elevations.PlainsY + mine.Space.HalfHeight };
                c.KnownBuildings.Add(new AtlasFactoryExit.Obstacle(31, 0, mine, minePose, game.Map.CellSize));
                // 原来在坡脚横移时，车头先碰到深浅海床过渡。按真实朝向扫过，不能只看终点。
                var sideways = vehicle.Pose;
                sideways.HeadingRadians = rotated ? 0 : math.PI;
                var blocked = Point(186) + new float2(0, rotated ? 8 : -8);
                Assert.IsFalse(DomainMovement.Sweep(ref game.Map, vehicle.Definition, sideways,
                    blocked, sideways.HeadingRadians).Allowed);
                AtlasFrontCombat.Run(c);
                order = c.Manager.GetComponentData<LandOrder>(vehicle.Entity);
                Assert.IsTrue(order.HasDestination);
                Assert.AreEqual(Point(202), order.Destination, "换道前须先退出坡脚的浅水过渡区");

                // 仅步进这辆巨像的实际移动，按教师命令先在深水对准车道，再沿坡直行。
                var bodies = new NativeArray<Body>(2, Allocator.Temp);
                var grid = new SpatialGrid();
                try
                {
                    grid.Reset(game.Map.Size, 2, game.Map.CellSize, vehicle.Definition.ChassisRadius);
                    var body = new Body { Id = vehicle.Id, Def = vehicle.Definition, Pose = vehicle.Pose, Hp = 280 };
                    bodies[0] = body;
                    bodies[1] = new Body { Id = 31, Def = mine, Pose = minePose, Hp = 100 };
                    grid.Add(grid.Cell(body.Pose.Position), 0);
                    grid.Add(grid.Cell(minePose.Position), 1);
                    bool crossed = false, pastCrest = false;
                    for (int leg = 0; leg < 3; leg++)
                    {
                        float2 end = order.Destination;
                        for (int tick = 0; tick < 100 * MatchState.TickRate && math.any(body.Pose.Position != end); tick++)
                        {
                            body.StartPosition = body.Pose.Position;
                            body.StartHeading = body.Pose.HeadingRadians;
                            if (!LandMovement.Advance(ref game.Map, ref grid, bodies, 0, ref body, end))
                                Assert.Fail($"巨像在 {body.StartPosition} 受阻，目标为 {end}");
                            grid.Relocate(0, body.StartPosition, body.Pose.Position);
                            LandCombatSystem.SetCoastalDomain(ref game.Map, ref body);
                            bodies[0] = body;
                            crossed |= game.Map.HeightField.TryGetLandingRamp(body.Pose.Position, out _);
                            if (!pastCrest && crossed && math.abs(body.Pose.Position.x - Point(142).x) < .1f)
                            {
                                pastCrest = true;
                                Refresh();
                                Assert.AreEqual(end, order.Destination, "车尾尚未离坡时不得提前转向");
                            }
                        }
                        Assert.AreEqual(end, body.Pose.Position);
                        Refresh();
                        if (leg == 0)
                        {
                            Assert.IsTrue(order.HasDestination);
                            Assert.AreEqual(end.x, order.Destination.x);
                            Assert.AreEqual(8f, math.abs(order.Destination.y - minePose.Position.y));
                        }
                        if (leg == 1)
                        {
                            Assert.IsTrue(order.HasDestination);
                            Assert.AreEqual(Point(138).x, order.Destination.x);
                            Assert.AreEqual(end.y, order.Destination.y);
                        }
                    }
                    Assert.IsTrue(crossed && pastCrest);
                    Assert.AreEqual(target, order.GoalCell);
                    Assert.AreEqual(CombatDomain.Land, body.Def.Identity.Domain);
                    var axis = MovementFootprint.Axis(body.Pose.HeadingRadians);
                    foreach (int sign in new[] { -1, 1 })
                    {
                        var tip = body.Pose.Position + sign * MovementFootprint.For(body.Def).HalfLength * axis;
                        Assert.IsTrue(game.Map.HeightField.TryHeight(tip, out float height));
                        Assert.AreEqual(game.Map.Elevations.PlainsY, height, .0001f);
                    }

                    void Refresh()
                    {
                        vehicle.Pose = body.Pose;
                        vehicle.Definition = body.Def;
                        c.Allies[0] = vehicle;
                        c.Manager.SetComponentData(vehicle.Entity, vehicle.Pose);
                        AtlasFrontCombat.Run(c);
                        order = c.Manager.GetComponentData<LandOrder>(vehicle.Entity);
                    }
                }
                finally
                {
                    grid.Dispose();
                    bodies.Dispose();
                }
            }
        }

        [Test]
        public void DirectedSlopeUsesForwardTimeAndNeverReturnsUpOneWayEdge()
        {
            using var game = Small();
            var c = Context(game);
            var tank = c.Allies[0];
            int offset = c.Profiles[tank.Definition.Identity.CatalogIndex].Offset;
            var terrain = c.Terrain.AsNativeArray().GetSubArray(offset, Width * Height);
            for (int i = 0; i < terrain.Length; i++) terrain[i] = default;
            int start = 4 * Width + 3;
            var graph = new TraversalCell[Width * Height];
            // 向东一格要三份时间，向北再向东只要两份。东侧两格均无法返回出发点。
            graph[start].AllowTimed(0, 3);
            graph[start].AllowTimed(1, 1);
            graph[start + Width].AllowTimed(0, 1);
            graph[start + Width + 1].AllowTimed(3, .75f);
            graph[start + 1].AllowTimed(1, 1);
            terrain.CopyFrom(graph);
            var east = new int2(4, 4);
            var northEast = new int2(4, 5);
            Assert.IsTrue(c.Routes.CanReach(c, tank, east));
            Assert.IsTrue(c.Routes.TryNearest(c, tank, p => math.all(p == east) || math.all(p == northEast),
                out var goal));
            Assert.AreEqual(northEast, goal);
            var nearby = tank;
            nearby.Id = 3;
            nearby.Pose.Position = c.Center(new int2(2, 4));
            c.Allies.Add(nearby);
            Assert.AreEqual(new int2(3, 5), c.Routes.Waypoint(c, tank, east));
            using var costs = new NativeList<int>(Allocator.Temp);
            using var queue = new NativeList<int2>(Allocator.Temp);
            LandMovement.Integrate(ref game.Map, east, costs, 0, queue, terrain);
            Assert.AreEqual(176, costs[start]);
            tank.Pose.Position = c.Center(east);
            var origin = new int2(3, 4);
            Assert.IsFalse(c.Routes.CanReach(c, tank, origin));
            Assert.AreEqual(east, c.Routes.Resolve(c, tank, origin));
            LandMovement.Integrate(ref game.Map, origin, costs, terrain.Length, queue, terrain);
            Assert.AreEqual(-1, costs[terrain.Length + start + 1]);
        }

        [Test]
        public void FactoryChecksConnectedRingWithoutCachingOccupants()
        {
            using var game = Small();
            var c = Context(game);
            var tank = Unit(c, 111);
            var center = new float2(18);
            var line = new FriendlyUnit { Definition = Unit(c, 108), Id = 31, Pose = new UnitPose { Position = center } };
            var store = Unit(c, 172);
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != 2) continue;
                c.KnownBuildings.Add(new AtlasFactoryExit.Obstacle((uint)c.KnownBuildings.Count + 1, 0, store,
                    new UnitPose { Position = center + new float2(x, z) * (4f / 3) }, 4));
            }
            Assert.IsTrue(AtlasFactoryPolicy.CanLaunch(c, line, tank));
            Assert.IsTrue(AtlasFactoryPolicy.HasLandExit(c, 108, center));
            for (int i = 0; i < c.KnownBuildings.Count; i++)
            {
                var item = c.KnownBuildings[i];
                item.Seat = 4;
                c.KnownBuildings[i] = item;
            }
            Assert.IsFalse(AtlasFactoryPolicy.CanLaunch(c, line, tank));
            Assert.IsFalse(AtlasFactoryPolicy.HasLandExit(c, 108, center));
            Assert.IsTrue(AtlasFactoryExit.CanStart(ref game.Map, 108, center, tank));
            c.KnownBuildings.Clear();
            Assert.IsTrue(AtlasFactoryPolicy.CanLaunch(c, line, tank));
        }

        [Test]
        public void AnonymousBuildingsCannotBlockFactoryPlanning()
        {
            using var game = Small();
            var c = Context(game);
            var center = new float2(30, 18);
            var factory = Unit(c, 108);
            var building = Unit(c, 109);
            var signal = new Contact { Echo = new IntelEcho
                { Mask = IntelMask.Radar, Position = center, Domain = CombatDomain.Land } };
            signal.Identify(c, new OpticalUnit { Identity = building.Identity }, 100, 5, false);
            c.Observation.Contacts.Add(signal);
            c.IndexObservation();
            Assert.IsEmpty(c.KnownBuildings);
            Assert.IsTrue(c.CanPlace(factory, center));
            Assert.IsTrue(AtlasFactoryPolicy.HasLandExit(c, 108, center));
            signal.Echo.Mask = IntelMask.Optical;
            c.Observation.Contacts[0] = signal;
            c.IndexObservation();
            Assert.IsFalse(c.CanPlace(factory, center));
        }

        [Test]
        public void OnlyOwnUnpaidBlockedSiteIsDeferred()
        {
            using var game = Small();
            var c = Context(game);
            c.IndexObservation();
            var def = Unit(c, 109);
            var site = new float2(30, 18);
            var orders = game.Orders;
            orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Construction, UnitId = 109,
                Position = site, ExitBlocked = true });
            orders.Add(new WorkOrder { Id = 2, Kind = WorkKind.Construction, UnitId = 109,
                Position = site + new float2(4, 0), ExitBlocked = true, InvestedMass = 1 });
            orders.Add(new WorkOrder { Id = 3, Kind = WorkKind.Construction, UnitId = 109,
                Position = site + new float2(0, 4), ExitBlocked = true, SeatIndex = 4 });
            c.Observation.Budget = new AtlasFactionDoctrine.Budget(c);
            c.Budget.Prepare();
            Assert.AreEqual(WorkStatus.Canceled, orders[0].Status);
            Assert.AreEqual(WorkStatus.Active, orders[1].Status);
            Assert.AreEqual(WorkStatus.Active, orders[2].Status);
            Assert.IsFalse(c.CanPlace(def, site));
            Assert.IsTrue(c.CanPlace(def, orders[2].Position));
            c.Tick += 5 * MatchState.TickRate;
            Assert.IsTrue(c.CanPlace(def, site));
        }

        [Test]
        public void VisibleTargetBehindCliffNeedsReachableClearShot()
        {
            using var game = Small(true);
            var c = Context(game);
            var tank = c.Allies[0];
            var enemy = tank.Definition;
            var observed = new UnitPose { Position = new float2(26, 18), Elevation = tank.Pose.Elevation };
            var target = new Contact { Echo = new IntelEcho { Mask = IntelMask.Optical,
                Position = observed.Position, Domain = CombatDomain.Land } };
            target.Identify(c, new OpticalUnit { Identity = enemy.Identity }, 280, observed.Elevation, false);
            c.Observation.Contacts.Add(target);
            c.IndexObservation();
            Assert.Less(math.distance(tank.Pose.Position, observed.Position), tank.Definition.Weapon.Range);
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref game.Map, tank.Definition, tank.Pose,
                enemy, observed, IntelMask.Optical));
            AtlasFrontCombat.Run(c);
            var order = game.Manager.GetComponentData<LandOrder>(tank.Entity);
            Assert.IsTrue(order.HasGoal && order.HasDestination);
            Assert.AreNotEqual(c.Cell(observed.Position), order.GoalCell);
            Assert.IsTrue(c.Routes.CanReach(c, tank, order.GoalCell));
            Assert.AreEqual(c.Center(order.GoalCell), order.Destination);
            var pose = new UnitOccupancy(tank.Definition,
                UnitPlacement.At(ref game.Map, tank.Definition, order.Destination)).Pose;
            Assert.IsTrue(LandCombatSystem.CanAimAtVisibleTarget(ref game.Map, tank.Definition, pose,
                enemy, observed, IntelMask.Optical));
        }

        [Test]
        public void RadarFiringPositionIgnoresPrivateHeightAndIdentity()
        {
            using var game = Small(true);
            var c = Context(game);
            var tank = c.Allies[0];
            c.IndexObservation();
            var signal = new Contact { Echo = new IntelEcho { Mask = IntelMask.Radar,
                Domain = CombatDomain.Land, Position = new float2(26, 18), Velocity = new float2(.2f, 0) } };
            Assert.IsFalse(LandCombatSystem.CanAimAtEcho(ref game.Map, tank.Definition, tank.Pose, signal.Echo));
            Assert.IsTrue(AtlasFrontCombat.TryFiringPosition(c, tank, signal, out var goal, out var point));
            signal.Identify(c, new OpticalUnit { Identity = Unit(c, 114).Identity }, 1, -10, false);
            Assert.IsTrue(AtlasFrontCombat.TryFiringPosition(c, tank, signal, out var other, out var destination));
            Assert.AreEqual(goal, other);
            Assert.AreEqual(point, destination);
            var pose = new UnitOccupancy(tank.Definition, UnitPlacement.At(ref game.Map, tank.Definition, point)).Pose;
            Assert.IsTrue(LandCombatSystem.CanAimAtEcho(ref game.Map, tank.Definition, pose, signal.Echo));
        }

        [Test]
        public void UnfinishedFactoryKeepsItsOnlyExitButSitesGrantNoPassage()
        {
            using var game = Small();
            var c = Context(game);
            var center = new float2(22, 18);
            var factory = Unit(c, 108);
            var generator = Unit(c, 109);
            factory.Economy = default;
            c.Allies.Add(new FriendlyUnit { Id = 31, Definition = factory, IsSite = true,
                Pose = new UnitPose { Position = center } });
            c.IndexObservation();
            Assert.AreEqual(c.Seat.SeatIndex, c.KnownBuildings[0].Seat);
            Assert.IsFalse(DoctrinePlanning.TrafficScore(c, 108,
                BuildingGrid.At(108, center + new float2(4, 0), 4), out _, out _));
            // 与母厂分离的围墙只留东侧三格。第二座工地不能占住通道中央。
            for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
                if (math.max(math.abs(x), math.abs(y)) == 4 && !(x == 4 && math.abs(y) <= 1))
                    c.ReserveSite(generator, center + new float2(x, y) * (4f / 3));
            Assert.IsFalse(DoctrinePlanning.PreservesExits(c, generator, center + new float2(16f / 3, 0)));

            // 重建当前快照。紧贴已完工母厂的一圈在建仓库不能被当作本席可穿行建筑。
            c.KnownBuildings.Clear();
            c.Allies.Clear();
            var store = Unit(c, 172);
            store.Economy = default;
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
                if (math.max(math.abs(x), math.abs(y)) == 2)
                    c.Allies.Add(new FriendlyUnit { Id = (uint)c.Allies.Count + 40, Definition = store, IsSite = true,
                        Pose = new UnitPose { Position = center + new float2(x, y) * (4f / 3) } });
            c.IndexObservation();
            var line = new FriendlyUnit { Id = 31, Definition = factory, Pose = new UnitPose { Position = center } };
            Assert.IsFalse(AtlasFactoryPolicy.CanLaunch(c, line, Unit(c, 111)));
            Assert.IsTrue(c.KnownBuildings.TrueForAll(item => item.Seat == c.Seat.SeatIndex));
        }

        [Test]
        public void SiegeMechTurnsInPlaceButFixedWingCannotPivot()
        {
            using var game = Small(actor: 118);
            var c = Context(game);
            var mech = c.Allies[0];
            var rear = new float2(14, 6);
            var signal = new Contact { Echo = new IntelEcho { Position = rear,
                Domain = CombatDomain.Land, Mask = IntelMask.Radar } };
            c.Observation.Contacts.Add(signal);
            c.IndexObservation();
            Assert.IsFalse(AtlasFrontCombat.CanShoot(c, mech.Definition, mech.Pose, signal));
            Assert.IsTrue(AtlasFrontCombat.CanBringToBear(c, mech.Definition, mech.Pose, signal));
            AtlasFrontCombat.Run(c);
            var order = game.Manager.GetComponentData<LandOrder>(mech.Entity);
            Assert.IsTrue(order.HasGoal && order.HasDestination);
            Assert.AreEqual(c.Cell(mech.Pose.Position), order.GoalCell);
            Assert.AreEqual(mech.Pose.Position, order.Destination);

            var fighter = Unit(c, 105);
            var pose = new UnitOccupancy(fighter, UnitPlacement.At(ref game.Map, fighter, mech.Pose.Position)).Pose;
            var air = new Contact { Echo = new IntelEcho { Position = rear,
                Domain = CombatDomain.Air, Mask = IntelMask.Optical } };
            air.Identify(c, new OpticalUnit { Identity = fighter.Identity }, 100, pose.Elevation, false);
            Assert.IsFalse(AtlasFrontCombat.CanBringToBear(c, fighter, pose, air));
            pose.HeadingRadians = math.PI;
            Assert.IsTrue(AtlasFrontCombat.CanShoot(c, fighter, pose, air));

            // 坡上朝东和朝西均可站立，中途横过坡面会超过侧倾限制。
            using var slope = Small(actor: 118, ramp: true);
            var other = Context(slope);
            var uphill = other.Allies[0];
            uphill.Pose.HeadingRadians = math.PI * .5f;
            signal.Echo.Position = new float2(2, 18);
            var downhill = uphill.Pose;
            downhill.HeadingRadians = -math.PI * .5f;
            Assert.IsTrue(AtlasFrontCombat.CanShoot(other, uphill.Definition, downhill, signal));
            Assert.IsFalse(DomainMovement.Sweep(ref slope.Map, uphill.Definition, uphill.Pose,
                uphill.Pose.Position, downhill.HeadingRadians).Allowed);
            Assert.IsFalse(AtlasFrontCombat.CanBringToBear(other, uphill.Definition, uphill.Pose, signal));
        }

        [Test]
        public void FighterReentersForCloseRearContact()
        {
            foreach (float x in new[] { 14f, 15f })
            {
                using var game = Small(actor: 105);
                var c = Context(game);
                var fighter = c.Allies[0];
                var target = new Contact { Echo = new IntelEcho { Position = new float2(x, 16),
                    Domain = CombatDomain.Air, Mask = IntelMask.Optical } };
                target.Identify(c, new OpticalUnit { Identity = fighter.Definition.Identity }, 100,
                    fighter.Pose.Elevation, false);
                CheckReentry(c, fighter, target, new float2(x, 24));
            }
        }

        [Test]
        public void TorpedoBomberReentersFromInsideMinimumRange()
        {
            using var game = Small(actor: 136, channel: true);
            var c = Context(game);
            var bomber = c.Allies[0];
            var signal = new Contact { Echo = new IntelEcho { Position = new float2(14, 20),
                Domain = CombatDomain.SeaSurface, Mask = IntelMask.Radar } };
            Assert.Less(math.distance(bomber.Pose.Position, signal.Echo.Position), bomber.Definition.Weapon.MinRange);
            CheckReentry(c, bomber, signal, new float2(14, 33));
        }

        static void CheckReentry(DoctrineContext c, FriendlyUnit plane, Contact target, float2 expected)
        {
            c.Observation.Contacts.Add(target);
            c.IndexObservation();
            Assert.AreEqual(new float2(14, 18), plane.Pose.Position);
            Assert.AreEqual(0f, plane.Pose.HeadingRadians);
            Assert.IsFalse(AtlasFrontCombat.CanBringToBear(c, plane.Definition, plane.Pose, target));
            Assert.IsTrue(AtlasFrontCombat.TryFiringPosition(c, plane, target, out var cell, out var rally));
            Assert.AreEqual(expected, rally);
            Assert.AreEqual(c.Cell(rally), cell);
            Assert.Greater(rally.y - plane.Pose.Position.y, c.Map.Value.CellSize);
            var entry = rally - new float2(0, c.Map.Value.CellSize);
            var pass = UnitPlacement.Sweep(ref c.Map.Value, plane.Definition, rally, entry);
            Assert.IsTrue(pass.Allowed);
            var pose = new UnitPose { Position = entry, Elevation = pass.Center.y };
            Assert.IsFalse(AtlasFrontCombat.CanShoot(c, plane.Definition, pose, target));
            pose.HeadingRadians = math.PI;
            Assert.IsTrue(AtlasFrontCombat.CanShoot(c, plane.Definition, pose, target));
            AtlasFrontCombat.Run(c);
            var order = c.Manager.GetComponentData<LandOrder>(plane.Entity);
            Assert.IsTrue(order.HasGoal && order.HasDestination);
            Assert.AreEqual(rally, order.Destination);
            Assert.AreEqual(0f, c.Manager.GetComponentData<UnitPose>(plane.Entity).HeadingRadians);
        }

        [Test]
        public void CliffDetourUsesFinalLegForLimitedArc()
        {
            using var game = Small(true);
            var c = Context(game);
            var tank = c.Allies[0];
            // 合成窄射界且不能原地转身的底盘，只允许先南后东绕过崖角。
            tank.Definition.Weapon.HalfArcDegrees = 10;
            int offset = c.Profiles[tank.Definition.Identity.CatalogIndex].Offset;
            var graph = new TraversalCell[Width * Height];
            int start = 4 * Width + 3;
            graph[start].AllowTimed(3, 1);
            graph[start - Width].AllowTimed(0, 1);
            graph[start - Width + 1].AllowTimed(2, 1);
            c.Terrain.AsNativeArray().GetSubArray(offset, graph.Length).CopyFrom(graph);
            var signal = new Contact { Echo = new IntelEcho { Position = new float2(30, 14),
                Domain = CombatDomain.Land, Mask = IntelMask.Radar } };
            c.IndexObservation();
            Assert.IsTrue(AtlasFrontCombat.TryFiringPosition(c, tank, signal, out var goal, out var point));
            Assert.AreEqual(new int2(4, 3), goal);
            var pose = tank.Pose;
            pose.Position = point;
            pose.HeadingRadians = math.PI * .75f;
            Assert.IsFalse(AtlasFrontCombat.CanBringToBear(c, tank.Definition, pose, signal));
            pose.HeadingRadians = math.PI * .5f;
            Assert.IsTrue(AtlasFrontCombat.CanShoot(c, tank.Definition, pose, signal));
        }

        [Test]
        public void CrossfireCanalSixSeatsAvoidRepeatedRejections()
        {
            // 每席预置一座母厂和一辆轻型坦克，让短窗口覆盖排产、扩矿和前线移动。
            var roster = new ushort[] { 175, 106, 108, 111 };
            var setup = new MatchSetup { Seed = 73, Seats = new[]
            {
                CombatTestWorld.Funded(0, 15, 73, roster), CombatTestWorld.Funded(1, 28, 42, roster),
                CombatTestWorld.Funded(2, 15, 16, roster), CombatTestWorld.Funded(4, 108, 16, roster),
                CombatTestWorld.Funded(5, 95, 47, roster), CombatTestWorld.Funded(6, 108, 73, roster)
            } };
            using var game = new CombatTestWorld(
                CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint(), setup);
            Assert.IsTrue(game.Map.HeightField.IsCreated);
            game.EnableAi(73, 0, 1, 2, 4, 5, 6);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            game.Manager.AddBuffer<FactoryRetoolReceipt>(game.Match);
            var failures = new Dictionary<uint, int>();
            var withdrawals = new Dictionary<uint, int>();
            var blocked = new Dictionary<uint, int>();
            var canceled = new HashSet<uint>();
            int producing = 0, moving = 0;
            for (int tick = 1; tick <= 90; tick++)
            {
                game.StepAiFull();
                foreach (var receipt in game.Manager.GetBuffer<FactoryRetoolReceipt>(game.Match))
                {
                    uint factory = receipt.Command.FactorySimId;
                    if (receipt.Rejection == FactoryRetoolRejection.None)
                    {
                        failures.Remove(factory);
                        if (receipt.Order.Kind == WorkKind.Production && receipt.Order.Id != 0)
                            producing |= 1 << receipt.Order.SeatIndex;
                        continue;
                    }
                    failures.TryGetValue(factory, out int count);
                    failures[factory] = count + 1;
                    Assert.Less(failures[factory], 3, $"第 {tick} 刻母厂 {factory} 连续拒单，原因为 {receipt.Rejection}");
                }
                foreach (var order in game.Orders)
                {
                    if (order.Kind != WorkKind.Construction && order.Kind != WorkKind.Production) continue;
                    if (order.Status == WorkStatus.Canceled && !order.HasInvestment && canceled.Add(order.Id))
                    {
                        withdrawals.TryGetValue(order.ProducerId, out int count);
                        withdrawals[order.ProducerId] = count + 1;
                        Assert.Less(count + 1, 3, $"第 {tick} 刻生产者 {order.ProducerId} 重复撤销未投入的订单");
                    }
                    if (order.Status != WorkStatus.Active || !order.ExitBlocked)
                    {
                        blocked.Remove(order.Id);
                        if (order.Status == WorkStatus.Active && order.HasInvestment) withdrawals.Remove(order.ProducerId);
                        continue;
                    }
                    blocked.TryGetValue(order.Id, out int duration);
                    blocked[order.Id] = duration + 1;
                    Assert.Less(duration + 1, 45, $"第 {tick} 刻订单 {order.Id} 已连续三轮受阻");
                }
            }
            // 每席第 4 个预置单位是轻型坦克。只统计前线命令，工程兵原地停驻不能充数。
            foreach (var entry in game.Events)
                if (entry.EventKind == AiEventKind.ObjectiveAssigned && entry.ActorSimId <= 24 &&
                    entry.ActorSimId % 4 == 0) moving |= 1 << entry.SeatIndex;
            Assert.AreEqual(90u, game.State.Tick);
            Assert.IsTrue((producing & 7) != 0 && (producing & 112) != 0, "双方都应有母厂订单获受理");
            Assert.IsTrue((moving & 7) != 0 && (moving & 112) != 0, "双方都应有移动命令");
        }
    }
}
