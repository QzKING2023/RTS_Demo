using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public interface IFactionDoctrine
    {
        Faction Faction { get; }
        void Apply(in StrategicPlan plan, DoctrineContext context);
    }
    public sealed class FactionDoctrineRegistry
    {
        readonly Dictionary<Faction,IFactionDoctrine> doctrines = new();
        readonly Dictionary<Faction,System.Func<DoctrineContext,SeatBudget>> budgets = new();

        internal void Register(IFactionDoctrine doctrine, System.Func<DoctrineContext,SeatBudget> createBudget)
        {
            Register(doctrine);
            budgets[doctrine.Faction] = createBudget;
        }

        internal void Prepare(DoctrineContext context)
        {
            context.Observation.Budget = budgets[context.Seat.Faction](context);
            context.Budget.Prepare();
        }

        public void Register(IFactionDoctrine doctrine) => doctrines[doctrine.Faction] = doctrine;
        public bool TryGet(Faction faction,out IFactionDoctrine doctrine) => doctrines.TryGetValue(faction,out doctrine);
    }
    public struct FriendlyUnit
    {
        internal Entity Entity;
        public uint Id;
        public UnitDefinitionBlob Definition;
        public UnitPose Pose;
        public float Health;
        public byte Seat;
        public bool IsSite;
    }
    internal struct MoveProgress
    {
        internal float2 Position;
        internal uint Tick;
        internal AiObjectiveKind Objective;
        internal bool Detour, ToDeposit;
    }

    internal sealed class DecisionOrders
    {
        internal readonly List<int> Active = new();
        int ordersRead, retoolsRead;
        uint maximum;

        internal void Reset()
        {
            Active.Clear();
            ordersRead = retoolsRead = 0;
            maximum = 0;
        }

        internal void Reserve(uint orderId) => maximum = math.max(maximum, orderId);

        internal void Refresh(DynamicBuffer<WorkOrder> orders)
        {
            while (ordersRead < orders.Length)
            {
                int index = ordersRead++;
                var order = orders[index];
                Reserve(order.Id);
                if (order.Status <= WorkStatus.Paused) Active.Add(index);
            }
        }

        internal uint NextId(DoctrineContext c)
        {
            Refresh(c.Manager.GetBuffer<WorkOrder>(c.Match));
            var retools = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            while (retoolsRead < retools.Length)
                Reserve(retools[retoolsRead++].NewOrderId);
            return checked(maximum + 1);
        }
    }

    public sealed class DoctrineContext
    {
        internal AtlasProductionBinding Production;
        internal bool ProductionDue;
        internal AtlasScheduleBinding Schedule;
        internal AtlasColossusBinding Colossus;
        internal bool DirectColossus(ushort unitId) => Colossus != null && unitId == AtlasColossusFactory.UnitId;
        internal AtlasEconomyBinding EconomyDecision;
        internal AtlasBaseBinding BaseDecision;
        internal EntityManager Manager;
        internal Entity Match;
        internal Dictionary<uint,MoveProgress> Movement;
        public BlobAssetReference<UnitCatalogBlob> Catalog;
        public BlobAssetReference<MapBlueprintBlob> Map;
        public SeatState Seat;
        public uint Tick, Seed;
        public AtlasSeatProfile AtlasProfile;
        internal uint SearchSeed => math.hash(new uint2(Seed, Seat.SeatIndex));
        public StrategicObservation Observation;
        public readonly List<FriendlyUnit> Allies = new();
        public readonly List<(uint id,int2 cell,float2 position)> Wrecks = new();
        public DoctrineCommands Commands { get; internal set; }
        public int2 Cell(float2 pos) => (int2)math.floor(pos / Map.Value.CellSize);
        public float2 Center(int2 cell) => ((float2)cell + .5f) * Map.Value.CellSize;
        public UniversalFactoryState Factory(FriendlyUnit u) => Manager.GetComponentData<UniversalFactoryState>(u.Entity);
        public WorkAssignment Assignment(FriendlyUnit u) => Manager.GetComponentData<WorkAssignment>(u.Entity);
        internal readonly List<AtlasFactoryExit.Obstacle> KnownBuildings = new();
        internal readonly HashSet<uint> UnfinishedBuildings = new();

        void RememberBuilding(uint id, byte seat, UnitDefinitionBlob def, UnitPose pose)
        {
            var item = new AtlasFactoryExit.Obstacle(id, seat, def, pose, Map.Value.CellSize);
            if (item.Box.Side == 0) return;
            KnownBuildings.Add(item);
            existingExits?.Clear();
        }

        // 每个席位每次决策都有独立的上下文，只记放置候选建筑前的出口。
        Dictionary<(int line, ushort product), bool> existingExits;
        byte[] exitSnapshot;

        void CheckExitSnapshot(NativeList<AtlasFactoryExit.Obstacle> buildings)
        {
            // KnownBuildings 也允许直接改写元素。首次查询前比较完整内容，包括占地和碰撞体。
            // HasBuildingExit 会重置并改写临时列表的 Group，因此只在第一次查询前取快照。
            var bytes = MemoryMarshal.AsBytes(buildings.AsArray().AsReadOnlySpan());
            existingExits ??= new();
            if (existingExits.Count != 0 && bytes.SequenceEqual(exitSnapshot)) return;
            existingExits.Clear();
            exitSnapshot = bytes.ToArray();
        }

        internal bool PreservesFactoryExits(AtlasFactoryExit.Obstacle candidate)
        {
            using var snapshot = new NativeList<AtlasFactoryExit.Obstacle>(KnownBuildings.Count + 1, Allocator.Temp);
            foreach (var item in KnownBuildings) snapshot.Add(item);
            bool checkedSnapshot = false;
            for (int i = 0; i < KnownBuildings.Count; i++)
            {
                var line = KnownBuildings[i];
                if (line.Seat != Seat.SeatIndex || line.Type is not (108 or 175) ||
                    DoctrinePlanning.Gap(candidate.Box, line.Box) > 15) continue;
                if (!checkedSnapshot)
                {
                    CheckExitSnapshot(snapshot);
                    checkedSnapshot = true;
                }
                bool Exit(ushort id) => Catalog.Value.TryGetById(id, out var unit) &&
                    AtlasFactoryExit.HasBuildingExit(ref Map.Value, snapshot, i, unit);
                bool Before(ushort id)
                {
                    if (!existingExits.TryGetValue((i, id), out bool open))
                    {
                        open = Exit(id);
                        existingExits.Add((i, id), open);
                    }
                    return open;
                }
                ushort representative = (ushort)(line.Type == 175 ? 106 : 118);
                bool land = Before(representative);
                if (!land && line.Type == 108)
                {
                    representative = 102;
                    land = Before(representative);
                    if (!land)
                    {
                        representative = 111;
                        land = Before(representative);
                    }
                }
                bool continuous = Map.Value.HeightField.IsCreated && line.Type == 108;
                bool engineerExit = continuous && Before(106);
                bool naval = (!land || continuous) && line.Type == 108 && Before(114);
                bool air = (!land || continuous) && line.Type == 108 && Before(105) && Before(128);
                snapshot.Add(candidate);
                if (engineerExit && !Exit(106) || land && !Exit(representative) || naval && !Exit(114) ||
                    air && (!Exit(105) || !Exit(128)))
                    return false;
                snapshot.RemoveAt(snapshot.Length - 1);
            }
            return true;
        }

        internal bool CanCross(UnitDefinitionBlob product, int2 cell, int2 next)
        {
            if (product.Identity.Domain != CombatDomain.Land) return !Structures.Contains(next);
            var edge = new BuildingClearance(cell, next, Map.Value.CellSize, product.ChassisRadius);
            foreach (var building in KnownBuildings) edge.Include(building.Box);
            return edge.Opening(ref Map.Value, product, out _);
        }

        internal readonly HashSet<int2> Structures = new();
        internal readonly HashSet<ushort> OwnedTypes = new();
        readonly HashSet<byte> alliedSeats = new();
        readonly HashSet<ushort> pendingTypes = new();
        readonly Dictionary<uint,int> activeOrders = new();
        internal readonly HashSet<(byte seat, uint order)> Assigned = new();
        readonly Dictionary<int2,List<Footprint>> footprints = new();
        internal TerrainRoutes Routes;
        internal FieldDispatch Field;
        internal DynamicBuffer<TraversalProfile> Profiles;
        internal DynamicBuffer<TraversalCell> Terrain;
        internal DecisionOrders Orders;
        public AtlasOpeningVersion AtlasOpening { get; internal set; }
        internal SeatBudget Budget => Observation.Budget;
        internal Dictionary<Entity,EnergyConsumer> PowerChanges;
        internal bool Large;
        internal LargeMatchMacroConfig Macro;
        internal uint AssaultTick;
        internal bool Endgame => Large && AssaultTick!=0 && Tick-AssaultTick>=80*MatchState.TickRate;
        internal int ProductionLimit => Macro.TargetMobilesPerSeat+(Endgame?64:12);
        internal uint FocusCoreId = uint.MaxValue;
        internal int2 FocusCoreCell;
        int2? assaultLane;

        internal int2 AssaultLane()
        {
            if(assaultLane.HasValue) return assaultLane.Value;
            if (Endgame)
            {
                if (FocusCoreId != uint.MaxValue) return FocusCoreCell;
                // All four seats share team intel. Sweep unvisited mirrored sectors, then fog-of-war search.
                foreach (var ally in Allies)
                    if (ally.Definition.Identity.IsCommandCore)
                    {
                        var sector = MapSymmetryTransform.Apply(Map.Value.Symmetry,Map.Value.Size,Cell(ally.Pose.Position));
                        if (!Observation.Influence.Visible(sector, Tick))
                        {
                            assaultLane = sector;
                            return sector;
                        }
                    }
                assaultLane = Observation.Search;
                return assaultLane.Value;
            }
            var mirror=MapSymmetryTransform.Apply(Map.Value.Symmetry,Map.Value.Size,Observation.Home);
            var goal=mirror;
            float best=float.PositiveInfinity;
            foreach(var contact in Observation.Contacts)
            {
                if(!contact.Core || contact.Health<=0 || (contact.Echo.Mask & IntelMask.Optical)==0) continue;
                var cell=Cell(contact.Echo.Position);
                float distance=math.distancesq((float2)cell,mirror);
                if(distance<best) { best=distance; goal=cell; }
            }
            if(float.IsPositiveInfinity(best) && Observation.Influence.Visible(mirror,Tick))
                goal=Observation.Search;
            assaultLane=goal;
            return goal;
        }
        internal int MobileCount;
        internal uint HomeCoreId;
        readonly Dictionary<byte,FriendlyUnit> homeCores=new();

        internal bool InExpansionArea(int2 cell)
        {
            if(!homeCores.TryGetValue(Seat.SeatIndex,out var home)) return false;
            float distance=math.distancesq(Center(cell),home.Pose.Position);
            foreach(var pair in homeCores)
            {
                if(pair.Key==Seat.SeatIndex) continue;
                float other=math.distancesq(Center(cell),pair.Value.Pose.Position);
                if(other<distance || other==distance && pair.Key<Seat.SeatIndex) return false;
            }
            return true;
        }
        readonly Dictionary<ushort,int> plannedCounts=new();
        int indexedOrders;

        internal int Planned(ushort id)
        {
            IndexOrders();
            return plannedCounts.TryGetValue(id,out var count)?count:0;
        }

        void CountProduct(ushort id)
        {
            plannedCounts.TryGetValue(id,out var count);
            plannedCounts[id]=count+1;
        }

        internal int2? Expansion(FriendlyUnit builder,ushort extractor)
        {
            if(!Catalog.Value.TryGetById(extractor,out var def)) return null;
            float best=float.PositiveInfinity;
            int2? result=null;
            foreach(var cell in Observation.Deposits)
            {
                float distance=math.distancesq(builder.Pose.Position,Center(cell));
                if(distance>=best || !InExpansionArea(cell) || !Free(def,Center(cell),ignoreActor:builder.Id)) continue;
                if(builder.Definition.Identity.IsStructure && distance>math.pow(builder.Definition.Economy.WorkRange,2)) continue;
                result=cell;
                best=distance;
            }
            return result;
        }

        internal void Maneuver(FriendlyUnit unit,StrategicPlan plan)
        {
            bool staging=AssaultTick==0 || Tick-AssaultTick<75*MatchState.TickRate && unit.Id%2!=0;
            int2 goal;
            if(staging)
            {
                int across=Map.Value.Symmetry==MapSymmetry.MirrorZ?1:0;
                goal=Observation.Home;
                int inward=goal[across]<Map.Value.Size[across]/2?1:-1;
                var domain=unit.Definition.Identity.Domain;
                bool naval=domain==CombatDomain.SeaSurface || domain==CombatDomain.Submerged;
                goal[across]=naval ? Map.Value.Size[across]/2 : goal[across]+inward*3;
                goal[1-across]+=(unit.Id%2==0?2:-2);
                goal=math.clamp(goal,new int2(1),Map.Value.Size-2);
            }
            else goal=AssaultLane();
            goal=DoctrinePlanning.ReachableGoal(this,unit,goal);
            var prior=Manager.GetComponentData<LandOrder>(unit.Entity);
            if(prior.HasGoal && math.all(prior.GoalCell==goal)) return;
            Commands.Move(unit,goal,staging?AiObjectiveKind.Defend:AiObjectiveKind.Assault);
        }
        float maxRadius;

        struct Footprint
        {
            public UnitOccupancy Body;
            public uint Actor, Order;
            public bool Structure;
        }

        void IndexFootprint(UnitOccupancy body,uint actor=0,uint order=0,bool structure=false)
        {
            var cell=Cell(body.Pose.Position);
            if(!footprints.TryGetValue(cell,out var bucket)) footprints.Add(cell,bucket=new());
            bucket.Add(new Footprint {Body=body, Actor=actor, Order=order, Structure=structure});
            maxRadius=math.max(maxRadius,body.Radius);
        }

        internal void ReserveSite(UnitDefinitionBlob product, float2 position, uint order = 0)
        {
            var site = UnitPlacement.At(ref Map.Value, product, position);
            if (!site.Allowed) return;
            IndexFootprint(new UnitOccupancy(product, site), order:order);
            if (product.Identity.IsStructure)
                RememberBuilding(0, Seat.SeatIndex, product,
                    new UnitPose { Position = site.Center.xz, Elevation = site.Center.y });
        }

        internal void IndexObservation()
        {
            foreach(var u in Allies)
            {
                var identity=u.Definition.Identity;
                alliedSeats.Add(u.Seat);
                // Shared vision includes allied bodies, not their future construction sites or exits.
                if (!Large && (!AtlasOpening.IsSupported() || u.Seat == Seat.SeatIndex) &&
                    u.Definition.Economy.BuildPower > 0)
                {
                    var assignment = Assignment(u);
                    if (assignment.OrderId != 0) Assigned.Add((u.Seat, assignment.OrderId));
                }
                // Allies are SimId-sorted. Later sub-cores and splits do not move sector boundaries.
                if(Large && identity.IsCommandCore && !homeCores.ContainsKey(u.Seat))
                {
                    homeCores.Add(u.Seat,u);
                    if(u.Seat==Seat.SeatIndex) HomeCoreId=u.Id;
                }
                if(u.Seat==Seat.SeatIndex && !u.IsSite)
                {
                    OwnedTypes.Add(identity.UnitId);
                    CountProduct(identity.UnitId);
                    if (!identity.IsStructure) MobileCount++;
                }
                if (identity.IsStructure)
                {
                    Structures.Add(Cell(u.Pose.Position));
                    RememberBuilding(u.Id, u.Seat, u.Definition, u.Pose);
                    if (u.IsSite) UnfinishedBuildings.Add(u.Id);
                }
                IndexFootprint(new UnitOccupancy(u.Definition, u.Pose), actor:u.Id, structure:identity.IsStructure);
            }
            foreach(var contact in Observation.Contacts)
            {
                if((contact.Echo.Mask & IntelMask.Optical)==0) continue;
                if (contact.Structure)
                {
                    Structures.Add(Cell(contact.Echo.Position));
                    if (contact.Domain != CombatDomain.Air && contact.Health > 0)
                        RememberBuilding(0, byte.MaxValue, Catalog.Value.GetByIndex(contact.CatalogIndex), contact.Occupancy.Pose);
                }
                IndexFootprint(contact.Occupancy, structure:contact.Structure);
            }
        }

        // Commands append orders during the decision. Power management only toggles active/paused.
        void IndexOrders()
        {
            var orders=Manager.GetBuffer<WorkOrder>(Match);
            Orders.Refresh(orders);
            while(indexedOrders<Orders.Active.Count)
            {
                int index=Orders.Active[indexedOrders++];
                var o=orders[index];
                if (o.Status > WorkStatus.Paused || AtlasOpening.IsSupported() && o.SeatIndex != Seat.SeatIndex) continue;
                if (!Large && !Assigned.Contains((o.SeatIndex, o.Id))) continue;
                activeOrders[o.Id]=index;
                bool product = o.Kind == WorkKind.Construction || o.Kind == WorkKind.Production;
                if(o.SeatIndex==Seat.SeatIndex)
                {
                    if (product || Large) pendingTypes.Add(o.UnitId);
                    if (product) CountProduct(o.UnitId);
                }
                if (o.SiteId == 0 && (product || Large && o.Kind != WorkKind.Repair) && alliedSeats.Contains(o.SeatIndex) &&
                    Catalog.Value.TryGetById(o.UnitId, out var def)) ReserveSite(def, o.Position, o.Id);
            }
        }

        internal bool Pending(ushort id)
        {
            IndexOrders();
            return pendingTypes.Contains(id);
        }

        internal bool Active(uint id,out WorkOrder order)
        {
            IndexOrders();
            if(activeOrders.TryGetValue(id,out int index))
            {
                order=Manager.GetBuffer<WorkOrder>(Match)[index];
                return order.Status <= WorkStatus.Paused;
            }
            order=default;
            return false;
        }

        // 储仓可与提取器落在同一地形格。只查本队眼下可见的建筑是否覆盖矿心。
        internal bool DepositOccupied(int2 cell) =>
            Seat.Faction == Faction.Atlas && Catalog.Value.TryGetById(107, out var mine)
                ? !Free(mine, Center(cell), structuresOnly:true) : Structures.Contains(cell);

        // 只预检静态地形、本队已知占地和本席订单。实际开工仍由现场裁定。
        public bool CanPlace(UnitDefinitionBlob product, float2 position) => Free(product, position);

        internal bool Free(UnitDefinitionBlob def,float2 pos,uint ignoreOrder=0,uint ignoreActor=0,bool structuresOnly=false)
        {
            var site = UnitPlacement.At(ref Map.Value, def, pos);
            if (!site.Allowed) return false;
            if (def.Identity.Faction == Faction.Atlas && def.Identity.IsStructure)
            {
                var area = BuildingGrid.At(def.Identity.UnitId, site.Center.xz, Map.Value.CellSize);
                if (!BuildingGrid.FitsDeposit(ref Map.Value, def.Identity.UnitId, area)) return false;
                if (!structuresOnly && Map.Value.HeightField.IsCreated && Observation.Influence != null)
                {
                    var key = (def.Identity.UnitId, area.Min);
                    var deferred = Observation.Influence.RetryBuildingAt;
                    if (deferred.TryGetValue(key, out uint retry))
                    {
                        if (Tick < retry) return false;
                        deferred.Remove(key);
                    }
                }
            }
            var candidate = new UnitOccupancy(def, site);
            if (!structuresOnly) IndexOrders();
            float reach=def.ChassisRadius+maxRadius;
            if (AtlasOpening.IsSupported())
            {
                // 建筑的正方形占地可能比模型半径更宽。按格子对齐后的中心查找相邻实体。
                float half = Map.Value.CellSize / 6f;
                reach = math.max(def.ChassisRadius, BuildingGrid.Side(def.Identity.UnitId) * half) +
                    math.max(maxRadius, BuildingGrid.Side(175) * half);
                pos = site.Center.xz;
            }
            var min=Cell(pos-reach);
            var max=Cell(pos+reach);
            for(int y=min.y;y<=max.y;y++)
            for(int x=min.x;x<=max.x;x++)
            {
                if(!footprints.TryGetValue(new int2(x,y),out var bucket)) continue;
                foreach(var item in bucket)
                {
                    if (structuresOnly && !item.Structure) continue;
                    if(ignoreActor!=0 && item.Actor==ignoreActor || ignoreOrder!=0 && item.Order==ignoreOrder) continue;
                    if (candidate.Conflicts(item.Body, Map.Value.CellSize)) return false;
                }
            }
            return !Map.Value.HeightField.IsCreated || def.Identity.Faction != Faction.Atlas ||
                !def.Identity.IsStructure || AtlasFactoryExit.HasSiteExit(ref Map.Value, ref Catalog.Value,
                    def.Identity.UnitId, site.Center.xz);
        }
    }
    // Owned by one AI world and invalidated when its blueprint changes.
    internal sealed partial class TerrainRoutes
    {
        readonly BlobAssetReference<MapBlueprintBlob> map;
        readonly Dictionary<int,int[]> profiles=new();
        readonly Dictionary<(int,int,int2), (int2 cell,int[] tied)> fallback=new();
        readonly int[] queue, distances;
        readonly int width;
        public TerrainRoutes(BlobAssetReference<MapBlueprintBlob> map)
        {
            this.map=map;
            width=map.Value.Size.x;
            queue=new int[width*map.Value.Size.y];
            distances=new int[queue.Length];
        }
        int Index(int2 p)=>p.y*width+p.x;
        int2 Cell(int i)=>new int2(i%width,i/width);

        readonly Dictionary<(int2,int),int> outside = new();
        static readonly int[] tieOrder = { 0, 2, 1, 3 }; // +X, -X, +Z, -Z
        DoctrineContext occupancyOwner;
        int[] counts, heads, nextAlly, visited, parent;
        int stamp;

        static int Plane(CombatDomain domain) => domain <= CombatDomain.SeaSurface ? 0 :
            domain == CombatDomain.Submerged ? 1 : 2;
        bool Inside(int2 cell) => math.all(cell >= 0) && math.all(cell < map.Value.Size);

        void IndexAllies(DoctrineContext c)
        {
            if (occupancyOwner == c) return;
            occupancyOwner = c;
            counts ??= new int[3 * queue.Length];
            heads ??= new int[counts.Length];
            if (nextAlly == null || nextAlly.Length < c.Allies.Count)
                nextAlly = new int[math.ceilpow2(math.max(1,c.Allies.Count))];
            System.Array.Clear(counts,0,counts.Length);
            outside.Clear();
            for (int i = 0; i < c.Allies.Count; i++)
            {
                var ally = c.Allies[i];
                var cell = c.Cell(ally.Pose.Position);
                int plane = Plane(ally.Definition.Identity.Domain);
                if (!Inside(cell))
                {
                    outside.TryGetValue((cell,plane),out int head);
                    nextAlly[i] = head;
                    outside[(cell,plane)] = i + 1;
                    continue;
                }
                int slot = plane * queue.Length + Index(cell);
                nextAlly[i] = counts[slot]++ == 0 ? 0 : heads[slot];
                heads[slot] = i + 1;
            }
        }

        internal int2 Waypoint(DoctrineContext c, FriendlyUnit actor, int2 goal)
        {
            var start = c.Cell(actor.Pose.Position);
            var id = actor.Definition.Identity;
            if (id.Domain == CombatDomain.Air || id.IsStructure || math.all(start == goal)) return goal;
            IndexAllies(c);
            int plane = Plane(id.Domain), offset = plane * queue.Length;
            var mover = new UnitOccupancy(actor.Definition, actor.Pose);
            bool Blocks(in FriendlyUnit ally) => ally.Id != actor.Id &&
                !(id.Domain == CombatDomain.Land && ally.Definition.Identity.IsStructure &&
                  BuildingGrid.Side(ally.Definition.Identity.UnitId) > 0) &&
                (id.Domain != CombatDomain.Submerged ||
                    !mover.VerticallySeparated(new UnitOccupancy(ally.Definition, ally.Pose)));

            int Head(int2 cell)
            {
                if (Inside(cell))
                {
                    int slot = offset + Index(cell);
                    return counts[slot] > 0 ? heads[slot] : 0;
                }
                outside.TryGetValue((cell, plane), out int head);
                return head;
            }

            bool Occupied(int2 cell)
            {
                for (int i = Head(cell); i != 0; i = nextAlly[i-1])
                    if (Blocks(c.Allies[i-1])) return true;
                return false;
            }

            int same = Head(start);
            int blockedDirections = 0;
            for (; same != 0; same = nextAlly[same-1])
            {
                var ally = c.Allies[same-1];
                if (!Blocks(ally)) continue;
                var dir = math.normalizesafe(ally.Pose.Position-actor.Pose.Position);
                for (int d = 0; d < 4; d++)
                    if (math.dot(c.Center(start+TraversalCell.Direction(d))-actor.Pose.Position,dir)>0) blockedDirections |= 1 << d;
            }
            bool congested = blockedDirections != 0;
            if (id.Domain == CombatDomain.Land)
                foreach (var item in c.KnownBuildings)
                    if (math.cmax(math.abs(c.Cell(item.Body.Pose.Position) - start)) <= 3)
                    { congested = true; break; }
            for (int y = -2; y <= 2 && !congested; y++)
                for (int x = -2; x <= 2 && !congested; x++)
                {
                    if (x == 0 && y == 0) continue;
                    var cell = start + new int2(x,y);
                    congested = Occupied(cell);
                }
            if (!congested) return goal;
            if (!Inside(start)) return start;

            int profile = c.Profiles[id.CatalogIndex].ForPose(actor.Pose);
            var departure = c.Terrain[profile + Index(start)];
            if (!departure.Allowed && (id.Domain == CombatDomain.Submerged || actor.Pose.Surfaced))
                departure = TraversalCell.Departure(ref map.Value, actor.Definition, actor.Pose.Position);
            visited ??= new int[queue.Length];
            parent ??= new int[queue.Length];
            if (stamp == int.MaxValue) { System.Array.Clear(visited,0,visited.Length); stamp = 0; }
            stamp++;
            for (int d = 0; d < 4; d++)
                if ((blockedDirections & (1 << d)) != 0 && Inside(start+TraversalCell.Direction(d)))
                    visited[Index(start+TraversalCell.Direction(d))] = stamp;
            if (map.Value.HeightField.IsCreated)
            {
                bool Open(int2 from, int2 to) => visited[Index(to)] != stamp && !Occupied(to) &&
                    (id.Domain != CombatDomain.Land || c.CanCross(actor.Definition, from, to));
                var end = Closest(c, actor, goal, Open);
                return FirstTurn(Index(start), Index(end));
            }
            int source = Index(start), nearest = source, tail = 1;
            visited[source] = stamp;
            queue[0] = source;
            float best = math.distancesq((float2)start,goal);
            for (int head = 0; head < tail && best > 0; head++)
            {
                int from = queue[head];
                var cell = Cell(from);
                var edges = from == source ? departure : c.Terrain[profile + from];
                for (int d = 0; d < 4; d++)
                {
                    if (!edges.CanCross(d)) continue;
                    var next = cell + TraversalCell.Direction(d);
                    int index = Index(next);
                    if (visited[index] == stamp || Occupied(next) ||
                        id.Domain == CombatDomain.Land && !c.CanCross(actor.Definition, cell, next)) continue;
                    visited[index] = stamp;
                    parent[index] = from;
                    queue[tail++] = index;
                    float distance = math.distancesq((float2)next,goal);
                    if (distance < best) { nearest = index; best = distance; }
                }
            }
            return FirstTurn(source, nearest);
        }

        int2 FirstTurn(int source, int nearest)
        {
            int turn = nearest;
            for (int cell = nearest; cell != source; cell = parent[cell])
            {
                int previous = parent[cell];
                if (previous != source && cell-previous != previous-parent[previous]) turn = previous;
            }
            return Cell(turn);
        }

        int[] Components(DoctrineContext c, int profile)
        {
            if(!profiles.TryGetValue(profile,out var components))
            {
                components=new int[queue.Length];
                profiles.Add(profile,components);
                for(int root=0;root<components.Length;root++)
                {
                    if(components[root]!=0 || !c.Terrain[profile+root].Allowed) continue;
                    components[root]=root+1;
                    queue[0]=root;
                    int tail=1;
                    for(int head=0;head<tail;head++)
                    {
                        int index=queue[head];
                        var from=Cell(index);
                        for(int d=0;d<4;d++)
                        {
                            if(!c.Terrain[profile+index].CanCross(d)) continue;
                            var next=from+TraversalCell.Direction(d);
                            int n=Index(next);
                            // 单向边只能证明从这里能过去，不能合并两侧区域。
                            if(components[n]!=0 || map.Value.HeightField.IsCreated &&
                                !c.Terrain[profile+n].CanCross((d+2)%4)) continue;
                            components[n]=root+1;
                            queue[tail++]=n;
                        }
                    }
                }
            }
            return components;
        }

        // 搜索时逐格比较连通区域，不能把隔水目标替换为离它最近的岸边格。
        internal bool CanReach(DoctrineContext c, FriendlyUnit actor, int2 target)
        {
            var start = c.Cell(actor.Pose.Position);
            if (!Inside(start) || !Inside(target)) return false;
            var id = actor.Definition.Identity;
            var traversal = c.Profiles[id.CatalogIndex];
            int profile = map.Value.HeightField.IsCreated ? traversal.ForPose(actor.Pose) : traversal.Offset;
            var regions = Components(c, profile);
            int destination = regions[Index(target)];
            if (destination == 0) return false;
            int source = regions[Index(start)];
            if (source == destination) return true;
            if (map.Value.HeightField.IsCreated)
                return DirectedRegion(c, actor, profile)[Index(target)] != 0;
            if (source != 0) return false;
            if (id.Domain is not (CombatDomain.Submerged or CombatDomain.Air)) return false;

            var departure = TraversalCell.Departure(ref map.Value, actor.Definition, actor.Pose.Position);
            for (int d = 0; d < 4; d++)
                if (departure.CanCross(d) && regions[Index(start + TraversalCell.Direction(d))] == destination)
                    return true;
            return false;
        }

        public int2 Resolve(DoctrineContext c, FriendlyUnit actor, int2 target)
        {
            var start = c.Cell(actor.Pose.Position);
            var id = actor.Definition.Identity;
            if(math.any(start<0) || math.any(start>=map.Value.Size)) return start;
            if(id.Domain==CombatDomain.Air) target = math.clamp(target,int2.zero,map.Value.Size-1);
            int profile=c.Profiles[id.CatalogIndex].Offset;
            if (map.Value.HeightField.IsCreated)
            {
                if (CanReach(c, actor, target)) return target;
                return Closest(c, actor, target, null);
            }
            var components = Components(c, profile);
            int source = Index(start);
            if (components[source] != 0) return ResolveFrom(c, profile, components, source, target);
            if (id.Domain is not (CombatDomain.Submerged or CombatDomain.Air)) return start;

            var edges = TraversalCell.Departure(ref map.Value, actor.Definition, actor.Pose.Position);
            int2 goal = start;
            float nearest = float.PositiveInfinity;
            for (int d = 0; d < 4; d++)
            {
                if (!edges.CanCross(d)) continue;
                int entry = Index(start + TraversalCell.Direction(d));
                var candidate = ResolveFrom(c, profile, components, entry, target);
                float distance = math.distancesq((float2)candidate, target);
                if (distance >= nearest) continue;
                goal = candidate;
                nearest = distance;
            }
            return goal;
        }

        // 连续地形按通行耗时排序。旧图每条边仍耗费一步，附加分非负。
        internal bool TryNearest(DoctrineContext c, FriendlyUnit actor, System.Func<int2, bool> accept, out int2 goal,
            System.Func<int2, float> penalty = null)
        {
            goal = c.Cell(actor.Pose.Position);
            if (!Inside(goal)) return false;
            int profile = c.Profiles[actor.Definition.Identity.CatalogIndex].Offset;
            if (map.Value.HeightField.IsCreated)
                return Travel(c, actor, (cell, _) => accept(cell), out goal, penalty);
            System.Array.Fill(distances, -1);
            int source = Index(goal);
            distances[source] = 0;
            queue[0] = source;
            int tail = 1;
            float bestScore = float.PositiveInfinity;
            for (int head = 0; head < tail; head++)
            {
                int from = queue[head];
                if (distances[from] > bestScore) break;
                var cell = Cell(from);
                var edges = c.Terrain[profile + from];
                if (edges.Allowed && accept(cell))
                {
                    float score = distances[from] + (penalty == null ? 0f : penalty(cell));
                    if (score < bestScore)
                    {
                        goal = cell;
                        bestScore = score;
                        if (penalty == null) return true;
                    }
                }
                if (!edges.Allowed && from == source)
                    edges = TraversalCell.Departure(ref map.Value, actor.Definition, actor.Pose.Position);
                for (int d = 0; d < 4; d++)
                {
                    if (!edges.CanCross(d)) continue;
                    int next = Index(cell + TraversalCell.Direction(d));
                    if (distances[next] >= 0) continue;
                    distances[next] = distances[from] + 1;
                    queue[tail++] = next;
                }
            }
            return math.isfinite(bestScore);
        }

        internal int2 ScoutNearHome(DoctrineContext c, FriendlyUnit actor)
        {
            var home = c.Observation.Home;
            var origin = c.Cell(actor.Pose.Position);
            var start = Resolve(c, actor, origin);
            if (!Inside(start)) return origin;
            int profile = c.Profiles[actor.Definition.Identity.CatalogIndex].Offset;
            var regions = map.Value.HeightField.IsCreated
                ? DirectedRegion(c, actor, c.Profiles[actor.Definition.Identity.CatalogIndex].ForPose(actor.Pose))
                : profiles[profile];
            int region = regions[Index(start)];
            if (region == 0) return origin;

            // Check the approach to the middle first, then sweep gaps near home.
            int stride = 1 + (int)math.ceil(2 * actor.Definition.Combat.OpticalRange / map.Value.CellSize);
            var delta = map.Value.Size / 2 - home;
            var forward = math.abs(delta.x) >= math.abs(delta.y)
                ? new int2((int)math.sign(delta.x), 0) : new int2(0, (int)math.sign(delta.y));
            var first = home + stride * forward;
            var influence = c.Observation.Influence;
            if (Inside(first) && regions[Index(first)] == region && !influence.Explored(first) &&
                c.Free(actor.Definition, c.Center(first), ignoreActor:actor.Id)) return first;

            float best = float.PositiveInfinity;
            var goal = origin;
            for (int i = 0; i < regions.Length; i++)
            {
                if (regions[i] != region) continue;
                var cell = Cell(i);
                if (influence.Explored(cell)) continue;
                float score = math.distancesq((float2)cell, home) + math.distancesq((float2)cell, origin);
                if (score >= best || !c.Free(actor.Definition, c.Center(cell), ignoreActor:actor.Id)) continue;
                goal = cell;
                best = score;
            }
            return goal;
        }

        internal int2 Explore(DoctrineContext c, FriendlyUnit actor, int2 target)
        {
            var goal = Resolve(c, actor, target);
            // Keep an explicit waypoint. For open-ended exploration, a distant shore or
            // isolated plateau must not pin the search to the same reachable edge forever.
            if (math.all(goal == target) || math.any(target != c.Observation.Search) || !Inside(goal)) return goal;
            int profile = c.Profiles[actor.Definition.Identity.CatalogIndex].Offset;
            var regions = map.Value.HeightField.IsCreated
                ? DirectedRegion(c, actor, c.Profiles[actor.Definition.Identity.CatalogIndex].ForPose(actor.Pose))
                : profiles[profile];
            int region = regions[Index(goal)];
            return region == 0 ? goal : c.Observation.Influence.Search(ref map.Value,
                c.Observation.Home, c.SearchSeed, regions, region);
        }

        int2 ResolveFrom(DoctrineContext c, int profile, int[] components, int source, int2 target)
        {
            int component = components[source];
            if(math.all(target>=0) && math.all(target<map.Value.Size) && components[Index(target)]==component) return target;
            var key=(profile,component,target);
            if(!fallback.TryGetValue(key,out var result))
            {
                float best=float.PositiveInfinity;
                int tail=0;
                for(int i=0;i<components.Length;i++)
                {
                    if(components[i]!=component) continue;
                    float distance=math.distancesq((float2)Cell(i),target);
                    if(distance>best) continue;
                    if(distance<best) { tail=0; best=distance; }
                    queue[tail++]=i;
                }
                result=(Cell(queue[0]),null);
                if(tail>1)
                {
                    // Original BFS breaks geometric ties by path length, then by the first
                    // differing step (+X,-X,+Y,-Y). Compute those answers for every start.
                    var answers=new int[queue.Length];
                    System.Array.Fill(distances,-1);
                    for(int i=0;i<tail;i++) { distances[queue[i]]=0; answers[queue[i]]=queue[i]; }
                    for(int head=0;head<tail;head++)
                    {
                        int i=queue[head];
                        var cell=Cell(i);
                        bool selected=distances[i]==0;
                        for(int d=0;d<4;d++)
                        {
                            int direction=tieOrder[d];
                            if(!c.Terrain[profile+i].CanCross(direction)) continue;
                            var next=cell+TraversalCell.Direction(direction);
                            int n=Index(next);
                            if(distances[n]<0) { distances[n]=distances[i]+1; queue[tail++]=n; }
                            else if(!selected && distances[n]==distances[i]-1)
                            { answers[i]=answers[n]; selected=true; }
                        }
                    }
                    result.tied=answers;
                }
                fallback.Add(key,result);
            }
            return result.tied==null?result.cell:Cell(result.tied[source]);
        }
    }

    internal static class DoctrinePlanning
    {
        internal static void Dispatch(StrategicPlan plan, DoctrineContext c, FriendlyUnit unit)
        {
            c.Field ??= new FieldDispatch(c);
            c.Field.Dispatch(plan, unit);
        }

        internal static int2 ReachableGoal(DoctrineContext c,FriendlyUnit u,int2 target) =>
            c.Routes.Resolve(c,u,target);

        // The simulation's distance field describes terrain. Give it the first straight
        // leg of an open route when friendly bodies obstruct the approach.
        internal static int2 Waypoint(DoctrineContext c,FriendlyUnit actor,int2 goal) =>
            c.Routes.Waypoint(c, actor, goal);

        internal static bool CanFundShield(StrategicPlan plan, DoctrineContext c, FriendlyUnit builder, ushort shieldId)
        {
            if (!plan.Shield || plan.Recovery || c.Planned(shieldId) != 0 ||
                !c.Catalog.Value.TryGetById(shieldId, out var shield)) return false;
            var economy = c.Observation.Economy;
            float seconds = shield.Combat.BuildTime / (builder.Definition.Economy.BuildPower * c.Macro.BuildPowerMultiplier);
            return economy.MassStored + (economy.MassGeneration - economy.MassDemand) * seconds >= shield.Combat.MassCost &&
                economy.EnergyGeneration - economy.EnergyDemand >= shield.Combat.EnergyCost / seconds + shield.Economy.EnergyUpkeep;
        }

        internal static void ManagePower(StrategicPlan p,DoctrineContext c,ushort generatorId)
        {
            if (!c.Large)
            {
                c.Budget.ManagePower(p, generatorId);
                return;
            }
            var economy=c.Observation.Economy;
            bool resumed=false;
            bool generatorPending=Pending(c,generatorId);
            foreach(var u in c.Allies)
            {
                if(u.Seat!=c.Seat.SeatIndex || !c.Manager.HasComponent<EnergyConsumer>(u.Entity)) continue;
                var consumer=c.Manager.GetComponentData<EnergyConsumer>(u.Entity);
                if(consumer.Paused==p.Recovery || !p.Recovery &&
                    (generatorPending || resumed || economy.EnergyGeneration-economy.PendingRecoveryEnergyDemand<u.Definition.Economy.EnergyUpkeep)) continue;
                consumer.Paused=p.Recovery;
                c.Manager.SetComponentData(u.Entity,consumer);
                c.PowerChanges[u.Entity]=consumer;
                c.Commands.Emit(p.Recovery?AiEventKind.DemandPaused:AiEventKind.DemandResumed,u.Id);
                resumed=!p.Recovery;
            }
            var orders=c.Manager.GetBuffer<WorkOrder>(c.Match);
            c.Orders.Refresh(orders);
            foreach (int i in c.Orders.Active)
            {
                var order=orders[i];
                if(order.SeatIndex!=c.Seat.SeatIndex || order.Status>WorkStatus.Paused) continue;
                bool pause=p.Recovery;
                if(pause && order.UnitId==generatorId && !economy.EnergyStalled) continue;
                if(pause==(order.Status==WorkStatus.Paused)) continue;
                if(!pause && generatorPending)
                {
                    if(order.UnitId!=generatorId || !c.Catalog.Value.TryGetById(generatorId,out var generator)) continue;
                    var builder=c.Allies.Find(unit=>unit.Id==order.ProducerId);
                    float power=builder.Definition.Economy.BuildPower;
                    if(power<=0) continue;
                    float seconds=(1-order.Progress)*generator.Combat.BuildTime/power;
                    float surplus=math.max(0,economy.EnergyGeneration-economy.PendingRecoveryEnergyDemand);
                    float reserve=(1-order.Progress)*generator.Combat.EnergyCost-seconds*surplus;
                    if(economy.EnergyStored<math.min(economy.EnergyStorageCap,reserve)) continue;
                }
                if(!pause && (resumed || economy.EnergyStored<40 && economy.EnergyGeneration<=economy.PendingRecoveryEnergyDemand)) continue;
                order.Status=pause?WorkStatus.Paused:WorkStatus.Active;
                order.ResumeRequested = !pause && c.Seat.Faction == Faction.Atlas;
                orders[i]=order;
                c.Commands.Emit(pause?AiEventKind.DemandPaused:AiEventKind.DemandResumed,order:order.Id);
                resumed=!pause;
            }
        }

        internal static bool Has(DoctrineContext c,ushort id) => c.OwnedTypes.Contains(id) || c.Pending(id);

        internal static bool Active(DoctrineContext c,FriendlyUnit u,out WorkOrder order) =>
            c.Active(c.Assignment(u).OrderId,out order);

        internal static bool Pending(DoctrineContext c,ushort id) => c.Pending(id);

        internal static bool AlternateExit(DoctrineContext c, FriendlyUnit actor, WorkOrder order,
            UnitDefinitionBlob product, out float2 position)
        {
            // Site excludes this order's reservation. The settlement result covers
            // obstacles the seat cannot identify without revealing the occupant.
            position = default;
            return (!c.Large && order.ExitBlocked || !c.Free(product, order.Position, order.Id)) &&
                Site(c, actor, product, out position);
        }

        internal static bool Site(DoctrineContext c,FriendlyUnit actor,UnitDefinitionBlob product,out float2 position,
            bool preferShallows=false, bool terrainOnly=false)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Site);
            var stats = decision.counter;
            if (c.AtlasOpening.IsSupported() && product.Identity.IsStructure)
                return BuildingSite(c, actor, product, preferShallows, out position);
            position=default;
            float best=float.MaxValue;
            float range=AtlasBuilding.DeliveryRange(actor.Definition);
            int radius=(int)math.ceil(range/c.Map.Value.CellSize);
            for(int y=-radius;y<=radius;y++)
            for(int x=-radius;x<=radius;x++)
            {
                var cell=c.Cell(actor.Pose.Position)+new int2(x,y);
                stats?.Candidate();
                if (!c.Large && product.Identity.IsStructure && product.Economy.ExtractionRate == 0 &&
                    c.Observation.Deposits.Contains(cell)) { stats?.Reject(DecisionReject.Deposit); continue; }
                var pos=c.Center(cell);
                float d=math.distance(pos,actor.Pose.Position);
                if (d > range) { stats?.Reject(DecisionReject.Range); continue; }
                if (terrainOnly ? !UnitPlacement.At(ref c.Map.Value,product,pos).Allowed : !c.Free(product,pos))
                {
                    stats?.Reject(DecisionReject.Blocked);
                    continue;
                }
                // An exit can admit a delivery yet leave it trapped by buildings and cliffs.
                // Prefer any open exit. Keep a legal, temporarily enclosed one as a fallback.
                if (c.AtlasOpening.IsSupported() && actor.Definition.Identity.IsUniversalFactory &&
                    product.Identity.Domain == CombatDomain.Land && !product.Identity.IsStructure)
                {
                    if (!OpenExit(c, product, cell)) d += range + c.Map.Value.CellSize;
                }
                if(preferShallows && MapQuery.TryGetElevationTier(ref c.Map.Value,cell,out var terrain)
                    && terrain<=ElevationTier.Shallows) d-=range;
                if (d >= best) { stats?.Reject(DecisionReject.Rank); continue; }
                best=d; position=pos;
            }
            return best<float.MaxValue;
        }

        static bool BuildingSite(DoctrineContext c, FriendlyUnit worker, UnitDefinitionBlob product,
            bool preferShallows, out float2 position)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.BuildingSite);
            var stats = decision.counter;
            position = default;
            float size = c.Map.Value.CellSize;
            float range = worker.Definition.Economy.WorkRange;
            var origin = BuildingGrid.At(product.Identity.UnitId, worker.Pose.Position, size);
            if (origin.Side == 0 || range <= 0) return false;
            int radius = (int)math.ceil(range * 3 / size);
            float best = float.PositiveInfinity;
            int bestRank = int.MaxValue;
            for (int ring = 0; ring <= radius; ring++)
            for (int y = -ring; y <= ring; y++)
            for (int x = -ring; x <= ring; x++)
            {
                if (math.max(math.abs(x), math.abs(y)) != ring) continue;
                var area = new BuildingFootprint(origin.Min + new int2(x, y), origin.Side);
                float2 site = area.Center(size);
                float score = math.distance(site, worker.Pose.Position);
                stats?.Candidate();
                if (score > range) { stats?.Reject(DecisionReject.Range); continue; }
                if (preferShallows && MapQuery.TryGetElevationTier(ref c.Map.Value, c.Cell(site), out var tier) &&
                    tier <= ElevationTier.Shallows) score -= range;
                if (!c.Free(product, site)) { stats?.Reject(DecisionReject.Blocked); continue; }
                if (!TrafficScore(c, product.Identity.UnitId, area, out bool narrow, out float bonus))
                {
                    stats?.Reject(DecisionReject.Traffic);
                    continue;
                }
                // Prefer a wide site even over a narrow land-capable one. Within
                // each class keep the existing preference for a land exit.
                score -= bonus;
                int rank = narrow ? 2 : 0;
                if (rank > bestRank || rank == bestRank && score >= best) { stats?.Reject(DecisionReject.Rank); continue; }
                if (product.Identity.IsUniversalFactory && !AtlasFactoryPolicy.HasLandExit(c, product.Identity.UnitId, site))
                {
                    if (!AtlasFactoryPolicy.HasAlternativeExit(c, product.Identity.UnitId, site))
                    {
                        stats?.Reject(DecisionReject.Exit);
                        continue;
                    }
                    rank++;
                }
                if (rank > bestRank || rank == bestRank && score >= best) { stats?.Reject(DecisionReject.Rank); continue; }
                if (!PreservesExits(c, product, site)) { stats?.Reject(DecisionReject.Exit); continue; }
                bestRank = rank;
                best = score;
                position = site;
            }
            return math.isfinite(best);
        }

        internal static int Gap(BuildingFootprint a, BuildingFootprint b) =>
            math.cmax(math.max(a.Min - b.Max, b.Min - a.Max));

        static bool Neighbours(ushort a, ushort b) =>
            a is 109 or 170 or 171 && b is 108 or 175 or 173 ||
            a is 172 or 173 && b is 107 or 109 or 170 or 171;

        internal static bool TrafficScore(DoctrineContext c, ushort id, BuildingFootprint area,
            out bool narrow, out float bonus)
        {
            narrow = false;
            bonus = 0;
            foreach (var other in c.KnownBuildings)
            {
                if (other.Seat != c.Seat.SeatIndex || Gap(area, other.Box) >= 3) continue;
                ushort type = other.Type;
                if (id == 108 && type is 108 or 175 || id == 175 && type == 108) return false;
                int shared = area.SharedEdges(other.Box);
                if (shared == 0) narrow = true;
                else if (Neighbours(id, type) || Neighbours(type, id)) bonus += shared * 1.2f;
            }
            return true;
        }

        internal static bool PreservesExits(DoctrineContext c, UnitDefinitionBlob product, float2 site)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.PreservesExits);
            var placement = UnitPlacement.At(ref c.Map.Value, product, site);
            if (c.Map.Value.HeightField.IsCreated && (!placement.Allowed ||
                product.Identity.IsUniversalFactory && (!c.Catalog.Value.TryGetById(106, out var engineer) ||
                    !AtlasFactoryPolicy.CanLaunchAt(c, product.Identity.UnitId, site, engineer)))) return false;
            var candidate = new AtlasFactoryExit.Obstacle(0, c.Seat.SeatIndex, product,
                new UnitPose { Position = site, Elevation = placement.Center.y }, c.Map.Value.CellSize);
            return c.PreservesFactoryExits(candidate);
        }

        static bool OpenExit(DoctrineContext c, UnitDefinitionBlob product, int2 cell)
        {
            int offset = c.Profiles[product.Identity.CatalogIndex].Offset;
            var edges = c.Terrain[offset + cell.y * c.Map.Value.Size.x + cell.x];
            for (int direction = 0; direction < 4; direction++)
                if (edges.CanCross(direction) && c.CanCross(product, cell, cell + TraversalCell.Direction(direction)))
                    return true;
            return false;
        }

        internal static int Utility(StrategicPlan p,UnitDefinitionBlob def, int? roleWeight = null)
        {
            var id = def.Identity;
            if (!id.Role.IsDirectCombat()) return int.MinValue;
            int weight = roleWeight ?? p.RoleWeights[(int)id.Role];
            int priority = p.Needs?.Priority(id.Role, weight) ?? weight;
            if (p.Needs != null && priority == 0) return int.MinValue;
            return 8 * priority + (int)id.Tier + ((((int)p.Domains & (1 << (int)id.Domain)) != 0) ? 4 : 0);
        }

    }
}
