using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // Attach to the match to sample only the requested interval. Storage counts
    // cover the persistent cost grid, excluding hash buckets and scratch space.
    [System.Serializable]
    public struct FlowFieldMetrics : IComponentData
    {
        public long Queries, Hits, Misses, Rebuilds, Clears;
        public int Fields, PeakFields;
        public long UsedBytes, CapacityBytes, PeakUsedBytes;
        public readonly double HitRate => Queries == 0 ? -1 : Hits / (double)Queries;
    }

    public struct EndgameCoreFocus : IComponentData
    {
        public FixedList64Bytes<uint> BySeat;
    }

    public struct ContactTargetingRules : IComponentData
    {
        // 只有选择新版规则的席位，才在等距回波间按水平位置排序。
        public byte AnonymousTieSeats;
    }

    [BurstCompile, UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    public partial struct LandCombatSystem : ISystem
    {
        private NativeList<Body> bodies, sortedBodies;
        private NativeList<ulong> bodyKeys;
        private NativeList<AmalgamMechanics.WreckContact> wreckContacts;
        private NativeList<int> fields, cores;
        private NativeList<MoveIntent> moves;
        private NativeList<int2> queue;
        private NativeParallelHashMap<int3,int> goalToOffset;
        private int cachedFieldCount;
        private FlowFieldMetrics metrics;
        private bool tracking;
        private NativeList<Impact> impacts;
        private NativeList<byte> shotResults;
        private NativeList<int> shieldBodies;
        private SpatialGrid grid, gridTeam0, gridTeam1, movedGrid;
        private BlobAssetReference<MapBlueprintBlob> fieldMap;

        internal static void SetCoastalDomain(ref MapBlueprintBlob map, ref Body unit)
        {
            if (unit.Building.IsSite) return;
            if (unit.Def.Identity.WalksOnSeabed)
            {
                // 攻城机甲一涉水就收炮。巨像按炮位判定，两者都在全身没顶后切换受击域。
                unit.SiegeMechWading = unit.Def.Identity.UnitId == 118 && unit.BottomY < map.WaterY;
                bool submerged = unit.TopY <= map.WaterY;
                unit.Def.Identity.Domain = submerged ? CombatDomain.Submerged : CombatDomain.Land;
                unit.Def.Space.Band = submerged ? HeightBand.Shallow : HeightBand.Ground;
            }
            else if (AtlasBuilding.IsEngineer(unit.Def.Identity.UnitId))
            {
                float ground;
                if (map.HeightField.IsCreated
                    ? map.HeightField.TryHeight(unit.Pose.Position, out ground)
                    : MapQuery.TryGetSurfaceHeight(ref map, unit.Pose.Position, out ground))
                    BuildingGrid.SetDomain(ref unit.Def, ground < map.WaterY ? HeightBand.SeaSurface : HeightBand.Ground);
            }
        }

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<MatchState>();
            state.RequireForUpdate<MapBlueprintSingleton>();
            state.RequireForUpdate<UnitCatalogSingleton>();
            bodies = new(Allocator.Persistent);
            sortedBodies = new(Allocator.Persistent);
            bodyKeys = new(Allocator.Persistent);
            wreckContacts = new(Allocator.Persistent);
            cores = new(Allocator.Persistent);
            moves = new(Allocator.Persistent);
            fields = new(Allocator.Persistent);
            queue = new(Allocator.Persistent);
            goalToOffset = new(64,Allocator.Persistent);
            impacts = new(Allocator.Persistent);
            shotResults = new(Allocator.Persistent);
            shieldBodies = new(Allocator.Persistent);
        }
        public void OnDestroy(ref SystemState state)
        {
            bodies.Dispose();
            sortedBodies.Dispose();
            bodyKeys.Dispose();
            movedGrid.Dispose();
            wreckContacts.Dispose();
            cores.Dispose();
            moves.Dispose();
            fields.Dispose();
            queue.Dispose();
            goalToOffset.Dispose();
            impacts.Dispose();
            shotResults.Dispose();
            shieldBodies.Dispose();
            gridTeam0.Dispose();
            gridTeam1.Dispose();
            grid.Dispose();
        }

        [BurstCompile(CompileSynchronously = true)]
        public void OnUpdate(ref SystemState state)
        {
            using var stageScope = StageDiagnostics.Measure(Stage.LandCombat);
            var match = SystemAPI.GetSingleton<MatchState>();
            if (match.Finished) return;
            match.Tick++;
            var blueprint = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            ref var map = ref blueprint.Value;
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            using var instructions = new NativeHashMap<uint, TransportInstruction>(16, Allocator.Temp);
            using var resumedPasses = new NativeHashSet<uint>(1, Allocator.Temp);
            if (SystemAPI.TryGetSingletonBuffer<AtlasHandoverCommand>(out var transfers))
            {
                if (SystemAPI.TryGetSingletonBuffer<AtlasTransportCommand>(out var requests))
                    ProcessTransports(ref state, ref map, ref catalog.Value, requests, transfers, instructions, match.Tick);
                if (SystemAPI.TryGetSingletonBuffer<AtlasCarrierCommand>(out var carrierCommands))
                    ProcessCarriers(ref state, ref map, ref catalog.Value, carrierCommands, transfers, instructions, match.Tick);
                if (transfers.Length > 0) ApplyHandovers(ref state, transfers, match.Tick, resumedPasses);
            }
            bodies.Clear();
            bool sorted=true;
            uint lastId=0;
            grid.CellSize = map.CellSize;
            grid.MaxRadius = 0;
            var connections = SystemAPI.GetComponentLookup<LatticeConnection>(true);
            var buildings = SystemAPI.GetComponentLookup<AtlasBuilding>(true);
            var departures = SystemAPI.GetComponentLookup<FactoryEgress>();
            var bays = SystemAPI.GetComponentLookup<AtlasColossusBayState>();
            var rallies = SystemAPI.GetComponentLookup<FactoryRally>(true);
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>(true);
            var submarines = SystemAPI.GetComponentLookup<AtlasSubmarineStrategicState>();
            var apertures = SystemAPI.GetComponentLookup<AtlasStrategicApertureState>();
            var mothers = SystemAPI.GetComponentLookup<MotherMassState>();
            var cysts = SystemAPI.GetComponentLookup<SiphonCystState>(true);
            var poses = SystemAPI.GetComponentLookup<UnitPose>(false);
            var owners = SystemAPI.GetComponentLookup<UnitSeatTeam>(true);
            var orders = SystemAPI.GetComponentLookup<LandOrder>(true);
            var weapons = SystemAPI.GetComponentLookup<WeaponState>(false);
            var yaws = SystemAPI.GetComponentLookup<UnitTurretYaw>(false);
            var health = SystemAPI.GetComponentLookup<Health>(false);
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(false);
            float maxRange = 0;
            bool hasMother = false, hasDepartures = false;
            foreach (var (id, identity, hp, entity) in SystemAPI.Query<RefRO<SimId>,RefRO<UnitIdentity>,RefRO<Health>>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                var b = new Body
                {
                    Id = id.ValueRO.Value, Entity = entity, Hp = hp.ValueRO.Current, FatalSourceSeat = byte.MaxValue,
                    Def = catalog.Value.GetByIndex(identity.ValueRO.CatalogIndex),
                    Pose = poses[entity], Owner = owners[entity],
                    Order = orders[entity], Weapon = weapons[entity],
                    Yaw = yaws[entity]
                };
                if (buildings.TryGetComponent(entity, out b.Building))
                {
                    b.Building.Apply(ref b.Def, identity.ValueRO);
                    b.Def.Combat.MassCost += b.Building.UpgradeMass;
                }
                else SetCoastalDomain(ref map, ref b);
                if (departures.TryGetComponent(entity, out b.Egress)) hasDepartures = true;
                if (instructions.TryGetValue(b.Id, out var instruction))
                {
                    b.Order = instruction.Order;
                    b.Boarding = instruction.Boarding;
                    b.HoldPosition = instruction.Hold;
                }
                if (AtlasStrategicRules.IsNuclearSubmarine(b.Def.Identity.UnitId) &&
                    submarines.TryGetComponent(entity, out var sub))
                {
                    if (SubmarineWork.Active(sub) && SubmarineWork.Moving(b.Order, b.Pose.Position, map.CellSize))
                    {
                        SubmarineWork.Pause(ref sub);
                        submarines[entity] = sub;
                    }
                    b.HoldPosition |= SubmarineWork.Active(sub);
                    b.SubmarineWeaponsBusy = SubmarineWork.Active(sub) || sub.LastStrategicLaunchTick == match.Tick;
                }
                b.StartPosition = b.Pose.Position;
                b.StartHeading = b.Pose.HeadingRadians;
                b.MovementRequested = b.Order.HasGoal && (math.any(grid.Cell(b.Pose.Position) != b.Order.GoalCell) ||
                    b.Order.HasDestination && math.distancesq(b.Pose.Position, b.Order.Destination) > 1e-6f);
                b.SensorsOffline = b.Building.IsSite || !b.Building.IsDeployed ||
                    connections.TryGetComponent(entity,out var network) && network.Disconnected;
                if (consumers.TryGetComponent(entity, out var energy))
                {
                    energy.ApplySensors(ref b.Def);
                    b.SensorsOffline |= energy.Offline;
                }
                if (b.IsMother)
                {
                    hasMother = true;
                    b.Mother = mothers[b.Entity];
                    b.InitialDegenerations = b.Mother.DegenerationCount;
                    // Honor external Health writes, including an explicit kill, before economy actions.
                    MotherMassRules.SetMass(ref b, b.Hp);
                }
                if (b.Def.Identity.IsSiphonCyst) b.Cyst = cysts[b.Entity];
                var stats = b.Def.Combat;
                maxRange = math.max(maxRange,math.max(stats.OpticalRange,math.max(stats.RadarRange,stats.SonarRange)));
                sorted &= b.Id>=lastId;
                lastId=b.Id;
                bodies.Add(b);
                grid.MaxRadius = math.max(grid.MaxRadius,b.Def.ChassisRadius);
            }
            if(!sorted)
            {
                bodyKeys.ResizeUninitialized(bodies.Length);
                for(int i=0;i<bodies.Length;i++) bodyKeys[i]=((ulong)bodies[i].Id<<32)|(uint)i;
                bodyKeys.AsArray().Sort();
                sortedBodies.ResizeUninitialized(bodies.Length);
                for(int i=0;i<bodies.Length;i++) sortedBodies[i]=bodies[(int)(uint)bodyKeys[i]];
                var scratch=bodies;
                bodies=sortedBodies;
                sortedBodies=scratch;
            }
            var seats = SystemAPI.GetSingletonBuffer<SeatState>();
            SystemAPI.TryGetSingletonBuffer<SeatLedger>(out var ledger);
            MatchResolution.ResolveDeaths(bodies,seats,ledger,ref match);
            SystemAPI.TryGetSingletonBuffer<WorkOrder>(out var work);
            using var retreats = new NativeArray<float2>(bodies.Length, Allocator.Temp);
            PrepareDepartures(ref map, ref catalog.Value, bodies, match.Tick, work,
                SystemAPI.GetComponentLookup<WorkAssignment>(true), retreats);
            var spatial = StageDiagnostics.Measure(Stage.SpatialIndex);
            grid.Reset(map.Size,bodies.Length,map.CellSize,grid.MaxRadius);
            gridTeam0.Reset(map.Size,bodies.Length,map.CellSize,grid.MaxRadius);
            gridTeam1.Reset(map.Size,bodies.Length,map.CellSize,grid.MaxRadius);
            cores.Clear();
            for(int i=0;i<bodies.Length;i++)
            {
                var cell = grid.Cell(bodies[i].Pose.Position);
                grid.Add(cell,i);
                if (bodies[i].Owner.TeamIndex == 0) gridTeam0.Add(cell,i);
                else gridTeam1.Add(cell,i);
                if (bodies[i].Def.Identity.IsCommandCore && bodies[i].Hp > 0) cores.Add(i);
            }
            tracking = SystemAPI.TryGetSingleton<FlowFieldMetrics>(out metrics);
            spatial.Dispose();
            // Bound the cache as moving objectives visit new cells.
            if (match.Tick == 1 || fieldMap != blueprint || cachedFieldCount > math.max(16,bodies.Length*2))
            {
                if (tracking) metrics.Clears++;
                goalToOffset.Clear();
                cachedFieldCount=0;
                fields.Clear();
                fieldMap = blueprint;
            }
            using var visibility = new NativeArray<TeamIntel>(bodies.Length,Allocator.TempJob);
            using var aims = new NativeArray<Aim>(bodies.Length,Allocator.TempJob);
            var focusIndices = new FixedList64Bytes<int>();
            if (SystemAPI.TryGetSingleton<EndgameCoreFocus>(out var focus))
                for (int seat = 0; seat < focus.BySeat.Length; seat++)
                {
                    uint id = focus.BySeat[seat];
                    int low = 0, high = bodies.Length;
                    while (id != 0 && low < high)
                    {
                        int mid = low + (high - low) / 2;
                        if (bodies[mid].Id < id) low = mid + 1;
                        else high = mid;
                    }
                    focusIndices.Add(id != 0 && low < bodies.Length && bodies[low].Id == id ? low : -1);
                }
            SystemAPI.TryGetSingleton<ContactTargetingRules>(out var targetingRules);
            var targeting = new Targeting { FocusIndices=focusIndices, Rules=targetingRules,
                Map=blueprint, Team0=gridTeam0, Team1=gridTeam1, Bodies=bodies.AsArray(), Results=aims, Movement=true };
            SystemAPI.TryGetSingletonBuffer<AiControlledSeat>(out var controlled);
            // Scripted formations use explicit movement orders, like AI-controlled seats.
            bool scripted = SystemAPI.HasSingleton<ScriptedOrders>();
            var evidence = new ScriptedOrders();
            int controlledMask = scripted ? 255 : 0;
            if(controlled.IsCreated)
                foreach(var seat in controlled) controlledMask |= 1<<seat.SeatIndex;
            bool movementIntel=false;
            foreach(var b in bodies)
            {
                if (NeedsSeaAirContact(b)) { movementIntel = true; break; }
                if((controlledMask & (1<<b.Owner.SeatIndex))==0 && !b.Order.HasGoal && b.Hp>0 &&
                    !b.Def.Identity.IsStructure && b.Def.Combat.MoveSpeed>0)
                { movementIntel=true; break; }
            }
            if(movementIntel)
            {
                IntelQuery.Merge(blueprint,gridTeam0,gridTeam1,bodies,visibility,maxRange);
                targeting.Evaluate();
            }
            var path = StageDiagnostics.Measure(Stage.PathAndFlow);
            moves.Clear();
            var profiles = SystemAPI.GetSingletonBuffer<TraversalProfile>(true);
            var traversal = SystemAPI.GetSingletonBuffer<TraversalCell>(true).AsNativeArray();
            for (int i = 0; i < bodies.Length && !match.Finished; i++)
            {
                var b=bodies[i];
                if(b.Hp<=0 || b.HoldPosition || b.Def.Identity.IsStructure || b.Def.Combat.MoveSpeed==0) continue;
                if (math.any(retreats[i] != 0))
                {
                    moves.Add(new MoveIntent { Index = i, Cost = -2, Field = -1, Destination = retreats[i] });
                    continue;
                }
                if (PlanSeaAir(ref map, i, b, profiles, traversal)) continue;
                if (b.LeavingFactory)
                {
                    moves.Add(new MoveIntent { Index = i, Cost = -1, Field = -1, Destination = b.Egress.Waypoint });
                    continue;
                }
                if (!b.Order.HasGoal && AtlasBuilding.IsEngineer(b.Def.Identity.UnitId)) continue;
                if(!b.Order.HasGoal && ((controlledMask & (1<<b.Owner.SeatIndex))!=0 || aims[i].Valid)) continue;
                if (scripted)
                {
                    int2 cell = grid.Cell(b.Pose.Position);
                    if (math.cmax(math.abs(cell - b.Order.GoalCell)) <= 2) evidence.NearGoalUnits++;
                    var tile = map.Cells[cell.y * map.Size.x + cell.x];
                    if (b.Def.Identity.Domain == CombatDomain.Land &&
                        (tile.Tier == ElevationTier.Plateau ||
                        (tile.Tier == ElevationTier.Plains && tile.Ramp != RampDirection.None)))
                        evidence.RampUnits++;
                }
                int profile = profiles[b.Def.Identity.CatalogIndex].Offset;
                PlanMove(ref map,i,b,profile,traversal.GetSubArray(profile,map.Cells.Length));
            }
            if (tracking)
            {
                metrics.Fields = cachedFieldCount;
                metrics.PeakFields = math.max(metrics.PeakFields, cachedFieldCount);
                metrics.UsedBytes = (long)fields.Length * sizeof(int);
                metrics.PeakUsedBytes = math.max(metrics.PeakUsedBytes, metrics.UsedBytes);
                metrics.CapacityBytes = (long)fields.Capacity * sizeof(int);
                SystemAPI.SetSingleton(metrics);
            }
            path.Dispose();
            var movement = StageDiagnostics.Measure(Stage.MovementAndConflicts);
            moves.AsArray().Sort();
            bool changedPosition=false;
            bool large=SystemAPI.HasSingleton<LargeMatchMacroConfig>();
            bool parallel = moves.Length >= 64;
            using var proposals = new NativeArray<UnitPose>(parallel ? moves.Length : 0, Allocator.TempJob);
            var bodyArray = bodies.AsArray();
            var fieldArray = fields.AsArray();
            movedGrid.Reset(map.Size,bodies.Length,map.CellSize,grid.MaxRadius);
            float longestStep = 0;
            if (parallel)
            {
                StageDiagnostics.RunParallel(new MoveEvaluateJob { Map=blueprint, Grid=grid, Bodies=bodyArray, Fields=fieldArray,
                    Moves=moves.AsArray(), Results=proposals, Large=large, Tick=match.Tick }, moves.Length,32);
            }
            for (int m = 0; m < moves.Length; m++)
            {
                var intent = moves[m];
                int i = intent.Index;
                var b = bodies[i];
                var previous=b.Pose.Position;
                if (!parallel) Move(ref map,grid,bodyArray,fieldArray,intent,ref b,large,match.Tick);
                else
                {
                    var proposal = proposals[m];
                    if (math.all(proposal.Position == previous)) continue;
                    var nearby = movedGrid.Query(math.min(previous,proposal.Position)-b.Def.ChassisRadius,
                        math.max(previous,proposal.Position)+b.Def.ChassisRadius);
                    bool conflict = false;
                    var mover = new UnitOccupancy(b.Def, b.Pose);
                    while (nearby.Next(out int j))
                    {
                        var other = bodies[j];
                        if (!mover.Sweep(ref map, proposal.Position, new UnitOccupancy(other.Def, other.Pose), out _)) continue;
                        conflict = true;
                        break;
                    }
                    if (conflict) LandMovement.Advance(ref map,ref grid,bodyArray,i,ref b,proposal.Position);
                    else b.Pose = proposal;
                }
                if(math.all(b.Pose.Position==previous)) continue;
                if (hasDepartures && b.Def.Identity.UnitId == AtlasColossusFactory.UnitId &&
                    AtlasColossusFactory.StartsWading(ref map, b.Def, bodies[i].Pose, b.Pose) &&
                    HasPassengerLeaving(bodies, b.Id)) continue;
                bool layered = b.Def.Identity.Domain is CombatDomain.Air or CombatDomain.Submerged ||
                    b.Def.Identity.WalksOnSeabed || b.Pose.Surfaced;
                if (layered)
                {
                    // Two crossing paths can miss both endpoints. Compare their
                    // relative motion after any shortening by the conflict pass.
                    var mover = new UnitOccupancy(b.Def, bodies[i].Pose);
                    float reach = b.Def.ChassisRadius + longestStep;
                    var nearby = movedGrid.Query(math.min(previous, b.Pose.Position) - reach,
                        math.max(previous, b.Pose.Position) + reach);
                    bool wait = false;
                    while (nearby.Next(out int j))
                    {
                        var other = bodies[j];
                        if (!mover.Sweep(ref map, b.Pose.Position, new UnitOccupancy(other.Def, other.Pose),
                            other.StartPosition, out _)) continue;
                        wait = true;
                        break;
                    }
                    if (wait) continue;
                    longestStep = math.max(longestStep, math.distance(previous, b.Pose.Position));
                }
                changedPosition=true;
                evidence.Moved++;
                if (scripted && math.any(grid.Cell(previous) != grid.Cell(b.Pose.Position)))
                    evidence.CellCrossings++;
                grid.Relocate(i,previous,b.Pose.Position);
                if(b.Owner.TeamIndex==0) gridTeam0.Relocate(i,previous,b.Pose.Position);
                else gridTeam1.Relocate(i,previous,b.Pose.Position);
                if (parallel || layered) movedGrid.Add(grid.Cell(b.Pose.Position),i);
                SetCoastalDomain(ref map, ref b);
                bodies[i] = b;
            }
            movement.Dispose();
            if (hasDepartures) ReleaseDepartures(ref map, bodies);
            if (scripted) SystemAPI.SetSingleton(evidence);
            if(!movementIntel || changedPosition) IntelQuery.Merge(blueprint,gridTeam0,gridTeam1,bodies,visibility,maxRange);
            using var resolution = StageDiagnostics.Measure(Stage.CombatResolution);
            targeting.Movement=false;
            targeting.Evaluate();
            // Beam damage and core-loss cascades can invalidate later shooters' cached targets.
            bool beamKilledAny=false, seatEliminated=false;
            using var resizedMothers=new NativeList<int>(Allocator.Temp);
            var shots = SystemAPI.GetSingletonBuffer<Projectile>();
            if (SystemAPI.TryGetSingletonBuffer<ProjectileEvidence>(out var projectiles)) projectiles.Clear();
            if (SystemAPI.TryGetSingletonBuffer<ProjectileEnd>(out var ends)) ends.Clear();
            var matchEntity = SystemAPI.GetSingletonEntity<MatchState>();
            var samples = state.EntityManager.HasBuffer<CombatSample>(matchEntity)
                ? state.EntityManager.GetBuffer<CombatSample>(matchEntity) : default;
            if (samples.IsCreated) samples.Clear();
            var capture = new CombatCapture { Samples = samples };
            if (SystemAPI.TryGetSingletonBuffer<AtlasStrategicCommand>(out var strategic) && strategic.Length > 0)
                ProcessStrategicLaunches(ref match, ref map, strategic, shots, projectiles, consumers,
                    SystemAPI.GetComponentLookup<AtlasMissileSiloState>(), submarines, apertures);
            var shields = SystemAPI.GetComponentLookup<EnergyShield>();
            bool hasEconomy = SystemAPI.TryGetSingletonBuffer<SeatEconomy>(out var economies);
            var lances = SystemAPI.GetSingletonBuffer<LaserLance>();
            for (int i = lances.Length-1; i >= 0; i--)
                if (match.Tick - lances[i].Tick >= 3) lances.RemoveAt(i);
            shieldBodies.Clear();
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (shields.TryGetComponent(b.Entity, out var shield) && shield.PoweredSeconds > 0 && b.Hp > 0 &&
                    !(connections.TryGetComponent(b.Entity,out var connection) && connection.Disconnected))
                    shieldBodies.Add(i);
            }
            for (int i = 0; i < bodies.Length && !match.Finished; i++)
            {
                var b = bodies[i];
                var aim = aims[i];
                // 光束可能先改变了另一具躯体或令一席出局，不能沿用失效的瞄准结果。
                bool refresh = seatEliminated || beamKilledAny && aim.Target >= 0 && bodies[aim.Target].Hp <= 0;
                foreach (int index in resizedMothers)
                    if (index == i || bodies[index].Owner.TeamIndex != b.Owner.TeamIndex &&
                        math.distancesq(b.Pose.Position, bodies[index].Pose.Position) <= b.Def.Weapon.Range * b.Def.Weapon.Range)
                    { refresh = true; break; }

                int focusIndex = b.Owner.SeatIndex < focusIndices.Length ? focusIndices[b.Owner.SeatIndex] : -1;
                var opponents = b.Owner.TeamIndex == 0 ? gridTeam1 : gridTeam0;
                if (!CanOperate(b)) aim = Aim.None;
                else if (refresh)
                    aim = SelectAim(ref map, opponents, bodies.AsArray(), b, focusIndex, targetingRules);

                if (aim.TurnHull)
                {
                    // 机甲只能靠双足转身把敌人带入射界，转身也必须重新停稳。
                    float heading = b.Pose.HeadingRadians;
                    Aligned(b.Def.Weapon, b.Def.Identity, aim, ref heading);
                    LandMovement.TryTurn(ref map, ref b, heading);
                    aim = Aim.None;
                }
                // 在舰位移不算轰炸机自行脱离。离舰下一刻才恢复距离判定。
                bool preservePass = b.Weapon.BreakingAway && (b.Boarding || resumedPasses.Contains(b.Id));
                StepWeaponState(ref b, match.Tick);
                if (preservePass) b.Weapon.BreakingAway = true;
                if (b.Def.Weapon.Mode == WeaponMode.Beam)
                {
                    b.Weapon.TargetId = aim.Target < 0 ? 0 : bodies[aim.Target].Id;
                    if (aim.Target >= 0 && Aligned(b.Def.Weapon, b.Def.Identity, aim, ref b.Yaw.WorldYawRadians) &&
                        match.Tick >= b.Weapon.NextFireTick && hasEconomy &&
                        SpendShot(economies, b.Owner.SeatIndex, b.Def.Weapon.EnergyPerShot))
                    {
                        b.Weapon.NextFireTick = match.Tick + (uint)b.Def.Weapon.ReloadTicks;
                        b.Weapon.LastFireTick = match.Tick;
                        b.Weapon.ShotCount++;
                        bodies[i] = b;
                        FireBeam(ref map, opponents, b, aim.Target, aim.Origin, aim.Velocity, seats, economies, shields, lances, ledger,
                            ref match, ref beamKilledAny, ref seatEliminated, resizedMothers, samples);
                        continue;
                    }
                }
                else if (b.Def.Weapon.Mode != WeaponMode.None || b.Weapon.Additional.Length > 0)
                {
                    FireMounts(ref map, ref catalog.Value, opponents, bodies.AsArray(), ref b, aim, focusIndex, targetingRules,
                        shots, projectiles, ref match);
                }
                bodies[i] = b;
            }
            capture.BeginFlight(match.Tick, shots);
            impacts.Clear();
            shotResults.Clear();
            shotResults.Resize(shots.Length, NativeArrayOptions.ClearMemory);
            if (shots.Length > 0 && !match.Finished)
            {
                using var projectileScope = StageDiagnostics.Measure(Stage.Projectile);
                ProcessMissileDefense(ref map, match.Tick, shots, projectiles, ends, capture, consumers,
                    SystemAPI.GetComponentLookup<AtlasMissileDefenseState>(), apertures);
                using var stream=new NativeStream(shots.Length,Allocator.TempJob);
                var flight=new Flight { Map=blueprint, Team0=gridTeam0, Team1=gridTeam1, Bodies=bodies.AsArray(), ShieldBodies=shieldBodies.AsArray(),
                    Shots=shots.AsNativeArray(), Shields=shields, Tick=match.Tick, Seed=match.Seed, Results=shotResults.AsArray(),
                    RecordEnds=ends.IsCreated || samples.IsCreated, Hits=stream.AsWriter() };
                if (shots.Length<32) flight.Run(shots.Length);
                else StageDiagnostics.RunParallel(flight, shots.Length,16);
                var reader=stream.AsReader();
                for(int i=0;i<shots.Length;i++)
                {
                    int count=reader.BeginForEachIndex(i);
                    for(int k=0;k<count;k++)
                    {
                        var hit = reader.Read<Impact>();
                        // 纯表现终点不能进入伤害排序。实际生效的护盾随后覆盖预判落点。
                        if (hit.Victim < 0 && !ends.IsCreated) capture.End(hit);
                        else impacts.Add(hit);
                    }
                    reader.EndForEachIndex();
                }
            }
            MatchResolution.Apply(bodies,impacts,seats,economies,shields,shotResults,hasEconomy,ledger,ref match,
                shots, projectiles, ends, capture);
            if (match.Finished) shots.Clear();
            else
                for (int i = shots.Length-1; i >= 0; i--)
                    if (shotResults[i] != 0) shots.RemoveAtSwapBack(i);
            if (SystemAPI.TryGetSingletonBuffer<LatticeLink>(out var linksBuffer))
            {
                for (int j = 0; j < bodies.Length; j++)
                {
                    var dead = bodies[j];
                    if (dead.Hp > 0 || dead.Def.Identity.NodeKind == LatticeNodeKind.None) continue;
                    for (int k = linksBuffer.Length-1; k >= 0; k--)
                        if (linksBuffer[k].FromId == dead.Id || linksBuffer[k].ToId == dead.Id)
                            linksBuffer.RemoveAt(k);
                }
            }
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            int existingBodyCount = bodies.Length;
            bool hasFissions = SystemAPI.TryGetSingletonBuffer<AmalgamFissionCommand>(out var fissions);
            SystemAPI.TryGetSingletonBuffer<DoctrineOutcome>(out var outcomes);
            if(outcomes.IsCreated)
                foreach(var body in bodies)
                    if(body.IsMother && body.Hp>0 && !mothers[body.Entity].IsDegenerated && body.Mother.IsDegenerated)
                        outcomes.Add(new DoctrineOutcome {Kind=DoctrineOutcomeKind.Degeneration,Actor=body.Id,Seat=body.Owner.SeatIndex,Position=body.Pose.Position});
            if (hasMother || hasFissions && fissions.Length != 0)
            {
                wreckContacts.Clear();
                if (hasMother)
                {
                    foreach (var (id, pose, identity, wreck, entity) in SystemAPI.Query<RefRO<SimId>,
                        RefRO<UnitPose>, RefRO<UnitIdentity>, RefRO<Wreckage>>().WithEntityAccess())
                    {
                        wreckContacts.Add(new AmalgamMechanics.WreckContact
                        {
                            Id = id.ValueRO.Value, Entity = entity, Position = pose.ValueRO.Position,
                            Radius = catalog.Value.GetByIndex(identity.ValueRO.CatalogIndex).ChassisRadius,
                            Mass = wreck.ValueRO.MassValue
                        });
                    }
                }
                float extraction=SystemAPI.TryGetSingleton<LargeMatchMacroConfig>(out var macro)?macro.ExtractionMultiplier:1f;
                AmalgamMechanics.Settle(bodies, wreckContacts, seats, economies, hasEconomy, fissions,
                    hasFissions, outcomes, ref catalog.Value, ref map, ref match, ref ecb, ledger, extraction);
            }
            if (hasEconomy && outcomes.IsCreated)
            {
                for (int i = 0; i < economies.Length; i++)
                {
                    ref var economy = ref economies.ElementAt(i);
                    if (!economy.ReclaimSpike.TryConsume(out var position)) continue;
                    outcomes.Add(new DoctrineOutcome { Kind = DoctrineOutcomeKind.ReclaimSpike,
                        Seat = economy.SeatIndex, Position = position });
                }
            }
            if (hasEconomy) EconomySystem.RefreshAtlasStorage(bodies, seats, economies);
            SystemAPI.SetSingleton(match);
            SystemAPI.TryGetSingletonBuffer<AtlasCollateralLoss>(out var collateral);
            if (SystemAPI.TryGetSingletonBuffer<BattlefieldLoss>(out var losses)) losses.Clear();
            for (int i = 0; i < existingBodyCount; i++)
            {
                var b = bodies[i];
                poses[b.Entity] = b.Pose;
                if (AtlasContainerRules.IsAirTransport(b.Def.Identity.UnitId) && b.Hp > 0)
                    FinishTransportMovement(state.EntityManager, b);
                if (hasDepartures && departures.TryGetComponent(b.Entity, out var departure))
                {
                    if (b.Hp > 0 && b.LeavingFactory) departures[b.Entity] = b.Egress;
                    else
                    {
                        ecb.RemoveComponent<FactoryEgress>(b.Entity);
                        if (b.Hp > 0) ecb.SetComponent(b.Entity, b.Order);
                        if (!b.LeavingFactory && work.IsCreated)
                            RecordDeparture(ref ecb, work, b, departure, match.Tick);
                    }
                }
                else if (rallies.TryGetComponent(b.Entity, out var rally))
                    TrackRally(ref ecb, work, b, rally, match.Tick);
                if (!b.Building.IsSite && (AtlasBuilding.IsEngineer(b.Def.Identity.UnitId) || b.Def.Identity.WalksOnSeabed))
                    SystemAPI.SetComponent(b.Entity, b.Def.Identity);
                if (b.Hp <= 0)
                {
                    if (losses.IsCreated && !b.ClearedByElimination)
                        losses.Add(new BattlefieldLoss
                        {
                            SimId = b.Id, Seat = b.Owner.SeatIndex, Position = b.Pose.Position, Mass = b.Def.Combat.MassCost
                        });
                    if (work.IsCreated && b.Def.Identity.Faction == Faction.Atlas &&
                        (b.Def.Identity.IsStructure || b.Def.Identity.UnitId == AtlasColossusFactory.UnitId) &&
                        !b.ClearedByElimination)
                        MatchResolution.CancelAtlasWork(b, seats, work);
                    if (state.EntityManager.HasBuffer<EmbarkedPassenger>(b.Entity))
                        LosePassengers(ref state, ref ecb, b, ref map, ref catalog.Value, match.Tick, ledger, losses, collateral);
                    if (bays.HasComponent(b.Entity)) ecb.RemoveComponent<AtlasColossusBayState>(b.Entity);
                    if (samples.IsCreated)
                    {
                        var death = new CombatSample { Tick = match.Tick };
                        death.SetUnit(b);
                        samples.Add(death);
                    }
                    MatchResolution.Convert(ref ecb,b,ledger);
                    if (state.EntityManager.HasComponent<AtlasTransportLandingState>(b.Entity))
                        ecb.RemoveComponent<AtlasTransportLandingState>(b.Entity);
                    if (state.EntityManager.HasComponent<AtlasTransportBayState>(b.Entity))
                        ecb.RemoveComponent<AtlasTransportBayState>(b.Entity);
                    if (state.EntityManager.HasComponent<AtlasTransportState>(b.Entity))
                        ecb.RemoveComponent<AtlasTransportState>(b.Entity);
                    if (state.EntityManager.HasBuffer<AtlasTransportTaskEntry>(b.Entity))
                        ecb.RemoveComponent<AtlasTransportTaskEntry>(b.Entity);
                    if (state.EntityManager.HasComponent<AtlasMissileSiloState>(b.Entity))
                        ecb.RemoveComponent<AtlasMissileSiloState>(b.Entity);
                    if (state.EntityManager.HasComponent<AtlasMissileDefenseState>(b.Entity))
                        ecb.RemoveComponent<AtlasMissileDefenseState>(b.Entity);
                    if (state.EntityManager.HasComponent<AtlasSubmarineStrategicState>(b.Entity))
                        ecb.RemoveComponent<AtlasSubmarineStrategicState>(b.Entity);
                    if (state.EntityManager.HasComponent<AtlasStrategicApertureState>(b.Entity))
                        ecb.RemoveComponent<AtlasStrategicApertureState>(b.Entity);
                    if (buildings.HasComponent(b.Entity)) ecb.RemoveComponent<AtlasBuilding>(b.Entity);
                    if (shields.HasComponent(b.Entity)) ecb.RemoveComponent<EnergyShield>(b.Entity);
                    if (consumers.HasComponent(b.Entity)) ecb.RemoveComponent<EnergyConsumer>(b.Entity);
                    if (SystemAPI.HasComponent<WorkAssignment>(b.Entity)) ecb.RemoveComponent<WorkAssignment>(b.Entity);
                    if (SystemAPI.HasComponent<UniversalFactoryState>(b.Entity))
                        ecb.RemoveComponent<UniversalFactoryState>(b.Entity);
                    if (SystemAPI.HasComponent<UniversalFactoryVisualLinks>(b.Entity))
                    {
                        var links = SystemAPI.GetComponent<UniversalFactoryVisualLinks>(b.Entity);
                        DestroyLayer(ref state, ref ecb, links.GantryLand);
                        DestroyLayer(ref state, ref ecb, links.GantryAir);
                        DestroyLayer(ref state, ref ecb, links.GantryNaval);
                        DestroyLayer(ref state, ref ecb, links.ProgressRing);
                        DestroyLayer(ref state, ref ecb, links.BadgeBg);
                        DestroyLayer(ref state, ref ecb, links.LabelLand);
                        DestroyLayer(ref state, ref ecb, links.LabelAir);
                        DestroyLayer(ref state, ref ecb, links.LabelNaval);
                        DestroyLayer(ref state, ref ecb, links.ProgressFill);
                        DestroyLayer(ref state, ref ecb, links.DigitHundreds);
                        DestroyLayer(ref state, ref ecb, links.DigitTens);
                        DestroyLayer(ref state, ref ecb, links.DigitOnes);
                        DestroyLayer(ref state, ref ecb, links.PercentGlyph);
                        ecb.RemoveComponent<UniversalFactoryVisualLinks>(b.Entity);
                    }
                    RemoveLayers(ref state, ref ecb, b.Entity);
                    continue;
                }
                if (b.Def.Identity.UnitId == AtlasColossusFactory.UnitId && bays.TryGetComponent(b.Entity, out var bay))
                {
                    bay.BayOccupied = hasDepartures && HasPassengerLeaving(bodies, b.Id);
                    bays[b.Entity] = bay;
                }
                intel[b.Entity] = b.Intel;
                yaws[b.Entity] = b.Yaw;
                weapons[b.Entity] = b.Weapon;
                health[b.Entity] = new Health { Current = b.Hp };
                if (b.IsMother) mothers[b.Entity] = b.Mother;
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }
        private static void RemoveLayers(ref SystemState state, ref EntityCommandBuffer ecb, Entity entity)
        {
            if (state.EntityManager.HasComponent<EconomyVisualLinks>(entity))
            {
                var links = state.EntityManager.GetComponentData<EconomyVisualLinks>(entity);
                DestroyLayer(ref state,ref ecb,links.Dome);
                DestroyLayer(ref state,ref ecb,links.Alarm);
                DestroyLayer(ref state,ref ecb,links.Badge);
                ecb.RemoveComponent<EconomyVisualLinks>(entity);
            }
            if (state.EntityManager.HasComponent<UnitLayerLinks>(entity))
            {
                var links = state.EntityManager.GetComponentData<UnitLayerLinks>(entity);
                DestroyLayer(ref state,ref ecb,links.ShadowEntity);
                DestroyLayer(ref state,ref ecb,links.ChassisEntity);
                DestroyLayer(ref state,ref ecb,links.TurretEntity);
                DestroyLayer(ref state,ref ecb,links.IconEntity);
                DestroyLayer(ref state,ref ecb,links.RadarSquare);
                DestroyLayer(ref state,ref ecb,links.RadarHeading);
                DestroyLayer(ref state,ref ecb,links.SonarRings);
                DestroyLayer(ref state,ref ecb,links.SonarDiamond);
                ecb.RemoveComponent<UnitLayerLinks>(entity);
            }
        }

        private static void DestroyLayer(ref SystemState state,ref EntityCommandBuffer ecb,Entity layer)
        {
            if (layer != Entity.Null && state.EntityManager.Exists(layer)) ecb.DestroyEntity(layer);
        }

        private bool TryGetField(int3 key, out int offset)
        {
            if (tracking) metrics.Queries++;
            if (goalToOffset.TryGetValue(key,out offset))
            {
                if (tracking) metrics.Hits++;
                return true;
            }
            if (tracking) { metrics.Misses++; metrics.Rebuilds++; }
            offset = fields.Length;
            if(cachedFieldCount==goalToOffset.Capacity) goalToOffset.Capacity*=2;
            goalToOffset.TryAdd(key,offset);
            cachedFieldCount++;
            return false;
        }

        private int Field(ref MapBlueprintBlob map,int2 goal, int profile, NativeArray<TraversalCell> terrain)
        {
            var key = new int3(goal, profile);
            if (TryGetField(key, out int offset)) return offset;
            LandMovement.Integrate(ref map,goal,fields,offset,queue,terrain);
            return offset;
        }
        private int NavalApproach(ref MapBlueprintBlob map, Body ship, Body core, NativeArray<TraversalCell> terrain)
        {
            int area = map.Size.x * map.Size.y;
            // Negative unit IDs keep approach goals separate from nonnegative profile offsets.
            int3 key = new(grid.Cell(core.Pose.Position),-ship.Def.Identity.UnitId);
            if (TryGetField(key, out int offset)) return offset;
            queue.Clear();
            float range = math.min(ship.Def.Weapon.Range,math.max(ship.Def.Combat.OpticalRange,ship.Def.Combat.RadarRange));
            for (int i = 0; i < area; i++)
            {
                int2 cell = new(i % map.Size.x,i / map.Size.x);
                float2 center = ((float2)cell + .5f) * map.CellSize;
                float3 muzzle = new(center.x,map.WaterY + ship.Def.Weapon.MuzzleHeight,center.y);
                bool reachable = math.distance(center,core.Pose.Position) <= range &&
                    UnitPlacement.At(ref map, ship.Def, center).Allowed &&
                    Ballistics.Solve(core.Center-muzzle,ship.Def.Weapon,out var velocity,out float time) &&
                    !MapQuery.IsBallisticPathBlocked(ref map,muzzle,velocity,ship.Def.Weapon.Gravity,time);
                fields.Add(reachable ? 0 : -1);
                if (reachable) queue.Add(cell);
            }
            LandMovement.Flood(ref map,fields,offset,queue,terrain);
            return offset;
        }

        private struct MoveIntent : System.IComparable<MoveIntent>
        {
            public int Index, Field, Cost;
            public TraversalCell Terrain;
            public float2 Destination;
            public int CompareTo(MoveIntent other)
            {
                int order = Cost.CompareTo(other.Cost);
                return order == 0 ? Index.CompareTo(other.Index) : order;
            }
        }

        private void PlanMove(ref MapBlueprintBlob map,int index,Body b,int profile,NativeArray<TraversalCell> terrain)
        {
            int2 c = grid.Cell(b.Pose.Position);
            if (math.any(c < 0 | c >= map.Size)) return;
            int slot = c.y*map.Size.x+c.x;
            var edges = terrain[slot];
            bool air = b.Def.Identity.Domain == CombatDomain.Air;
            bool offCenter = !edges.Allowed && (air || b.Def.Identity.Domain is CombatDomain.Submerged or CombatDomain.SeaSurface ||
                map.HeightField.IsCreated && (b.Def.Identity.Hover || b.Def.Identity.IsAmphibious));
            if (offCenter) edges = TraversalCell.Departure(ref map, b.Def, b.Pose.Position);
            if (air)
            {
                float2 goal = ((float2)b.Order.GoalCell + .5f) * map.CellSize;
                if (!b.Order.HasGoal)
                {
                    float bestDistance = float.PositiveInfinity;
                    foreach (int core in cores)
                    {
                        var enemy = bodies[core];
                        if (b.Def.Identity.Faction == Faction.Atlas &&
                            (enemy.Intel.ForTeam(b.Owner.TeamIndex).Mask & IntelMask.Optical) == 0) continue;
                        float distance = math.distancesq(b.Pose.Position,enemy.Pose.Position);
                        if (enemy.Owner.TeamIndex == b.Owner.TeamIndex || distance >= bestDistance) continue;
                        bestDistance = distance;
                        goal = enemy.Pose.Position;
                    }
                    if (!math.isfinite(bestDistance)) return;
                }
                int2 target = grid.Cell(goal);
                if (goal.Equals(b.Pose.Position) || !DomainMovement.CanOccupy(ref map, target, CombatDomain.Air)) return;
                if (!FlightPlacement.ClearsTerrain(ref map, b.Def) &&
                    !UnitPlacement.Sweep(ref map, b.Def, b.Pose.Position, goal).Allowed)
                {
                    int route = Field(ref map, target, profile, terrain);
                    int cost = offCenter ? EntryCost(route, c, edges, map.Size.x) : fields[route + slot];
                    if (cost > 0)
                    {
                        moves.Add(new MoveIntent { Index = index, Field = route, Cost = cost, Terrain = edges });
                        return;
                    }
                }
                // With no bypass, a manual order still advances to the last legal step.
                moves.Add(new MoveIntent { Index = index, Field = -1, Destination = goal });
                return;
            }
            if(b.Order.HasGoal && math.all(b.Order.GoalCell==c))
            {
                float2 destination=b.Order.HasDestination && math.all(grid.Cell(b.Order.Destination)==c)
                    ? b.Order.Destination : b.Def.Identity.Domain==CombatDomain.SeaSurface
                        ? ((float2)c+.5f)*map.CellSize : b.Pose.Position;
                if(math.any(destination!=b.Pose.Position))
                    moves.Add(new MoveIntent { Index=index, Field=-1, Destination=destination });
                return;
            }
            int field = -1, best = int.MaxValue;
            if (b.Order.HasGoal) field = Field(ref map,b.Order.GoalCell,profile,terrain);
            else for (int j = 0; j < cores.Length; j++)
            {
                var enemy = bodies[cores[j]];
                if (enemy.Owner.TeamIndex == b.Owner.TeamIndex) continue;
                if (b.Def.Identity.Faction == Faction.Atlas &&
                    (enemy.Intel.ForTeam(b.Owner.TeamIndex).Mask & IntelMask.Optical) == 0) continue;
                var goal = grid.Cell(enemy.Pose.Position);
                int f;
                if (math.all(goal >= 0 & goal < map.Size) && terrain[goal.y * map.Size.x + goal.x].Allowed)
                    f = Field(ref map,goal,profile,terrain);
                else if (b.Def.Identity.Domain == CombatDomain.SeaSurface && Matches(b.Def.Weapon.TargetDomains,enemy.Def.Identity.Domain))
                    f = NavalApproach(ref map,b,enemy,terrain);
                else continue;
                int cost = offCenter ? EntryCost(f, c, edges, map.Size.x) : fields[f+slot];
                if (cost >= 0 && cost < best) { best = cost; field = f; }
            }
            if (field < 0) return;
            int current = offCenter ? EntryCost(field, c, edges, map.Size.x) : fields[field+slot];
            if(current==0 && b.Order.HasDestination && math.all(grid.Cell(b.Order.Destination)==c))
                moves.Add(new MoveIntent {Index=index,Field=-1,Destination=b.Order.Destination});
            else if (current == 0 && b.Def.Identity.Domain == CombatDomain.SeaSurface)
                moves.Add(new MoveIntent { Index=index, Field=-1, Destination=((float2)c+.5f)*map.CellSize });
            if (current > 0) moves.Add(new MoveIntent { Index = index, Field = field, Cost = current, Terrain = edges });
        }

        int EntryCost(int field, int2 cell, TraversalCell edges, int width) =>
            EntryCost(fields, field, cell, edges, width);

        internal static int EntryCost(NativeList<int> fields, int field, int2 cell, TraversalCell edges, int width)
        {
            int best = int.MaxValue;
            for (int d = 0; d < 4; d++)
            {
                if (!edges.CanCross(d)) continue;
                int2 next = cell + TraversalCell.Direction(d);
                int distance = fields[field + next.y * width + next.x];
                if (distance >= 0) best = math.min(best, distance + edges.Cost(d));
            }
            return best == int.MaxValue ? -1 : best;
        }

        [BurstCompile]
        private struct MoveEvaluateJob : IJobParallelFor
        {
            public BlobAssetReference<MapBlueprintBlob> Map;
            [ReadOnly] public SpatialGrid Grid;
            [ReadOnly] public NativeArray<Body> Bodies;
            [ReadOnly] public NativeArray<int> Fields;
            [ReadOnly] public NativeArray<MoveIntent> Moves;
            [WriteOnly] public NativeArray<UnitPose> Results;
            public bool Large;
            public uint Tick;

            public void Execute(int m)
            {
                using var jobScope = StageDiagnostics.ExecuteJob();
                var intent = Moves[m];
                var b = Bodies[intent.Index];
                Move(ref Map.Value, Grid, Bodies, Fields, intent, ref b, Large, Tick);
                Results[m] = b.Pose;
            }
        }

        private static void Move(ref MapBlueprintBlob map, SpatialGrid grid, NativeArray<Body> bodies, NativeArray<int> fields,
            MoveIntent intent, ref Body b,bool large,uint tick)
        {
            int2 c = grid.Cell(b.Pose.Position);
            if (intent.Field < 0)
            {
                LandMovement.Advance(ref map,ref grid,bodies,intent.Index,ref b,intent.Destination);
                return;
            }
            int field=intent.Field, current=intent.Cost, index=intent.Index;
            bool pinched = false;
            for (int pass = 0; pass < 3; pass++)
            {
                if (pass > 0 && !pinched) break;
                for (int k = 0; k < 4; k++)
                {
                    if (!intent.Terrain.CanCross(k)) continue;
                    int2 next = c + TraversalCell.Direction(k);
                    if (!LandMovement.FollowsField(intent.Terrain, k, current,
                        fields[field + next.y * map.Size.x + next.x], pass)) continue;
                    float2 target = ((float2)next + .5f) * map.CellSize;
                    if (b.Def.Identity.Domain == CombatDomain.Land)
                    {
                        var edge = new BuildingClearance(c, next, map.CellSize, b.Def.ChassisRadius);
                        float2 start = ((float2)c + .5f) * map.CellSize;
                        float pad = b.Def.ChassisRadius + map.CellSize * .5f + .05f;
                        var nearby = grid.Query(math.min(start, target) - pad, math.max(start, target) + pad);
                        while (nearby.Next(out int j))
                        {
                            var other = bodies[j];
                            var id = other.Def.Identity;
                            if (other.Hp <= 0 || !id.IsStructure || id.Faction != Faction.Atlas ||
                                id.Domain == CombatDomain.Air) continue;
                            edge.Include(BuildingGrid.At(id.UnitId, other.Pose.Position, map.CellSize));
                        }
                        if (!edge.Opening(ref map, b.Def, out target))
                        {
                            pinched = true;
                            continue;
                        }
                        // Align before crossing an offset opening, not halfway through its jamb.
                        float2 across = math.abs(((float2)(next - c)).yx);
                        float offset = math.dot(target - b.Pose.Position, across);
                        if (math.abs(offset) > .05f && edge.NeedsAlignment(b.Pose.Position))
                            target = b.Pose.Position + across * offset;
                        // A longer step must go around the obstacle, not reverse down the approach.
                        if (pass > 0 && math.dot(target - b.Pose.Position, (float2)(b.Order.GoalCell - c)) < 0)
                            continue;
                    }
                    if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,target)) return;
                }
            }
            if (pinched) return;
            if (!intent.Terrain.Allowed) return;
            // Center the footprint before a turn or a narrow ramp entry.
            float2 center = ((float2)c + .5f)*map.CellSize;
            if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,center)) return;
            for (int k = 0; k < 4; k++)
            {
                int d = (k + index + (large?(int)(tick&3):0)) % 4;
                if (!intent.Terrain.CanCross(d)) continue;
                int2 next = c + TraversalCell.Direction(d);
                if (fields[field + next.y*map.Size.x+next.x] != current) continue;
                if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,((float2)next+.5f)*map.CellSize) || large) return;
            }
        }
        private static bool Matches(CombatDomainMask mask, CombatDomain domain) =>
            mask == 0 || ((int)mask & (1 << (int)domain)) != 0;

        private struct Aim
        {
            public int Target;
            public bool Point, TurnHull;
            public float3 Origin, Velocity;
            public float2 Destination;
            public float Time;
            public readonly bool Valid => Target >= 0 || Point;
            public static Aim None => new() { Target = -1 };
        }
        [BurstCompile]
        private struct Targeting : IJobParallelFor
        {
            public BlobAssetReference<MapBlueprintBlob> Map;
            [ReadOnly] public SpatialGrid Team0, Team1;
            [ReadOnly] public NativeArray<Body> Bodies;
            [WriteOnly] public NativeArray<Aim> Results;
            public bool Movement;
            public FixedList64Bytes<int> FocusIndices;
            public ContactTargetingRules Rules;
            public void Evaluate()
            {
#if UNITY_EDITOR
                // 只计批量索敌。移动前和开火前的调用累计，后者也计入战斗结算。
                using var targetingScope = StageDiagnostics.Measure(Stage.Targeting);
#endif
                if (Bodies.Length < 64) this.Run(Bodies.Length);
                else StageDiagnostics.RunParallel(this, Bodies.Length,32);
            }
            public void Execute(int i)
            {
                using var jobScope = StageDiagnostics.ExecuteJob();
                var b=Bodies[i];
                if (Movement && (b.Order.HasGoal || b.Def.Identity.IsStructure || b.Def.Combat.MoveSpeed == 0))
                {
                    Results[i] = Aim.None;
                    return;
                }
                Results[i] = SelectAim(ref Map.Value, b.Owner.TeamIndex == 0 ? Team1 : Team0, Bodies, b,
                    !Movement && b.Owner.SeatIndex < FocusIndices.Length ? FocusIndices[b.Owner.SeatIndex] : -1, Rules);
            }
        }

        private static int Acquire(ref MapBlueprintBlob map,SpatialGrid grid,NativeArray<Body> bodies,Body b,
            int focusIndex, ContactTargetingRules rules, int mountIndex, FixedList32Bytes<int> assigned,
            out float3 origin,out float3 velocity,out float time,out float2 destination)
        {
            var weapon = b.Def.Weapon;
            origin = default;
            destination = default;
            velocity = default;
            time = 0;
            if (b.LeavingFactory || weapon.Mode == WeaponMode.None || b.Hp <= 0) return -1;
            int best = -1;
            float limit = weapon.Range * weapon.Range;
            // 只影响接到命令的射手。每刻重新查本队目视，失联、移位或不能瞄准就按常规选敌。
            if (b.Order.FocusVisibleCore)
            {
                var cell = grid.Cell(b.Order.CorePosition);
                var candidates = grid.QueryCells(cell, cell);
                while (candidates.Next(out int index))
                {
                    var enemy = bodies[index];
                    var echo = enemy.Intel.ForTeam(b.Owner.TeamIndex);
                    if ((echo.Mask & IntelMask.Optical) == 0 || math.any(echo.Position != b.Order.CorePosition) ||
                        math.any(enemy.Pose.Position != b.Order.CorePosition) ||
                        !enemy.Def.Identity.IsCommandCore || enemy.Hp <= 0 || enemy.Owner.TeamIndex == b.Owner.TeamIndex)
                        continue;
                    if (!TryAim(ref map, b, enemy, math.distancesq(b.Pose.Position, enemy.Pose.Position),
                        out origin, mountIndex, out var aimed, out var flight, out var point)) continue;
                    velocity = aimed;
                    time = flight;
                    destination = point;
                    return index;
                }
            }
            if (focusIndex >= 0)
            {
                var enemy = bodies[focusIndex];
                if (enemy.Hp > 0 && enemy.Owner.TeamIndex != b.Owner.TeamIndex &&
                    (b.Def.Identity.Faction != Faction.Atlas ||
                     (enemy.Intel.ForTeam(b.Owner.TeamIndex).Mask & IntelMask.Optical) != 0) &&
                    TryAim(ref map, b, enemy, math.distancesq(b.Pose.Position, map.HeightField.IsCreated
                        ? enemy.Intel.ForTeam(b.Owner.TeamIndex).Position : enemy.Pose.Position), out origin,
                        mountIndex, out var focusedVelocity, out var focusedTime, out var focusedPoint))
                {
                    velocity = focusedVelocity;
                    time = focusedTime;
                    destination = focusedPoint;
                    return focusIndex;
                }
            }
            var center = math.clamp(grid.Cell(b.Pose.Position), 0, grid.Size-1);
            int maxRing = math.min(math.cmax(grid.Size)-1,(int)math.ceil(weapon.Range/grid.CellSize));
            for (int r = 0; r <= maxRing; r++)
            {
                float lower = math.max(0f,(r-1)*grid.CellSize-grid.MaxRadius);
                if (best >= 0 && lower*lower > limit) break;
                for (int y = math.max(0,center.y-r); y <= math.min(grid.Size.y-1,center.y+r); y++)
                {
                    bool edge = math.abs(y-center.y) == r;
                    int stride = edge ? 1 : 2*r;
                    for (int x = edge ? math.max(0,center.x-r) : center.x-r; x <= math.min(grid.Size.x-1,center.x+r); x += stride)
                    {
                        if (x < 0) continue;
                        for (int j = grid.Heads[y*grid.Size.x+x]; j >= 0; j = grid.Next[j])
                        {
                            var enemy = bodies[j];
                            float2 position = map.HeightField.IsCreated
                                ? enemy.Intel.ForTeam(b.Owner.TeamIndex).Position : enemy.Pose.Position;
                            float dist = math.distancesq(b.Pose.Position, position);
                            if (enemy.Owner.TeamIndex == b.Owner.TeamIndex || enemy.Hp <= 0 || dist > limit ||
                                AlreadyAssigned(assigned, j) ||
                                (dist == limit && best >= 0 && !PreferAtEqualRange(b.Owner, enemy, bodies[best], rules))) continue;
                            if (!TryAim(ref map,b,enemy,dist,out var muzzle,mountIndex,out float3 v,out float t,out var point)) continue;
                            best = j;
                            origin = muzzle;
                            limit = dist;
                            velocity = v;
                            time = t;
                            destination = point;
                        }
                    }
                }
            }
            return best;
        }

        // 精确等距时才看探测方式。两处均已目视则维持原规则，匿名回波不按真实身份排序。
        static bool PreferAtEqualRange(UnitSeatTeam shooter, in Body candidate, in Body current,
            ContactTargetingRules rules)
        {
            if ((rules.AnonymousTieSeats & (1 << shooter.SeatIndex)) == 0) return candidate.Id < current.Id;
            var a = candidate.Intel.ForTeam(shooter.TeamIndex);
            var b = current.Intel.ForTeam(shooter.TeamIndex);
            bool visible = (a.Mask & IntelMask.Optical) != 0;
            if (visible != ((b.Mask & IntelMask.Optical) != 0)) return visible;
            if (visible) return candidate.Id < current.Id;
            return a.Position.x != b.Position.x ? a.Position.x < b.Position.x : a.Position.y < b.Position.y;
        }

        // For a live opposing pair. Passing this check does not guarantee a clear 3D path.
        public static bool IsCandidate(in UnitDefinitionBlob source, in UnitDefinitionBlob target,
            float horizontalDistanceSq, IntelMask contact)
        {
            var weapon = source.Weapon;
            IntelMask sensor = target.Identity.Domain switch
            {
                CombatDomain.SeaSurface => IntelMask.Radar | IntelMask.Sonar,
                CombatDomain.Submerged => IntelMask.Sonar,
                _ => IntelMask.Radar
            };
            return weapon.Mode != WeaponMode.None && InRange(weapon, horizontalDistanceSq) &&
                Matches(weapon.TargetDomains, target.Identity.Domain) &&
                source.Space.AllowsTarget(target.Space.Band) &&
                (contact & (IntelMask.Optical | sensor)) != 0;
        }

        // 只用目视观测到的位置、高度和静态地形判断能否瞄准。实际选敌、开火与命中仍由仿真结算。
        public static bool CanAimAtVisibleTarget(ref MapBlueprintBlob map, in UnitDefinitionBlob source,
            in UnitPose pose, in UnitDefinitionBlob target, in UnitPose observed, IntelMask contact,
            float2 motion = default)
        {
            bool colossus = source.Identity.UnitId == AtlasColossusFactory.UnitId;
            int first = FirstMount(source);
            int end = colossus && map.HeightField.IsCreated ? (first == 4 ? 6 : 4) : first + 1;
            for (int i = first; i < end; i++)
                if (TryGetVisibleShot(ref map, source, pose, target, observed, contact,
                    i, out _, out _, out _, motion)) return true;
            return false;
        }

        public static bool TryGetVisibleShot(ref MapBlueprintBlob map, in UnitDefinitionBlob source,
            in UnitPose pose, in UnitDefinitionBlob target, in UnitPose observed, IntelMask contact,
            int mountIndex, out float3 origin, out float3 velocity, out float time, float2 motion = default)
        {
            origin = Muzzle(ref map, source, pose);
            velocity = default;
            time = 0;
            if ((contact & IntelMask.Optical) == 0 || !InsideArc(source.Weapon, pose, observed.Position))
                return false;
            float distanceSq = math.distancesq(pose.Position, observed.Position);
            if (map.HeightField.IsCreated)
                return AimAtStructure(ref map, source, pose, target, observed, motion, distanceSq,
                    mountIndex, out origin, out velocity, out time, out _);
            return TryAim(ref map, source, target, distanceSq, contact, origin, observed.Center, out velocity, out time) &&
                MuzzleClearsWater(source, pose, mountIndex, map.WaterY, velocity);
        }

        static float3 Muzzle(ref MapBlueprintBlob map, in UnitDefinitionBlob unit, in UnitPose pose)
        {
            var origin = pose.Center;
            if (!unit.Weapon.Waterborne) origin.y = pose.BottomY(unit.Space) + unit.Weapon.MuzzleHeight;
            else if (unit.Identity.Domain == CombatDomain.Air) origin.y = map.WaterY;
            else if (unit.Identity.Domain == CombatDomain.SeaSurface) origin.y = map.WaterY - .15f;
            return origin;
        }

        static bool TryAim(ref MapBlueprintBlob map, in UnitDefinitionBlob source, in UnitDefinitionBlob target,
            float distanceSq, IntelMask contact, float3 origin, float3 aim, out float3 v, out float t)
        {
            var weapon = source.Weapon;
            v = default;
            t = 0;
            if (!IsCandidate(source, target, distanceSq, contact)) return false;
            if (weapon.Waterborne && target.Identity.Domain == CombatDomain.SeaSurface) aim.y = map.WaterY;
            v = aim-origin;
            t = 1;
            bool beam = weapon.Mode == WeaponMode.Beam;
            if (!beam && !Ballistics.Solve(v,weapon,out v,out t)) return false;
            if (MapQuery.TryGetBallisticTerrainHit(ref map,origin,v,beam ? 0 : weapon.Gravity,t,weapon.Waterborne,out _)) return false;
            return true;
        }

        private static bool SpendShot(DynamicBuffer<SeatEconomy> economies, byte seat, float cost)
        {
            for (int i = 0; i < economies.Length; i++)
            {
                var economy = economies[i];
                if (economy.SeatIndex != seat) continue;
                if (!economy.UsesEnergy || economy.EnergyStalled || economy.EnergyStored < cost) return false;
                economy.EnergyStored -= cost;
                economy.EnergySpent += cost;
                economy.SettledEnergySpent += cost;
                economies[i] = economy;
                return true;
            }
            return false;
        }

        private static bool HasIndex(NativeList<int> indices,int index)
        {
            foreach(int value in indices) if(value==index) return true;
            return false;
        }

        private void FireBeam(ref MapBlueprintBlob map, SpatialGrid opponents, Body shooter,int target,float3 origin,float3 segment,DynamicBuffer<SeatState> seats,
            DynamicBuffer<SeatEconomy> economies,ComponentLookup<EnergyShield> shields,DynamicBuffer<LaserLance> lances,
            DynamicBuffer<SeatLedger> ledger, ref MatchState match,ref bool killed,ref bool eliminated,NativeList<int> resized, DynamicBuffer<CombatSample> samples)
        {
            float fraction = 1;
            if (map.HeightField.IsCreated)
            {
                target = -1;
                float2 end = origin.xz + segment.xz;
                var candidates = opponents.Query(math.min(origin.xz, end), math.max(origin.xz, end));
                while (candidates.Next(out int index))
                {
                    var body = bodies[index];
                    if (body.Hp <= 0 || body.Owner.TeamIndex == shooter.Owner.TeamIndex ||
                        !MatchResolution.ReachableBody(body, true, map.WaterY, shooter.Def.Weapon.Waterborne,
                            shooter.Def.Weapon.TargetDomains,
                            out float bottom, out float top) ||
                        !Ballistics.BodyHit(origin, segment, 0, 1, body, bottom, top, out float entry)) continue;
                    if (entry < fraction || entry == fraction && (target < 0 || index < target))
                    {
                        fraction = entry;
                        target = index;
                    }
                }
            }
            int interceptor = -1;
            foreach (int index in shieldBodies)
            {
                var body = bodies[index];
                if (body.Hp <= 0 || body.Owner.TeamIndex == shooter.Owner.TeamIndex) continue;
                var shield = shields[body.Entity];
                if (shield.Current <= 0 || shield.PoweredSeconds <= 0) continue;
                if (ShieldEntry(origin, segment, 0, 1, body, shield.Radius, out float entry) &&
                    (entry < fraction || interceptor < 0 && entry == fraction))
                {
                    fraction = entry;
                    interceptor = index;
                }
            }
            lances.Add(new LaserLance { ShotId = ++match.NextShotId, Tick = match.Tick, SeatIndex = shooter.Owner.SeatIndex,
                SourceId = shooter.Id, HitId = interceptor >= 0 ? bodies[interceptor].Id : target >= 0 ? bodies[target].Id : 0,
                Start = origin, End = origin + segment*fraction });
            if (samples.IsCreated)
            {
                var beam = new CombatSample
                {
                    Beam = true, Tick = match.Tick, Point = origin + segment * fraction,
                    Round = new Projectile { ShotId = match.NextShotId, LaunchTick = match.Tick,
                        SourceId = shooter.Id, SourceSeat = shooter.Owner.SeatIndex, Team = shooter.Owner.TeamIndex,
                        Origin = origin, Velocity = segment },
                    Collision = interceptor >= 0 ? ProjectileImpact.Shield :
                        target >= 0 ? ProjectileImpact.Body : ProjectileImpact.Terrain
                };
                if (interceptor >= 0 || target >= 0) beam.SetUnit(bodies[interceptor >= 0 ? interceptor : target]);
                samples.Add(beam);
            }
            if (interceptor >= 0)
                MatchResolution.Absorb(bodies[interceptor],shooter.Def.Weapon.Damage,match.Tick,shields,economies,true,shooter.Owner,ledger);
            else if (target >= 0)
            {
                var victim = bodies[target];
                MatchResolution.Damage(ref victim, shooter.Def.Weapon.Damage, shooter.Owner, ledger);
                bodies[target] = victim;
                if (victim.Hp<=0)
                {
                    killed=true;
                    MatchResolution.ResolveDeaths(bodies,seats,ledger,ref match);
                    foreach(var seat in seats)
                        if(seat.LiveCores==0 && seat.EliminationTick==match.Tick) eliminated=true;
                    if(victim.Def.Combat.DetonationDamage>0)
                        for(int i=0;i<bodies.Length;i++)
                            if(bodies[i].IsMother && bodies[i].Hp>0 && !HasIndex(resized,i)) resized.Add(i);
                }
                else if(victim.IsMother && !HasIndex(resized,target)) resized.Add(target);
            }
        }

        [BurstCompile]
        private struct Flight : IJobParallelFor
        {
            public BlobAssetReference<MapBlueprintBlob> Map;
            [ReadOnly] public SpatialGrid Team0, Team1;
            [ReadOnly] public NativeArray<Body> Bodies;
            [ReadOnly] public NativeArray<int> ShieldBodies;
            [ReadOnly] public NativeArray<Projectile> Shots;
            [ReadOnly] public ComponentLookup<EnergyShield> Shields;
            public uint Tick, Seed;
            public NativeArray<byte> Results;
            public bool RecordEnds;
            public NativeStream.Writer Hits;
            public void Execute(int i)
            {
                using var jobScope = StageDiagnostics.ExecuteJob();
                Hits.BeginForEachIndex(i);
                if (Results[i] != 2 && Fly(ref Map.Value,Shots[i].Team==0?Team1:Team0,Bodies,ShieldBodies,
                    ref Hits,Shots[i],i,Tick,Seed,Shields,RecordEnds)) Results[i] = 1;
                Hits.EndForEachIndex();
            }
        }

        private static bool ShieldEntry(float3 start, float3 velocity, float gravity, float duration,
            in Body body, float radius, out float entry)
        {
            var center = body.Center;
            if (body.Def.Identity.IsStructure) center.y = body.BottomY;
            return Ballistics.DomeEntry(start, velocity, gravity, duration, center, radius, out entry,
                body.Def.Identity.Faction == Faction.Atlas);
        }

        // 先记下本步每一面可能挡住弹体的护盾。另一发弹体可能更早破盾，最终拦截由结算顺序决定。
        private static void ShieldCrossings(NativeArray<Body> bodies, NativeArray<int> shieldBodies,
            ComponentLookup<EnergyShield> shields, ref NativeStream.Writer impacts, Projectile shot, int slot,
            float3 start, float3 velocity, float duration, float offset, float hit, bool hitBody)
        {
            if (shieldBodies.Length == 0) return;
            float3 end = Ballistics.Position(start, velocity, shot.Gravity, duration);
            foreach (int index in shieldBodies)
            {
                var body = bodies[index];
                if (body.Owner.TeamIndex == shot.Team) continue;
                var shield = shields[body.Entity];
                float2 from = math.min(start.xz, end.xz) - shield.Radius;
                float2 to = math.max(start.xz, end.xz) + shield.Radius;
                if (math.any(body.Pose.Position < from) || math.any(body.Pose.Position > to)) continue;
                if (ShieldEntry(start, velocity, shot.Gravity, duration, body, shield.Radius, out float t) &&
                    (t < hit || t == hit && hitBody) && offset + t < shield.PoweredSeconds)
                    impacts.Write(new Impact(offset + t, shot, index, slot,
                        Ballistics.Position(start, velocity, shot.Gravity, t), ProjectileImpact.Shield));
            }
        }

        private static bool Fly(ref MapBlueprintBlob map, SpatialGrid grid, NativeArray<Body> bodies,
            NativeArray<int> shieldBodies, ref NativeStream.Writer impacts, Projectile shot, int slot,
            uint tick, uint seed, ComponentLookup<EnergyShield> shields, bool recordEnds)
        {
            float age = (tick - shot.LaunchTick) / (float)MatchState.TickRate;
            float dt = math.min(1f / MatchState.TickRate, shot.Lifetime - age);
            if (dt <= 0)
            {
                if (recordEnds) impacts.Write(new Impact(0, shot, -1, slot,
                    shot.PositionAt(shot.Lifetime), ProjectileImpact.Expired));
                return true;
            }

            float offset = 0;
            if (age < shot.DropSeconds)
            {
                // 航空鱼雷先在投放点垂直入水，同一步余下时间才沿预定水中直线航行。
                offset = math.min(dt, shot.DropSeconds - age);
                var drop = new float3(0, (shot.Origin.y - shot.LaunchHeight) / shot.DropSeconds, 0);
                ShieldCrossings(bodies, shieldBodies, shields, ref impacts, shot, slot, shot.PositionAt(age),
                    drop, offset, 0, float.PositiveInfinity, false);
                if (offset >= dt) return false;
                dt -= offset;
                age = shot.DropSeconds;
            }

            float3 start = shot.PositionAt(age);
            float3 v = shot.Velocity - new float3(0, shot.Gravity * (age - shot.DropSeconds), 0);
            float3 end = Ballistics.Position(start, v, shot.Gravity, dt);
            bool terrain = MapQuery.TryGetBallisticTerrainHit(ref map, start, v, shot.Gravity, dt,
                shot.Waterborne, out float hit);
            if (!terrain) hit = float.PositiveInfinity;
            bool water = false;
            float waterHit = 0;
            if (!shot.Waterborne && TryWaterHit(ref map, start, v, shot.Gravity, dt, end.y,
                out waterHit) && waterHit < hit)
            {
                terrain = true;
                hit = waterHit;
                water = true;
            }

            // 跨刻浮点舍入可能使上一段止于水面上方、下一段起于水面下方。
            bool atStrategicAim = false;
            if (shot.StrategicTier != StrategicMissileTier.None && shot.Gravity > 0 &&
                shot.AimDuration > 0 && age + dt >= shot.AimDuration)
            {
                terrain = true;
                float aimTime = math.clamp(shot.AimDuration - age, 0, dt);
                hit = math.min(hit, aimTime);
                atStrategicAim = hit == aimTime;
            }

            int victim = -1;
            var candidates = grid.Query(math.min(start.xz, end.xz), math.max(start.xz, end.xz));
            while (candidates.Next(out int j))
            {
                var b = bodies[j];
                if (b.Owner.TeamIndex == shot.Team || b.Hp <= 0 ||
                    !MatchResolution.ReachableBody(b, map.HeightField.IsCreated, map.WaterY, shot.Waterborne,
                        shot.TargetDomains, out float bottom, out float top) ||
                    !Ballistics.BodyHit(start, v, shot.Gravity, dt, b, bottom, top, out float t)) continue;
                if (t < hit || t == hit && victim >= 0 && j < victim) { hit = t; victim = j; }
            }
            ShieldCrossings(bodies, shieldBodies, shields, ref impacts, shot, slot, start, v, dt, offset, hit, victim >= 0);
            if (victim < 0 && !terrain)
            {
                bool expired = age + dt >= shot.Lifetime;
                if (!expired && MapQuery.TryGetSurfaceHeight(ref map, end.xz, out _)) return false;
                if (recordEnds) impacts.Write(new Impact(offset + dt, shot, -1, slot, end,
                    expired ? ProjectileImpact.Expired : ProjectileImpact.OutOfBounds));
                return true;
            }
            var point = Ballistics.Position(start, v, shot.Gravity, hit);
            var collision = victim >= 0 ? ProjectileImpact.Body : ProjectileImpact.Terrain;
            float time = offset + hit;
            // 战略弹在预定时刻强制落地。浮点余差可能使弹心略高于水线，只修正表现介质。
            bool waterEnd = victim < 0 && recordEnds && (water && hit == waterHit ||
                atStrategicAim && math.abs(point.y - map.WaterY) <= .01f &&
                CombatHeight(ref map, point.xz, out float bed) && bed < map.WaterY);
            if (victim >= 0 || recordEnds) impacts.Write(new Impact(time, shot, victim, slot, point, collision,
                water: waterEnd));
            if (shot.SplashRadius <= 0 || victim < 0 && shot.TargetDomains == CombatDomainMask.Air ||
                shot.GroundSplashOnly && victim >= 0 && bodies[victim].Def.Identity.Domain != CombatDomain.Land)
                return true;

            candidates = grid.Query(point.xz - shot.SplashRadius, point.xz + shot.SplashRadius);
            while (candidates.Next(out int j))
            {
                var other = bodies[j];
                if (j == victim || other.Hp <= 0 || other.Owner.TeamIndex == shot.Team ||
                    !MatchResolution.ReachableBody(other, map.HeightField.IsCreated, map.WaterY, shot.Waterborne,
                        shot.TargetDomains, out _, out _) ||
                    shot.GroundSplashOnly && other.Def.Identity.Domain != CombatDomain.Land) continue;
                float distanceSq = math.distancesq(point, other.Center);
                if (distanceSq > shot.SplashRadius * shot.SplashRadius) continue;
                uint tie = math.hash(new uint3(seed, shot.ShotId, other.Id));
                impacts.Write(new Impact(time, shot, j, slot, point, collision, true, distanceSq, tie));
            }
            return true;
        }
    }
}
