using System;
using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum ScenarioKind { Normal4v4, Growth, Static, March, Ramp, Dense, Mixed, Combat, Wreckage, Lattice }
    internal struct ScriptedOrders : IComponentData { public int Moved, CellCrossings, RampUnits, NearGoalUnits; }
    public sealed class DeploymentException : Exception
    {
        public DeploymentException(string message) : base(message) { }
    }

    public sealed class ScenarioDeployment
    {
        readonly ScenarioKind kind;
        readonly int count;
        readonly int[] weights;
        static readonly ushort[,] Types = { {111,114,104,105}, {214,203,204,205}, {311,303,310,309} };

        public ScenarioDeployment(ScenarioKind kind, int count, int[] weights)
        {
            this.kind = kind;
            this.count = count;
            this.weights = (int[])weights.Clone();
        }

        // Return true when explicit orders replace the opening production AI.
        public bool Apply(EntityManager manager, Entity match)
        {
            if (kind == ScenarioKind.Growth)
            {
                var macro = manager.GetComponentData<LargeMatchMacroConfig>(match);
                macro.TargetMobilesPerSeat = (count + 7) / 8;
                manager.SetComponentData(match, macro);
                return false;
            }
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var blueprint = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            ref var map = ref blueprint.Value;
            var state = manager.GetComponentData<MatchState>(match);
            using var seats = manager.GetBuffer<SeatState>(match).ToNativeArray(Allocator.Temp);
            var mobileCores = new int[2];
            var anchors = new int2[8];
            var occupied = new HashSet<int3>();
            using var query = manager.CreateEntityQuery(typeof(UnitPose), typeof(UnitIdentity), typeof(UnitSeatTeam));
            using var cores = query.ToEntityArray(Allocator.Temp);
            foreach (var entity in cores)
            {
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                if (!manager.GetComponentData<UnitIdentity>(entity).IsStructure) mobileCores[owner.TeamIndex]++;
                var cell = (int2)math.floor(manager.GetComponentData<UnitPose>(entity).Position / map.CellSize);
                anchors[owner.SeatIndex] = cell;
                occupied.Add(new int3(cell,0));
            }

            using var commands = new EntityCommandBuffer(Allocator.Temp);
            bool acrossX = map.Symmetry != MapSymmetry.MirrorZ;
            int axis = acrossX ? 0 : 1;
            int half = map.Size[axis] / 2;
            for (int team = 0; team < 2; team++)
            {
                int first = team * 4;
                int direction = team == 0 ? 1 : -1;
                int2 Point(int x, int y) => acrossX ? new int2(x,y) : new int2(y,x);
                int2 front = Point(half - direction, 6);
                int2 rally = Point(half - direction * 7, 6);
                var cells = new List<int2>();
                int2 ramp = new int2(-1);
                for (int i = 0; i < map.Cells.Length; i++)
                {
                    int2 c = new int2(i % map.Size.x, i / map.Size.x);
                    if ((c[axis] < half) != (team == 0)) continue;
                    var tile = map.Cells[i];
                    if (tile.Ramp != RampDirection.None && tile.Tier == ElevationTier.Plains)
                        ramp = c - Point(direction, 0);
                    if (tile.Tier == ElevationTier.Plateau || tile.Ramp != RampDirection.None) continue;
                    if (kind != ScenarioKind.Combat && math.abs(c[axis] + .5f - half) < 4) continue;
                    cells.Add(c);
                }
                if (kind == ScenarioKind.Ramp && math.any(ramp < 0)) throw new DeploymentException("No land ramp");
                int lattice = -1;
                for (int i = first; i < first + 4; i++)
                    if (seats[i].Faction == Faction.Lattice) lattice = i;
                if (kind == ScenarioKind.Lattice && lattice < 0) throw new DeploymentException("Each side needs a Lattice seat");
                var origin = kind switch
                {
                    ScenarioKind.Combat => front,
                    ScenarioKind.Lattice => anchors[lattice],
                    ScenarioKind.Dense => rally,
                    _ => Point(half - direction * (half - 7), map.Size[1-axis] / 2)
                };
                var sorted = cells.OrderBy(c => math.distancesq(c,origin)).ToArray();
                int remaining = count / 2 + (team == 0 ? count % 2 : 0) - mobileCores[team];
                int total = weights.Sum();
                int cumulative = 0, prior = 0;
                int[] targets = new int[4];
                for (int d = 0; d < 4; d++)
                {
                    cumulative += weights[d];
                    int end = (int)((long)cumulative * remaining / total);
                    targets[d] = end - prior;
                    prior = end;
                }

                // Reserve complete cells for a single movement plane. Every footprint stays
                // strictly inside its cell, including at boundaries with occupied core cells.
                foreach (CombatDomain? domain in new CombatDomain?[] { null, CombatDomain.Submerged,
                    CombatDomain.SeaSurface, CombatDomain.Air, CombatDomain.Land })
                {
                    // Relays and wreckage use land footprints but do not count toward the mobile quota.
                    bool support = !domain.HasValue;
                    var plane = domain ?? CombatDomain.Land;
                    int requested = !support ? targets[(int)plane] : kind == ScenarioKind.Lattice ? 96 :
                        kind == ScenarioKind.Wreckage ? math.max(250,count / 8) : 0;
                    int placed = 0;
                    foreach (int2 cell in sorted)
                    {
                        if (placed == requested) break;
                        var key = new int3(cell, plane is CombatDomain.Submerged or CombatDomain.Air ? (int)plane : 0);
                        if (occupied.Contains(key)) continue;
                        var tile = map.Cells[cell.y * map.Size.x + cell.x];
                        if ((plane == CombatDomain.Land && tile.Tier == ElevationTier.Seabed) ||
                            (plane == CombatDomain.SeaSurface && tile.Tier > ElevationTier.Shallows) ||
                            (plane == CombatDomain.Submerged && tile.Tier != ElevationTier.Seabed)) continue;
                        // Lead the assault with catalog heavy breachers, followed by T1 reserves.
                        bool heavy = plane == CombatDomain.Land && kind == ScenarioKind.Combat && placed < math.min(1200,requested / 2);
                        int side = plane == CombatDomain.Land && !heavy ? 3 : 2;
                        for (int j = 0; j < side * side && placed < requested; j++)
                        {
                            var seat = seats[support && kind == ScenarioKind.Lattice ? lattice : first + placed % 4];
                            ushort type = support && kind == ScenarioKind.Lattice ? (ushort)213 : Types[(int)seat.Faction,(int)plane];
                            if (heavy && seat.Faction != Faction.Amalgam)
                                type = seat.Faction == Faction.Atlas ? (ushort)(placed % 20 == 0 ? 113 : 118) : (ushort)216;
                            if (!catalog.Value.TryGetById(type,out var def)) throw new DeploymentException($"Missing unit {type}");
                            float2 position = ((float2)cell + (new float2(j % side,j / side) + .5f) / side) * map.CellSize;
                            if (2 * def.ChassisRadius >= map.CellSize / side ||
                                !DomainMovement.CanPlace(ref map,position,def.ChassisRadius,def.Identity,out float y)) continue;
                            occupied.Add(key);
                            var pose = new UnitPose { Position = position, Elevation = y };
                            var owner = new UnitSeatTeam { SeatIndex = seat.SeatIndex, TeamIndex = seat.TeamIndex };
                            var unit = SimulationUnitFactory.Create(commands,def,pose,owner,++state.NextSimId);
                            if (support && kind == ScenarioKind.Wreckage)
                            {
                                commands.RemoveComponent<Health>(unit);
                                commands.RemoveComponent<TeamIntel>(unit);
                                commands.AddComponent(unit,new Wreckage { MassValue = def.Combat.MassCost * def.WreckageFraction });
                            }
                            if (!support && kind is ScenarioKind.March or ScenarioKind.Ramp or ScenarioKind.Dense or ScenarioKind.Combat)
                            {
                                var goal = kind == ScenarioKind.Ramp ? ramp : kind == ScenarioKind.Combat ? front + Point(direction,0)
                                    : kind == ScenarioKind.March ? rally + Point(0, map.Size[1-axis] - 13) : rally;
                                if (plane is CombatDomain.SeaSurface or CombatDomain.Submerged) goal = Point(goal[axis], map.Size[1-axis]/2);
                                if (!DomainMovement.CanOccupy(ref map,goal,def.Identity.Domain,def.Identity.Hover))
                                    throw new DeploymentException($"Invalid goal for {def.Identity.Domain}");
                                commands.SetComponent(unit,new LandOrder { HasGoal = true, GoalCell = goal });
                            }
                            placed++;
                        }
                    }
                    if (placed != requested) throw new DeploymentException($"Team {team}, {plane} capacity {placed} < {requested}");
                }
            }
            commands.Playback(manager);
            manager.SetComponentData(match,state);
            manager.AddComponent<ScriptedOrders>(match);
            return true;
        }
    }
}
