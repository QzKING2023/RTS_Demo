using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ProjectileVisualSystem : SystemBase
    {
        public const int BodyLimit = 256, FlashLimit = 32;
        const int Flash = 1, FirstSpore = 2;
        const float CellSize = 32;
        sealed class Batch
        {
            public Mesh Mesh;
            public Matrix4x4[] Matrices;
            public int Count;
        }

        struct Sensor
        {
            public float3 Center;
            public float Range;
            public bool Submerged;
            public int Next;
        }

        readonly Batch[] batches = new Batch[FirstSpore + MatchLaunchConfig.SeatCount];
        readonly Faction[] factions = new Faction[MatchLaunchConfig.SeatCount];
        readonly Dictionary<int2,int> heads = new(4096);
        readonly List<Sensor> sensors = new(4096);
        Entity match;
        Material material;
        Camera camera;
        int indexedTeam = -1;
        uint indexedTick;
        float maxRange;

        public void Bind(Entity owner, MatchLaunchConfig config, Camera view, Material source)
        {
            Unbind();
            match = owner;
            camera = view;
            material = new Material(source) { enableInstancing = true };
            foreach (var seat in config.Seats) factions[seat.SeatIndex] = seat.Faction;
            for (int i = 0; i < batches.Length; i++)
                batches[i] = new Batch { Mesh = BuildMesh(i), Matrices = new Matrix4x4[i == Flash ? FlashLimit : BodyLimit] };
        }

        static Mesh BuildMesh(int index)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            if (index < FirstSpore)
                Lobe(Vector3.zero, index == Flash ? new Vector3(.12f,.12f,.14f) : new Vector3(.05f,.05f,.29f), PaletteToken.KineticTracer);
            else
            {
                var tint = Palette.ForSeat((byte)(index - FirstSpore));
                Lobe(new Vector3(-.16f,0,-.22f), new Vector3(.24f,.21f,.38f), tint);
                Lobe(new Vector3(.18f,.07f,-.06f), new Vector3(.25f,.22f,.34f), tint);
                Lobe(new Vector3(0,.05f,.18f), new Vector3(.18f,.24f,.23f), PaletteToken.AmalgamNucleus);
            }
            var mesh = new Mesh { name = index == Flash ? "Muzzle flash" : index == 0 ? "Kinetic tracer" : "Spore glob" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            return mesh;

            void Lobe(Vector3 center, Vector3 radii, PaletteToken color)
            {
                int start = vertices.Count;
                foreach (var v in new[] {Vector3.up, Vector3.down, Vector3.forward, Vector3.right, Vector3.back, Vector3.left})
                {
                    vertices.Add(center + Vector3.Scale(v,radii));
                    colors.Add(Palette.GetColor(color));
                }
                for (int i = 0; i < 4; i++)
                {
                    int a = start + 2 + i, b = start + 2 + (i+1)%4;
                    triangles.Add(start); triangles.Add(a); triangles.Add(b);
                    triangles.Add(start+1); triangles.Add(b); triangles.Add(a);
                }
            }
        }

        public int TracerCount => batches[0].Count;
        public int FlashCount => batches[Flash].Count;
        public int SporeCount(byte seat) => batches[FirstSpore + seat].Count;
        public Matrix4x4 BodyMatrix(byte seat, int index) =>
            batches[factions[seat] == Faction.Atlas ? 0 : FirstSpore + seat].Matrices[index];

        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            if (match == Entity.Null) return;
            if (!EntityManager.Exists(match)) { Unbind(); return; }
            foreach (var batch in batches) batch.Count = 0;
            if (camera == null || SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom) && zoom.World25DAlpha <= 0) return;
            var shots = EntityManager.GetBuffer<Projectile>(match,true);
            if (shots.Length == 0) return;
            uint tick = EntityManager.GetComponentData<MatchState>(match).Tick;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            var map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            if (team >= 0 && (indexedTick != tick || indexedTeam != team))
            {
                indexedTick = tick;
                indexedTeam = team;
                heads.Clear();
                sensors.Clear();
                maxRange = 0;
                var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
                foreach (var (owner,id,pose,hp) in SystemAPI.Query<RefRO<UnitSeatTeam>,RefRO<UnitIdentity>,RefRO<UnitPose>,RefRO<Health>>())
                {
                    if (owner.ValueRO.TeamIndex != team || hp.ValueRO.Current <= 0) continue;
                    var def = catalog.Value.GetByIndex(id.ValueRO.CatalogIndex);
                    if (def.Combat.OpticalRange <= 0) continue;
                    var pos = pose.ValueRO;
                    bool submerged = id.ValueRO.Domain == CombatDomain.Submerged;
                    int2 cell = (int2)math.floor(pos.Position / CellSize);
                    int next = heads.TryGetValue(cell,out int previous) ? previous : -1;
                    heads[cell] = sensors.Count;
                    sensors.Add(new Sensor { Center = pos.Center,
                        Range = def.Combat.OpticalRange, Submerged = submerged, Next = next });
                    maxRange = math.max(maxRange,def.Combat.OpticalRange);
                }
            }
            int bodies = 0;
            var view = World.GetExistingSystemManaged<UnitAppearanceSystem>();
            foreach (var shot in shots)
            {
                if (shot.SourceId != 0 && view != null && !view.CanShowShot(shot.ShotId)) continue;
                var faction = factions[shot.SourceSeat];
                if (faction == Faction.Lattice) continue;
                uint ticks = tick - shot.LaunchTick;
                float t = ticks / (float)MatchState.TickRate;
                if (t >= shot.Lifetime) continue;
                float3 pos = Ballistics.Position(shot.Origin,shot.Velocity,shot.Gravity,t);
                float3 origin = view?.Origin(shot.SourceId, shot.LaunchTick, shot.Origin) ?? shot.Origin;
                if (ticks == 0) pos = origin;
                bool enemy = team >= 0 && shot.Team != team;
                if (faction == Faction.Atlas && ticks < 2 && FlashCount < FlashLimit && InView(origin) &&
                    (!enemy || Visible(ref map.Value,origin)))
                    Add(Flash,origin,Quaternion.identity);
                if (!InView(pos) || enemy && !Visible(ref map.Value,pos)) continue;
                float3 tangent = shot.Velocity - new float3(0,shot.Gravity*t,0);
                Add(faction == Faction.Atlas ? 0 : FirstSpore + shot.SourceSeat,pos,
                    quaternion.LookRotationSafe(tangent,math.abs(math.normalizesafe(tangent).y) > .99f ? new float3(1,0,0) : new float3(0,1,0)));
                if (++bodies == BodyLimit) break;
            }
            var render = new RenderParams(material) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            foreach (var batch in batches)
                if (batch.Count > 0) Graphics.RenderMeshInstanced(render,batch.Mesh,0,batch.Matrices,batch.Count);
        }

        bool InView(float3 point)
        {
            var p = camera.WorldToViewportPoint(point);
            return p.z >= camera.nearClipPlane && p.z <= camera.farClipPlane && p.x >= 0 && p.x <= 1 && p.y >= 0 && p.y <= 1;
        }

        bool Visible(ref MapBlueprintBlob map,float3 point)
        {
            int2 min = (int2)math.floor((point.xz-maxRange)/CellSize);
            int2 max = (int2)math.floor((point.xz+maxRange)/CellSize);
            for (int y=min.y; y<=max.y; y++)
            for (int x=min.x; x<=max.x; x++)
            {
                if (!heads.TryGetValue(new int2(x,y),out int index)) continue;
                while (index >= 0)
                {
                    var sensor = sensors[index];
                    if ((point.y >= map.WaterY || sensor.Submerged) && IntelQuery.OpticalVisible(ref map,sensor.Center,point,sensor.Range)) return true;
                    index = sensor.Next;
                }
            }
            return false;
        }

        void Add(int index,Vector3 position,Quaternion rotation)
        {
            var batch = batches[index];
            batch.Matrices[batch.Count++] = Matrix4x4.TRS(position,rotation,Vector3.one);
        }

        public void Unbind()
        {
            match = Entity.Null;
            indexedTeam = -1;
            for (int i=0; i<batches.Length; i++)
            {
                if (batches[i] == null) continue;
                Release(batches[i].Mesh);
                batches[i] = null;
            }
            if (material != null) Release(material);
            material = null;
            camera = null;
            heads.Clear();
            sensors.Clear();
        }

        protected override void OnDestroy() => Unbind();

        static void Release(Object resource)
        {
            if (Application.isPlaying) Object.Destroy(resource);
            else Object.DestroyImmediate(resource);
        }
    }
}
