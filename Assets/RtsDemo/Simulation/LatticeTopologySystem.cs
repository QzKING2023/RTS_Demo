using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    [BurstCompile, UpdateInGroup(typeof(FixedStepSimulationSystemGroup)), UpdateBefore(typeof(EconomySystem))]
    public partial struct LatticeTopologySystem : ISystem
    {
        private struct Node : IComparable<Node>
        {
            public Entity Entity;
            public uint Id;
            public byte Seat;
            public float2 Position;
            public LatticeNodeKind Kind;
            public LatticeConnection Connection;
            public int CompareTo(Node other) => Id.CompareTo(other.Id);
        }

        private NativeList<Node> nodes;
        private NativeList<int> queue;
        private NativeList<byte> adjacent;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<LatticeLink>();
            nodes = new(Allocator.Persistent);
            queue = new(Allocator.Persistent);
            adjacent = new(Allocator.Persistent);
        }
        public void OnDestroy(ref SystemState state)
        {
            nodes.Dispose();
            queue.Dispose();
            adjacent.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            using var stageScope = StageDiagnostics.Measure(Stage.LatticeTopology);
            var match = SystemAPI.GetSingleton<MatchState>();
            if (match.Finished) return;
            var blueprint = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            ref var map = ref blueprint.Value;
            Deploy(ref state,ref map,ref match);
            SystemAPI.SetSingleton(match);
            nodes.Clear();
            foreach (var (id,identity,owner,pose,hp,entity) in
                SystemAPI.Query<RefRO<SimId>,RefRO<UnitIdentity>,RefRO<UnitSeatTeam>,RefRO<UnitPose>,RefRO<Health>>()
                    .WithAll<LatticeConnection>().WithEntityAccess())
            {
                if (hp.ValueRO.Current <= 0) continue;
                nodes.Add(new Node { Entity = entity, Id = id.ValueRO.Value, Seat = owner.ValueRO.SeatIndex,
                    Kind = identity.ValueRO.NodeKind, Position = pose.ValueRO.Position,
                    Connection = new LatticeConnection { Hops = -1 } });
            }
            nodes.AsArray().Sort();
            int n = nodes.Length;
            adjacent.ResizeUninitialized(n*n);
            for (int i = 0; i < n; i++)
            for (int j = i; j < n; j++)
            {
                var a = nodes[i];
                var b = nodes[j];
                bool edge = i != j && a.Seat == b.Seat &&
                    (LatticeNetwork.Backbone(a.Kind) || LatticeNetwork.Backbone(b.Kind)) &&
                    LatticeNetwork.CanLink(ref map,a.Position,b.Position);
                adjacent[i*n+j] = adjacent[j*n+i] = (byte)(edge ? 1 : 0);
            }
            for (int i = 0; i < n; i++)
            {
                var seed = nodes[i];
                if (!LatticeNetwork.Backbone(seed.Kind) || seed.Connection.SubnetId != 0) continue;
                seed.Connection.SubnetId = seed.Id;
                nodes[i] = seed;
                queue.Clear();
                queue.Add(i);
                for (int head = 0; head < queue.Length; head++)
                for (int j = 0; j < n; j++)
                {
                    var next = nodes[j];
                    if (adjacent[queue[head]*n+j] == 0 || !LatticeNetwork.Backbone(next.Kind) ||
                        next.Connection.SubnetId != 0) continue;
                    next.Connection.SubnetId = seed.Id;
                    nodes[j] = next;
                    queue.Add(j);
                }
            }
            queue.Clear();
            for (int i = 0; i < n; i++)
            {
                var root = nodes[i];
                if (root.Kind != LatticeNodeKind.Prime && root.Kind != LatticeNodeKind.SubCore) continue;
                root.Connection.Hops = 0;
                root.Connection.RootId = root.Id;
                nodes[i] = root;
                queue.Add(i);
            }
            for (int head = 0; head < queue.Length; head++)
            {
                var parent = nodes[queue[head]];
                for (int j = 0; j < n; j++)
                {
                    if (adjacent[queue[head]*n+j] == 0) continue;
                    var child = nodes[j];
                    if (child.Kind == LatticeNodeKind.Prime || child.Kind == LatticeNodeKind.SubCore) continue;
                    int hops = parent.Connection.Hops + (child.Kind == LatticeNodeKind.Relay ? 1 : 0);
                    var old = child.Connection;
                    if (old.Hops >= 0 && (old.Hops < hops || old.Hops == hops &&
                        (old.RootId < parent.Connection.RootId || old.RootId == parent.Connection.RootId &&
                         old.ParentId <= parent.Id))) continue;
                    child.Connection = parent.Connection;
                    child.Connection.ParentId = parent.Id;
                    child.Connection.Hops = hops;
                    nodes[j] = child;
                    if (child.Kind == LatticeNodeKind.Relay && old.Hops < 0) queue.Add(j);
                }
            }
            var links = SystemAPI.GetSingletonBuffer<LatticeLink>();
            links.Clear();
            SystemAPI.TryGetSingletonBuffer<DoctrineOutcome>(out var outcomes);
            using var lost=new NativeList<uint>(Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                var a = nodes[i];
                var previous=SystemAPI.GetComponent<LatticeConnection>(a.Entity);
                if(outcomes.IsCreated && a.Connection.Disconnected && !previous.Disconnected && !lost.Contains(previous.SubnetId))
                {
                    lost.Add(previous.SubnetId);
                    outcomes.Add(new DoctrineOutcome {Kind=DoctrineOutcomeKind.Disconnection,Actor=a.Id,Seat=a.Seat,Position=a.Position});
                }
                SystemAPI.SetComponent(a.Entity,a.Connection);
                if (a.Connection.Disconnected) continue;
                for (int j = i+1; j < n; j++)
                {
                    var b = nodes[j];
                    if (adjacent[i*n+j] == 0 || b.Connection.Disconnected) continue;
                    if (!(LatticeNetwork.Backbone(a.Kind) && LatticeNetwork.Backbone(b.Kind)) &&
                        a.Connection.ParentId != b.Id && b.Connection.ParentId != a.Id) continue;
                    links.Add(new LatticeLink { FromId = a.Id, ToId = b.Id,
                        Hops = math.max(a.Connection.Hops,b.Connection.Hops) });
                }
            }
        }

        private void Deploy(ref SystemState state, ref MapBlueprintBlob map, ref MatchState match)
        {
            var requests = SystemAPI.GetSingletonBuffer<DeploySubCoreCommand>();
            SystemAPI.TryGetSingletonBuffer<SeatLedger>(out var ledger);
            if (requests.Length == 0) return;
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            nodes.Clear();
            foreach (var (identity,id,hp,entity) in SystemAPI.Query<RefRO<UnitIdentity>,RefRO<SimId>,RefRO<Health>>().WithEntityAccess())
                if (identity.ValueRO.IsColonizerPod && hp.ValueRO.Current > 0)
                    nodes.Add(new Node { Entity = entity, Id = id.ValueRO.Value });
            nodes.AsArray().Sort();
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            using var reserved = new NativeList<float2>(Allocator.Temp);
            foreach (var pod in nodes)
            {
                var owner = SystemAPI.GetComponent<UnitSeatTeam>(pod.Entity);
                bool requested = false;
                foreach (var request in requests)
                    if (request.PodId == pod.Id && request.SeatIndex == owner.SeatIndex) requested = true;
                if (!requested) continue;
                var faction = SystemAPI.GetComponent<UnitIdentity>(pod.Entity).Faction;
                if (!catalog.Value.TryGetSubCore(faction, out var core)) continue;
                var pose = SystemAPI.GetComponent<UnitPose>(pod.Entity);
                if (!DomainMovement.CanPlace(ref map,pose.Position,core.ChassisRadius,core.Identity,out pose.Elevation) ||
                    !MapQuery.TryGetElevationTier(ref map,(int2)math.floor(pose.Position/map.CellSize),out var tier) ||
                    tier < ElevationTier.Plains) continue;
                bool blocked = false, livePrime = false;
                foreach (var (identity,other,hp,seat,entity) in SystemAPI.Query<RefRO<UnitIdentity>,RefRO<UnitPose>,RefRO<Health>,RefRO<UnitSeatTeam>>().WithEntityAccess())
                {
                    if (hp.ValueRO.Current <= 0) continue;
                    if (seat.ValueRO.SeatIndex == owner.SeatIndex && identity.ValueRO.IsCommandCore) livePrime = true;
                    if (entity == pod.Entity || !DomainMovement.SharesMovementPlane(core.Identity.Domain,identity.ValueRO.Domain)) continue;
                    float radius = core.ChassisRadius + catalog.Value.GetByIndex(identity.ValueRO.CatalogIndex).ChassisRadius;
                    if (math.distancesq(other.ValueRO.Position,pose.Position) < radius*radius) blocked = true;
                }
                foreach (var position in reserved)
                    if (math.distance(position,pose.Position) < 2*core.ChassisRadius) blocked = true;
                if (blocked || !livePrime) continue;
                reserved.Add(pose.Position);
                if(SystemAPI.TryGetSingletonBuffer<DoctrineOutcome>(out var outcomes))
                    outcomes.Add(new DoctrineOutcome {Kind=DoctrineOutcomeKind.Deployment,Actor=pod.Id,Seat=owner.SeatIndex,Product=core.Identity.UnitId,Position=pose.Position});
                foreach (var (layer,entity) in SystemAPI.Query<RefRO<UnitLayerTag>>().WithEntityAccess())
                    if (layer.ValueRO.OwnerUnit == pod.Entity) commands.DestroyEntity(entity);
                commands.DestroyEntity(pod.Entity);
                SimulationUnitFactory.Create(commands,core,pose,owner,++match.NextSimId);
                SeatLedger.RecordBuilt(ledger, owner.SeatIndex, core.Identity);
            }
            requests.Clear();
            if (!commands.IsEmpty) commands.Playback(state.EntityManager);
        }
    }
}
