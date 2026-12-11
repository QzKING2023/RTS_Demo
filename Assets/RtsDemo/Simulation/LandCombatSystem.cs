using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    [BurstCompile, UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    public partial struct LandCombatSystem : ISystem
    {
        private NativeList<Body> bodies;
        private NativeList<int> fields, cores;
        private NativeList<MoveIntent> moves;
        private NativeList<int2> queue, goals;
        private NativeList<Impact> impacts;
        private NativeList<byte> shotResults;
        private NativeList<int> shieldBodies;
        private SpatialGrid grid;
        private BlobAssetReference<MapBlueprintBlob> fieldMap;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<MatchState>();
            state.RequireForUpdate<MapBlueprintSingleton>();
            state.RequireForUpdate<UnitCatalogSingleton>();
            bodies = new(Allocator.Persistent);
            cores = new(Allocator.Persistent);
            moves = new(Allocator.Persistent);
            fields = new(Allocator.Persistent);
            queue = new(Allocator.Persistent);
            goals = new(Allocator.Persistent);
            impacts = new(Allocator.Persistent);
            shotResults = new(Allocator.Persistent);
            shieldBodies = new(Allocator.Persistent);
            grid.Buckets = new(64,Allocator.Persistent);
        }
        public void OnDestroy(ref SystemState state)
        {
            bodies.Dispose();
            cores.Dispose();
            moves.Dispose();
            fields.Dispose();
            queue.Dispose();
            goals.Dispose();
            impacts.Dispose();
            shotResults.Dispose();
            shieldBodies.Dispose();
            grid.Buckets.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var match = SystemAPI.GetSingleton<MatchState>();
            if (match.Finished) return;
            match.Tick++;
            var blueprint = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            ref var map = ref blueprint.Value;
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            bodies.Clear();
            grid.Buckets.Clear();
            grid.CellSize = map.CellSize;
            grid.MaxRadius = 0;
            foreach (var (id, identity, hp, entity) in SystemAPI.Query<RefRO<SimId>,RefRO<UnitIdentity>,RefRO<Health>>().WithEntityAccess())
            {
                var b = new Body
                {
                    Id = id.ValueRO.Value, Entity = entity, Hp = hp.ValueRO.Current,
                    Def = catalog.Value.GetByIndex(identity.ValueRO.CatalogIndex),
                    Pose = SystemAPI.GetComponent<UnitPose>(entity), Owner = SystemAPI.GetComponent<UnitSeatTeam>(entity),
                    Order = SystemAPI.GetComponent<LandOrder>(entity), Weapon = SystemAPI.GetComponent<WeaponState>(entity),
                    Yaw = SystemAPI.GetComponent<UnitTurretYaw>(entity)
                };
                bodies.Add(b);
                grid.MaxRadius = math.max(grid.MaxRadius,b.Def.ChassisRadius);
            }
            bodies.AsArray().Sort();
            if (grid.Buckets.Capacity < bodies.Length) grid.Buckets.Capacity = bodies.Length;
            cores.Clear();
            for (int i = 0; i < bodies.Length; i++)
            {
                grid.Buckets.Add(grid.Cell(bodies[i].Pose.Position),i);
                if (bodies[i].Def.Identity.IsCommandCore && bodies[i].Hp > 0) cores.Add(i);
            }
            // Bound the cache as moving objectives visit new cells.
            if (match.Tick == 1 || fieldMap != blueprint || goals.Length > math.max(16,bodies.Length*2))
            {
                goals.Clear();
                fields.Clear();
                fieldMap = blueprint;
            }
            moves.Clear();
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (b.Hp <= 0 || b.Def.Identity.IsStructure || b.Def.Combat.MoveSpeed == 0) continue;
                if (!b.Order.HasGoal && Acquire(ref map,b,out _,out _,out _) >= 0) continue;
                PlanMove(ref map,i,b);
            }
            moves.AsArray().Sort();
            for (int m = 0; m < moves.Length; m++)
            {
                var intent = moves[m];
                int i = intent.Index;
                var b = bodies[i];
                Move(ref map,intent,ref b);
                bodies[i] = b;
            }
            var shots = SystemAPI.GetSingletonBuffer<Projectile>();
            var shields = SystemAPI.GetComponentLookup<EnergyShield>();
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>(true);
            shieldBodies.Clear();
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (shields.TryGetComponent(b.Entity, out var shield) && shield.PoweredSeconds > 0 && b.Hp > 0)
                    shieldBodies.Add(i);
                bool offline = consumers.TryGetComponent(b.Entity, out var consumer) &&
                    (consumer.Paused || (consumer.Stalled && consumer.PoweredSeconds <= 0));
                float3 origin = default, velocity = default;
                float duration = 0;
                int target = offline ? -1 : Acquire(ref map,b,out origin,out velocity,out duration);
                b.Weapon.TargetId = target < 0 ? 0 : bodies[target].Id;
                if (target >= 0)
                {
                    var weapon = b.Def.Weapon;
                    float desired = math.atan2(velocity.x,velocity.z);
                    float diff = desired-b.Yaw.WorldYawRadians;
                    diff = math.atan2(math.sin(diff),math.cos(diff));
                    float limit = weapon.TurnRate / MatchState.TickRate;
                    b.Yaw.WorldYawRadians += math.clamp(diff,-limit,limit);
                    if (math.abs(diff) <= limit && match.Tick >= b.Weapon.NextFireTick)
                    {
                        shots.Add(new Projectile { ShotId = ++match.NextShotId, LaunchTick = match.Tick,
                            Team = b.Owner.TeamIndex, SourceId = b.Id, Origin = origin, Velocity = velocity,
                            Gravity = weapon.Gravity, Lifetime = weapon.Gravity > 0 ? duration + 1f : duration + 1f / MatchState.TickRate,
                            Damage = weapon.Damage, SplashRadius = weapon.SplashRadius });
                        b.Weapon.NextFireTick = match.Tick + (uint)weapon.ReloadTicks;
                    }
                }
                bodies[i] = b;
            }
            impacts.Clear();
            shotResults.ResizeUninitialized(shots.Length);
            for (int i = 0; i < shots.Length; i++)
                shotResults[i] = (byte)(Fly(ref map,shots[i],i,match.Tick,shields) ? 1 : 0);
            var seats = SystemAPI.GetSingletonBuffer<SeatState>();
            bool hasEconomy = SystemAPI.TryGetSingletonBuffer<SeatEconomy>(out var economies);
            MatchResolution.Apply(bodies,impacts,seats,economies,shields,shotResults,hasEconomy,ref match);
            for (int i = shots.Length-1; i >= 0; i--)
                if (shotResults[i] != 0) shots.RemoveAtSwapBack(i);
            SystemAPI.SetSingleton(match);
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                SystemAPI.SetComponent(b.Entity,b.Pose);
                if (b.Hp <= 0)
                {
                    MatchResolution.Convert(ref ecb,b);
                    if (shields.HasComponent(b.Entity)) ecb.RemoveComponent<EnergyShield>(b.Entity);
                    if (consumers.HasComponent(b.Entity)) ecb.RemoveComponent<EnergyConsumer>(b.Entity);
                    if (SystemAPI.HasComponent<WorkAssignment>(b.Entity)) ecb.RemoveComponent<WorkAssignment>(b.Entity);
                    if (SystemAPI.HasComponent<EconomyVisualLinks>(b.Entity))
                    {
                        var links = SystemAPI.GetComponent<EconomyVisualLinks>(b.Entity);
                        DestroyLayer(ref state,ref ecb,links.Dome);
                        DestroyLayer(ref state,ref ecb,links.Alarm);
                        DestroyLayer(ref state,ref ecb,links.Badge);
                        ecb.RemoveComponent<EconomyVisualLinks>(b.Entity);
                    }
                    if (SystemAPI.HasComponent<UnitLayerLinks>(b.Entity))
                    {
                        var links = SystemAPI.GetComponent<UnitLayerLinks>(b.Entity);
                        DestroyLayer(ref state,ref ecb,links.ShadowEntity);
                        DestroyLayer(ref state,ref ecb,links.ChassisEntity);
                        DestroyLayer(ref state,ref ecb,links.TurretEntity);
                        DestroyLayer(ref state,ref ecb,links.IconEntity);
                        ecb.RemoveComponent<UnitLayerLinks>(b.Entity);
                    }
                    continue;
                }
                SystemAPI.SetComponent(b.Entity,b.Yaw);
                SystemAPI.SetComponent(b.Entity,b.Weapon);
                SystemAPI.SetComponent(b.Entity,new Health { Current = b.Hp });
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }
        private static void DestroyLayer(ref SystemState state,ref EntityCommandBuffer ecb,Entity layer)
        {
            if (layer != Entity.Null && state.EntityManager.Exists(layer)) ecb.DestroyEntity(layer);
        }

        private int Field(ref MapBlueprintBlob map,int2 goal)
        {
            int area = map.Size.x * map.Size.y;
            for (int i = 0; i < goals.Length; i++) if (math.all(goals[i] == goal)) return i*area;
            int offset = fields.Length;
            goals.Add(goal);
            LandMovement.Integrate(ref map,goal,fields,offset,queue);
            return offset;
        }
        private struct MoveIntent : System.IComparable<MoveIntent>
        {
            public int Index, Field, Cost;
            public int CompareTo(MoveIntent other)
            {
                int order = Cost.CompareTo(other.Cost);
                return order == 0 ? Index.CompareTo(other.Index) : order;
            }
        }

        private void PlanMove(ref MapBlueprintBlob map,int index,Body b)
        {
            int2 c = grid.Cell(b.Pose.Position);
            int slot = c.y*map.Size.x+c.x;
            int field = -1, best = int.MaxValue;
            if (b.Order.HasGoal) field = Field(ref map,b.Order.GoalCell);
            else for (int j = 0; j < cores.Length; j++)
            {
                var enemy = bodies[cores[j]];
                if (enemy.Owner.TeamIndex == b.Owner.TeamIndex) continue;
                int f = Field(ref map,grid.Cell(enemy.Pose.Position));
                int cost = fields[f+slot];
                if (cost >= 0 && cost < best) { best = cost; field = f; }
            }
            if (field < 0) return;
            int current = fields[field+slot];
            if (current > 0) moves.Add(new MoveIntent { Index = index, Field = field, Cost = current });
        }

        private void Move(ref MapBlueprintBlob map, MoveIntent intent, ref Body b)
        {
            int2 c = grid.Cell(b.Pose.Position);
            int field = intent.Field, current = intent.Cost, index = intent.Index;
            for (int k = 0; k < 4; k++)
            {
                int2 next = c + LandMovement.Direction(k);
                if (!MapQuery.CanTraverse(ref map,c,next) || !LandMovement.Land(ref map,next)) continue;
                if (fields[field + next.y*map.Size.x+next.x] != current-1) continue;
                if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,((float2)next+.5f)*map.CellSize)) return;
            }
            // Center the footprint before a turn or a narrow ramp entry.
            float2 center = ((float2)c + .5f)*map.CellSize;
            if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,center)) return;
            for (int k = 0; k < 4; k++)
            {
                int2 next = c + LandMovement.Direction((k + index) % 4);
                if (!MapQuery.CanTraverse(ref map,c,next) || !LandMovement.Land(ref map,next)) continue;
                if (fields[field + next.y*map.Size.x+next.x] != current) continue;
                if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,((float2)next+.5f)*map.CellSize)) return;
            }
        }
        private int Acquire(ref MapBlueprintBlob map,Body b,out float3 origin,out float3 velocity,out float time)
        {
            var weapon = b.Def.Weapon;
            origin = new float3(b.Pose.Position.x,b.Pose.Elevation+weapon.MuzzleHeight,b.Pose.Position.y);
            velocity = default;
            time = 0;
            if (weapon.Mode == WeaponMode.None || b.Hp <= 0) return -1;
            int best = -1;
            float limit = weapon.Range * weapon.Range;
            var candidates = grid.Query(b.Pose.Position-weapon.Range,b.Pose.Position+weapon.Range);
            while (candidates.Next(out int j))
            {
                var enemy = bodies[j];
                float dist = math.distancesq(b.Pose.Position,enemy.Pose.Position);
                if (enemy.Owner.TeamIndex == b.Owner.TeamIndex || enemy.Hp <= 0 || dist > limit ||
                    (dist == limit && best >= 0 && enemy.Id > bodies[best].Id)) continue;
                if (!Ballistics.Solve(enemy.Center-origin,weapon,out var v,out float t) ||
                    MapQuery.IsBallisticPathBlocked(ref map,origin,v,weapon.Gravity,t)) continue;
                best = j;
                limit = dist;
                velocity = v;
                time = t;
            }
            return best;
        }

        private bool Fly(ref MapBlueprintBlob map,Projectile shot,int slot,uint tick,ComponentLookup<EnergyShield> shields)
        {
            float age = (tick-shot.LaunchTick)/(float)MatchState.TickRate;
            float dt = math.min(1f/MatchState.TickRate,shot.Lifetime-age);
            if (dt <= 0) return true;
            float3 start = Ballistics.Position(shot.Origin,shot.Velocity,shot.Gravity,age);
            float3 v = shot.Velocity - new float3(0,shot.Gravity*age,0);
            float3 end = Ballistics.Position(start,v,shot.Gravity,dt);
            bool terrain = MapQuery.TryGetBallisticTerrainHit(ref map,start,v,shot.Gravity,dt,out float hit);
            if (!terrain) hit = float.PositiveInfinity;
            int victim = -1;
            var candidates = grid.Query(math.min(start.xz,end.xz),math.max(start.xz,end.xz));
            while (candidates.Next(out int j))
            {
                var b = bodies[j];
                if (b.Owner.TeamIndex == shot.Team || b.Hp <= 0 ||
                    !Ballistics.BodyHit(start,v,shot.Gravity,dt,b,out float t)) continue;
                if (t < hit || (t == hit && victim >= 0 && j < victim)) { hit = t; victim = j; }
            }
            foreach (int index in shieldBodies)
            {
                var body = bodies[index];
                if (body.Owner.TeamIndex == shot.Team) continue;
                var shield = shields[body.Entity];
                float2 from = math.min(start.xz, end.xz) - shield.Radius;
                float2 to = math.max(start.xz, end.xz) + shield.Radius;
                if (math.any(body.Pose.Position < from) || math.any(body.Pose.Position > to)) continue;
                var center = new float3(body.Pose.Position.x,body.Pose.Elevation,body.Pose.Position.y);
                if (Ballistics.DomeEntry(start,v,shot.Gravity,dt,center,shield.Radius,out float t) &&
                    (t < hit || (t == hit && victim >= 0)) && t < shield.PoweredSeconds)
                    impacts.Add(new Impact(t,shot,index,slot,true));
            }
            if (victim < 0 && !terrain)
                return age+dt >= shot.Lifetime || !MapQuery.TryGetSurfaceHeight(ref map,end.xz,out _);
            var point = Ballistics.Position(start,v,shot.Gravity,hit);
            if (victim >= 0) impacts.Add(new Impact(hit,shot,victim,slot));
            if (shot.SplashRadius > 0)
            {
                candidates = grid.Query(point.xz-shot.SplashRadius,point.xz+shot.SplashRadius);
                while (candidates.Next(out int j))
                    if (j != victim && bodies[j].Owner.TeamIndex != shot.Team &&
                        math.distance(point,bodies[j].Center) <= shot.SplashRadius)
                        impacts.Add(new Impact(hit,shot,j,slot));
            }
            return true;
        }
    }
}
