using RtsDemo.Core;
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
        private NativeList<AmalgamMechanics.WreckContact> wreckContacts;
        private NativeList<int> fields, cores;
        private NativeList<MoveIntent> moves;
        private NativeList<int2> queue;
        private NativeList<int3> goals;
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
            wreckContacts = new(Allocator.Persistent);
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
            wreckContacts.Dispose();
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

        [BurstCompile(CompileSynchronously = true)]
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
            var connections = SystemAPI.GetComponentLookup<LatticeConnection>(true);
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>(true);
            var mothers = SystemAPI.GetComponentLookup<MotherMassState>();
            var cysts = SystemAPI.GetComponentLookup<SiphonCystState>(true);
            bool hasMother = false;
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
                b.StartPosition = b.Pose.Position;
                b.PlateauY = (int)ElevationTier.Plateau * map.TierHeight;
                b.SensorsOffline = connections.TryGetComponent(entity,out var network) && network.Disconnected ||
                    consumers.TryGetComponent(entity,out var energy) &&
                    (energy.Paused || (energy.Stalled && energy.PoweredSeconds <= 0));
                if (b.IsMother)
                {
                    hasMother = true;
                    b.Mother = mothers[b.Entity];
                    b.InitialDegenerations = b.Mother.DegenerationCount;
                    // Honor external Health writes, including an explicit kill, before economy actions.
                    MotherMassRules.SetMass(ref b, b.Hp);
                }
                if (b.Def.Identity.IsSiphonCyst) b.Cyst = cysts[b.Entity];
                bodies.Add(b);
                grid.MaxRadius = math.max(grid.MaxRadius,b.Def.ChassisRadius);
            }
            bodies.AsArray().Sort();
            var seats = SystemAPI.GetSingletonBuffer<SeatState>();
            SystemAPI.TryGetSingletonBuffer<SeatLedger>(out var ledger);
            MatchResolution.ResolveDeaths(bodies,seats,ledger,ref match);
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
            IntelQuery.Merge(ref map,grid,bodies);
            moves.Clear();
            SystemAPI.TryGetSingletonBuffer<AiControlledSeat>(out var controlled);
            for (int i = 0; i < bodies.Length && !match.Finished; i++)
            {
                var b = bodies[i];
                if (b.Hp <= 0 || b.Def.Identity.IsStructure || b.Def.Combat.MoveSpeed == 0) continue;
                if (!b.Order.HasGoal && Acquire(ref map,b,out _,out _,out _) >= 0) continue;
                bool hold = false;
                if (!b.Order.HasGoal && controlled.IsCreated)
                    foreach (var seat in controlled) if (seat.SeatIndex == b.Owner.SeatIndex) hold = true;
                if (!hold) PlanMove(ref map,i,b);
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
            IntelQuery.Merge(ref map,grid,bodies);
            var shots = SystemAPI.GetSingletonBuffer<Projectile>();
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
                float3 origin = default, velocity = default;
                float duration = 0;
                int target = b.SensorsOffline ? -1 : Acquire(ref map,b,out origin,out velocity,out duration);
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
                        if (weapon.Mode == WeaponMode.Beam)
                        {
                            if (!hasEconomy || !SpendShot(economies,b.Owner.SeatIndex,weapon.EnergyPerShot))
                            {
                                bodies[i] = b;
                                continue;
                            }
                            b.Weapon.NextFireTick = match.Tick + (uint)weapon.ReloadTicks;
                            bodies[i] = b;
                            FireBeam(b,target,origin,velocity,seats,economies,shields,lances,ledger,ref match);
                            continue;
                        }
                        shots.Add(new Projectile { ShotId = ++match.NextShotId, LaunchTick = match.Tick,
                            Team = b.Owner.TeamIndex, SourceSeat = b.Owner.SeatIndex, SourceId = b.Id, Origin = origin, Velocity = velocity,
                            TargetDomains = weapon.TargetDomains, Waterborne = weapon.Waterborne,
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
            MatchResolution.Apply(bodies,impacts,seats,economies,shields,shotResults,hasEconomy,ledger,ref match);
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
                AmalgamMechanics.Settle(bodies, wreckContacts, seats, economies, hasEconomy, fissions,
                    hasFissions, outcomes, ref catalog.Value, ref map, ref match, ref ecb, ledger);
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
            SystemAPI.SetSingleton(match);
            for (int i = 0; i < existingBodyCount; i++)
            {
                var b = bodies[i];
                SystemAPI.SetComponent(b.Entity,b.Pose);
                if (b.Hp <= 0)
                {
                    MatchResolution.Convert(ref ecb,b,ledger);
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
                        DestroyLayer(ref state,ref ecb,links.RadarSquare);
                        DestroyLayer(ref state,ref ecb,links.RadarHeading);
                        DestroyLayer(ref state,ref ecb,links.SonarRings);
                        DestroyLayer(ref state,ref ecb,links.SonarDiamond);
                        ecb.RemoveComponent<UnitLayerLinks>(b.Entity);
                    }
                    continue;
                }
                SystemAPI.SetComponent(b.Entity,b.Intel);
                SystemAPI.SetComponent(b.Entity,b.Yaw);
                SystemAPI.SetComponent(b.Entity,b.Weapon);
                SystemAPI.SetComponent(b.Entity,new Health { Current = b.Hp });
                if (b.IsMother) mothers[b.Entity] = b.Mother;
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }
        private static void DestroyLayer(ref SystemState state,ref EntityCommandBuffer ecb,Entity layer)
        {
            if (layer != Entity.Null && state.EntityManager.Exists(layer)) ecb.DestroyEntity(layer);
        }

        private int Field(ref MapBlueprintBlob map,int2 goal, CombatDomain domain, bool hover, bool amphibious)
        {
            int area = map.Size.x * map.Size.y;
            var key = new int3(goal, amphibious ? -2 : hover ? -1 : (int)domain);
            for (int i = 0; i < goals.Length; i++)
                if (math.all(goals[i] == key)) return i * area;
            int offset = fields.Length;
            goals.Add(key);
            LandMovement.Integrate(ref map,goal,fields,offset,queue,domain,hover,amphibious);
            return offset;
        }
        private int NavalApproach(ref MapBlueprintBlob map, Body ship, Body core)
        {
            int area = map.Size.x * map.Size.y;
            int3 key = new(grid.Cell(core.Pose.Position),4 + ship.Def.Identity.UnitId);
            for (int i = 0; i < goals.Length; i++) if (math.all(goals[i] == key)) return i * area;
            int offset = fields.Length;
            goals.Add(key);
            queue.Clear();
            float range = math.min(ship.Def.Weapon.Range,math.max(ship.Def.Combat.OpticalRange,ship.Def.Combat.RadarRange));
            for (int i = 0; i < area; i++)
            {
                int2 cell = new(i % map.Size.x,i / map.Size.x);
                float2 center = ((float2)cell + .5f) * map.CellSize;
                float3 muzzle = new(center.x,map.WaterY + ship.Def.Weapon.MuzzleHeight,center.y);
                bool reachable = math.distance(center,core.Pose.Position) <= range &&
                    DomainMovement.Clear(ref map,center,center,ship.Def.ChassisRadius,CombatDomain.SeaSurface) &&
                    Ballistics.Solve(core.Center-muzzle,ship.Def.Weapon,out var velocity,out float time) &&
                    !MapQuery.IsBallisticPathBlocked(ref map,muzzle,velocity,ship.Def.Weapon.Gravity,time);
                fields.Add(reachable ? 0 : -1);
                if (reachable) queue.Add(cell);
            }
            LandMovement.Flood(ref map,fields,offset,queue,CombatDomain.SeaSurface);
            return offset;
        }

        private struct MoveIntent : System.IComparable<MoveIntent>
        {
            public int Index, Field, Cost;
            public float2 Destination;
            public int CompareTo(MoveIntent other)
            {
                int order = Cost.CompareTo(other.Cost);
                return order == 0 ? Index.CompareTo(other.Index) : order;
            }
        }

        private void PlanMove(ref MapBlueprintBlob map,int index,Body b)
        {
            int2 c = grid.Cell(b.Pose.Position);
            if (b.Def.Identity.Domain == CombatDomain.Air)
            {
                float2 goal = ((float2)b.Order.GoalCell + .5f) * map.CellSize;
                if (!b.Order.HasGoal)
                {
                    float bestDistance = float.PositiveInfinity;
                    foreach (int core in cores)
                    {
                        var enemy = bodies[core];
                        float distance = math.distancesq(b.Pose.Position,enemy.Pose.Position);
                        if (enemy.Owner.TeamIndex == b.Owner.TeamIndex || distance >= bestDistance) continue;
                        bestDistance = distance;
                        goal = enemy.Pose.Position;
                    }
                    if (!math.isfinite(bestDistance)) return;
                }
                if (DomainMovement.CanOccupy(ref map,grid.Cell(goal),CombatDomain.Air))
                    moves.Add(new MoveIntent { Index = index, Field = -1, Destination = goal });
                return;
            }
            int slot = c.y*map.Size.x+c.x;
            int field = -1, best = int.MaxValue;
            if (b.Order.HasGoal) field = Field(ref map,b.Order.GoalCell,b.Def.Identity.Domain,b.Def.Identity.Hover,b.Def.Identity.IsAmphibious);
            else for (int j = 0; j < cores.Length; j++)
            {
                var enemy = bodies[cores[j]];
                if (enemy.Owner.TeamIndex == b.Owner.TeamIndex) continue;
                var goal = grid.Cell(enemy.Pose.Position);
                int f;
                if (DomainMovement.CanOccupy(ref map,goal,b.Def.Identity.Domain,b.Def.Identity.Hover,b.Def.Identity.IsAmphibious)) f = Field(ref map,goal,b.Def.Identity.Domain,b.Def.Identity.Hover,b.Def.Identity.IsAmphibious);
                else if (b.Def.Identity.Domain == CombatDomain.SeaSurface && Matches(b.Def.Weapon.TargetDomains,enemy.Def.Identity.Domain))
                    f = NavalApproach(ref map,b,enemy);
                else continue;
                int cost = fields[f+slot];
                if (cost >= 0 && cost < best) { best = cost; field = f; }
            }
            if (field < 0) return;
            int current = fields[field+slot];
            if(current==0 && b.Order.HasDestination && math.all(grid.Cell(b.Order.Destination)==c))
                moves.Add(new MoveIntent {Index=index,Field=-1,Destination=b.Order.Destination});
            else if (current == 0 && b.Def.Identity.Domain == CombatDomain.SeaSurface)
                moves.Add(new MoveIntent { Index=index, Field=-1, Destination=((float2)c+.5f)*map.CellSize });
            if (current > 0) moves.Add(new MoveIntent { Index = index, Field = field, Cost = current });
        }

        private void Move(ref MapBlueprintBlob map, MoveIntent intent, ref Body b)
        {
            int2 c = grid.Cell(b.Pose.Position);
            if (intent.Field < 0)
            {
                LandMovement.Advance(ref map,ref grid,bodies,intent.Index,ref b,intent.Destination);
                return;
            }
            int field = intent.Field, current = intent.Cost, index = intent.Index;
            for (int k = 0; k < 4; k++)
            {
                int2 next = c + LandMovement.Direction(k);
                if (!DomainMovement.CanCross(ref map,c,next,b.Def.Identity.Domain,b.Def.Identity.Hover,b.Def.Identity.IsAmphibious)) continue;
                if (fields[field + next.y*map.Size.x+next.x] != current-1) continue;
                if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,((float2)next+.5f)*map.CellSize)) return;
            }
            // Center the footprint before a turn or a narrow ramp entry.
            float2 center = ((float2)c + .5f)*map.CellSize;
            if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,center)) return;
            for (int k = 0; k < 4; k++)
            {
                int2 next = c + LandMovement.Direction((k + index) % 4);
                if (!DomainMovement.CanCross(ref map,c,next,b.Def.Identity.Domain,b.Def.Identity.Hover,b.Def.Identity.IsAmphibious)) continue;
                if (fields[field + next.y*map.Size.x+next.x] != current) continue;
                if (LandMovement.Advance(ref map,ref grid,bodies,index,ref b,((float2)next+.5f)*map.CellSize)) return;
            }
        }
        private static bool Matches(CombatDomainMask mask, CombatDomain domain) =>
            mask == 0 || ((int)mask & (1 << (int)domain)) != 0;

        private int Acquire(ref MapBlueprintBlob map,Body b,out float3 origin,out float3 velocity,out float time)
        {
            var weapon = b.Def.Weapon;
            origin = new float3(b.Pose.Position.x,b.CombatBaseY+(weapon.Waterborne ? 0 : weapon.MuzzleHeight),b.Pose.Position.y);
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
                var contact = enemy.Intel.ForTeam(b.Owner.TeamIndex).Mask;
                if (!Matches(weapon.TargetDomains,enemy.Def.Identity.Domain) ||
                    (contact & (IntelMask.Optical | (weapon.Waterborne ? IntelMask.Sonar : IntelMask.Radar))) == 0) continue;
                float3 aim = enemy.Center;
                if (weapon.Waterborne && enemy.Def.Identity.Domain == CombatDomain.SeaSurface) aim.y = map.WaterY;
                float3 v = aim-origin;
                float t = 1;
                bool beam = weapon.Mode == WeaponMode.Beam;
                if (!beam && !Ballistics.Solve(v,weapon,out v,out t)) continue;
                if (MapQuery.TryGetBallisticTerrainHit(ref map,origin,v,beam ? 0 : weapon.Gravity,t,weapon.Waterborne,out _)) continue;
                best = j;
                limit = dist;
                velocity = v;
                time = t;
            }
            return best;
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
                economies[i] = economy;
                return true;
            }
            return false;
        }

        private void FireBeam(Body shooter,int target,float3 origin,float3 segment,DynamicBuffer<SeatState> seats,
            DynamicBuffer<SeatEconomy> economies,ComponentLookup<EnergyShield> shields,DynamicBuffer<LaserLance> lances,
            DynamicBuffer<SeatLedger> ledger, ref MatchState match)
        {
            float fraction = 1;
            int interceptor = -1;
            foreach (int index in shieldBodies)
            {
                var body = bodies[index];
                if (body.Hp <= 0 || body.Owner.TeamIndex == shooter.Owner.TeamIndex) continue;
                var shield = shields[body.Entity];
                if (shield.Current <= 0 || shield.PoweredSeconds <= 0) continue;
                var center = new float3(body.Pose.Position.x,body.Pose.Elevation,body.Pose.Position.y);
                if (Ballistics.DomeEntry(origin,segment,0,1,center,shield.Radius,out float entry) &&
                    (entry < fraction || interceptor < 0 && entry == fraction))
                {
                    fraction = entry;
                    interceptor = index;
                }
            }
            lances.Add(new LaserLance { ShotId = ++match.NextShotId, Tick = match.Tick, SeatIndex = shooter.Owner.SeatIndex,
                SourceId = shooter.Id, HitId = bodies[interceptor >= 0 ? interceptor : target].Id,
                Start = origin, End = origin + segment*fraction });
            if (interceptor >= 0)
                MatchResolution.Absorb(bodies[interceptor],shooter.Def.Weapon.Damage,match.Tick,shields,economies,true,shooter.Owner,ledger);
            else
            {
                var victim = bodies[target];
                MatchResolution.Damage(ref victim, shooter.Def.Weapon.Damage, shooter.Owner, ledger);
                bodies[target] = victim;
                if (victim.Hp <= 0) MatchResolution.ResolveDeaths(bodies,seats,ledger,ref match);
            }
        }

        private bool Fly(ref MapBlueprintBlob map,Projectile shot,int slot,uint tick,ComponentLookup<EnergyShield> shields)
        {
            float age = (tick-shot.LaunchTick)/(float)MatchState.TickRate;
            float dt = math.min(1f/MatchState.TickRate,shot.Lifetime-age);
            if (dt <= 0) return true;
            float3 start = Ballistics.Position(shot.Origin,shot.Velocity,shot.Gravity,age);
            float3 v = shot.Velocity - new float3(0,shot.Gravity*age,0);
            float3 end = Ballistics.Position(start,v,shot.Gravity,dt);
            bool terrain = MapQuery.TryGetBallisticTerrainHit(ref map,start,v,shot.Gravity,dt,shot.Waterborne,out float hit);
            if (!terrain) hit = float.PositiveInfinity;
            int victim = -1;
            var candidates = grid.Query(math.min(start.xz,end.xz),math.max(start.xz,end.xz));
            while (candidates.Next(out int j))
            {
                var b = bodies[j];
                if (b.Owner.TeamIndex == shot.Team || b.Hp <= 0 ||
                    !Matches(shot.TargetDomains,b.Def.Identity.Domain) ||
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
                    if (j != victim && Matches(shot.TargetDomains,bodies[j].Def.Identity.Domain) && bodies[j].Owner.TeamIndex != shot.Team &&
                        math.distance(point,bodies[j].Center) <= shot.SplashRadius)
                        impacts.Add(new Impact(hit,shot,j,slot));
            }
            return true;
        }
    }
}
