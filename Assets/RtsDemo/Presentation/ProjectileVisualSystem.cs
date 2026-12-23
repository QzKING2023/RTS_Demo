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
        const int Flash = 1, FirstSpore = 2, FirstModelSpore = FirstSpore + MatchLaunchConfig.SeatCount;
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

        readonly Batch[] batches = new Batch[FirstModelSpore + MatchLaunchConfig.SeatCount];
        readonly Faction[] factions = new Faction[MatchLaunchConfig.SeatCount];
        readonly Dictionary<int2,int> heads = new(4096);
        readonly List<Sensor> sensors = new(4096);
        Entity match;
        Material material;
        Mesh commonSpore, commonModelSpore;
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
            commonSpore = BuildMesh(FirstSpore, UnitSeatColor.CommonTint);
            commonModelSpore = BuildSpore(UnitSeatColor.CommonTint);
            foreach (var seat in config.Seats) factions[seat.SeatIndex] = seat.Faction;
            for (int i = 0; i < batches.Length; i++)
                batches[i] = new Batch { Mesh = BuildMesh(i), Matrices = new Matrix4x4[i == Flash ? FlashLimit : BodyLimit] };
        }

        static Mesh BuildMesh(int index, PaletteToken? common = null)
        {
            if (index >= FirstModelSpore) return BuildSpore(Palette.ForSeat((byte)(index - FirstModelSpore)));
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            if (index < FirstSpore)
                Lobe(Vector3.zero, index == Flash ? new Vector3(.44f,.44f,.52f) : new Vector3(.13f,.13f,.76f), PaletteToken.KineticTracer);
            else
            {
                var tint = common ?? Palette.ForSeat((byte)(index - FirstSpore));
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

        // One tapered glob along the trajectory, small enough to clear the mantle.
        // Bake the bright crown and shaded underside into the shared unlit effect mesh.
        static Mesh BuildSpore(PaletteToken tint)
        {
            const int sides = 16, rings = 12;
            var points = new List<Vector3>();
            var colors = new List<Color>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            Vector4 seat = ((Color)Palette.GetColor(tint)).linear;
            Vector4 nucleus = (Color)Palette.GetColor(PaletteToken.AmalgamNucleus);
            Vector4 ink = ((Color)Palette.GetColor(PaletteToken.UnitInkOutline)).linear;
            for (int i = 0; i <= rings; i++)
            {
                float theta = Mathf.PI * i / rings;
                float z = Mathf.Cos(theta);
                float radius = .14f * Mathf.Sin(theta) * (1 + .27f * z);
                for (int j = 0; j < sides; j++)
                {
                    float a = 2 * Mathf.PI * j / sides;
                    float y = Mathf.Sin(a);
                    points.Add(new Vector3(radius * Mathf.Cos(a), radius * y, .19f * z - .046f * z * z));
                    Vector4 skin = Vector4.Lerp(ink, seat, .66f + .32f * y + .23f * z);
                    float glow = Mathf.SmoothStep(0, 1, (z + .58f * y - .38f) * 1.22f);
                    colors.Add(Vector4.Lerp(skin, nucleus, glow));
                    uv.Add(Vector2.down); // UnitDotsUnlit discards the far wall of solid shapes.
                    if (i == 0) continue;
                    int k = (i - 1) * sides + j;
                    int next = (i - 1) * sides + (j + 1) % sides;
                    triangles.Add(k); triangles.Add(k + sides); triangles.Add(next);
                    triangles.Add(next); triangles.Add(k + sides); triangles.Add(next + sides);
                }
            }
            var mesh = new Mesh { name = "Spore glob" };
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        public int TracerCount => batches[0].Count;
        public int FlashCount => batches[Flash].Count;
        public int SporeCount(byte seat) => batches[FirstSpore + seat].Count + batches[FirstModelSpore + seat].Count;
        public Matrix4x4 BodyMatrix(byte seat, int index)
        {
            if (factions[seat] == Faction.Atlas) return batches[0].Matrices[index];
            var legacy = batches[FirstSpore + seat];
            return index < legacy.Count ? legacy.Matrices[index] : batches[FirstModelSpore + seat].Matrices[index - legacy.Count];
        }

        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            if (match == Entity.Null) return;
            if (!EntityManager.Exists(match)) { Unbind(); return; }
            foreach (var batch in batches) batch.Count = 0;
            if (camera == null || SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom) && zoom.World25DAlpha <= 0) return;
            var shots = EntityManager.GetBuffer<Projectile>(match,true);
            uint tick = EntityManager.GetComponentData<MatchState>(match).Tick;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            var view = World.GetExistingSystemManaged<UnitAppearanceSystem>();
            int traces = team >= 0 && view != null ? view.TeamTracers.Count : 0;
            if (shots.Length == 0 && traces == 0) return;
            var map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            if (team >= 0 && (indexedTick != tick || indexedTeam != team))
            {
                indexedTick = tick;
                indexedTeam = team;
                heads.Clear();
                sensors.Clear();
                maxRange = 0;
                var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
                foreach (var (owner,id,pose,hp) in SystemAPI.Query<RefRO<UnitSeatTeam>,RefRO<UnitIdentity>,RefRO<UnitPose>,RefRO<Health>>().WithNone<EmbarkedState>())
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
            for (int i = 0; i < traces + shots.Length; i++)
            {
                bool trace = i < traces;
                var shot = trace ? view.TeamTracers[i].Round : shots[i - traces];
                if (trace)
                {
                    if (shot.Team != team) continue;
                }
                else
                {
                    if (shot.Team == team && (view != null || shot.AnonymousAim)) continue;
                    if (shot.SourceId != 0 && view != null && !view.CanShowShot(shot.ShotId)) continue;
                }
                // A source-less local effect in a standalone renderer has no combat
                // observation to follow. Live rounds, traces and incoming effects do.
                bool checkSight = team >= 0 && (trace || shot.Team != team || shot.SourceId != 0);
                var faction = factions[shot.SourceSeat];
                if (faction == Faction.Lattice) continue;
                uint ticks = tick - shot.LaunchTick;
                float t = ticks / (float)MatchState.TickRate;
                if (t >= shot.Lifetime) continue;
                // 探测信号的曳光只含本队可以推算的水平轨迹，同样从载机垂直落到入水点。
                float3 pos = shot.PositionAt(t);
                float3 origin = trace ? view.Origin(shot.SourceId, shot.LaunchTick, shot.PositionAt(0),
                    shot.MountIndex, shot.ShotId) : view?.Origin(shot) ?? shot.PositionAt(0);
                if (ticks == 0 || view != null && view.StartsAtEmitter(shot, trace)) pos = origin;
                bool model = trace ? view.TeamTracers[i].Model : view != null && view.HasModelEffect(shot.ShotId);
                if (faction == Faction.Atlas && ticks < 2 && FlashCount < FlashLimit && InView(origin) &&
                    (!checkSight || Visible(ref map.Value,origin)))
                    Add(Flash,origin,Quaternion.identity,model);
                // A team sees its own muzzle flash, but no tracer outside its optical coverage.
                if (!InView(pos) || checkSight && !Visible(ref map.Value,pos)) continue;
                view?.MarkVisible(shot.ShotId, origin);
                float3 tangent = t < shot.DropSeconds ? new float3(0, -1, 0) :
                    shot.Velocity - new float3(0, shot.Gravity * (t - shot.DropSeconds), 0);
                int slot = faction == Faction.Atlas ? 0 : (model ? FirstModelSpore : FirstSpore) + shot.SourceSeat;
                Add(slot,pos,quaternion.LookRotationSafe(tangent,math.abs(math.normalizesafe(tangent).y) > .99f ?
                    new float3(1,0,0) : new float3(0,1,0)),model);
                if (++bodies == BodyLimit) break;
            }
            var render = new RenderParams(material) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            SystemAPI.TryGetSingleton<SpectatorDisplay>(out var display);
            for (int i = 0; i < batches.Length; i++)
            {
                var batch = batches[i];
                if (batch.Count == 0) continue;
                var mesh = !display.CommonColor || i < FirstSpore ? batch.Mesh :
                    i >= FirstModelSpore ? commonModelSpore : commonSpore;
                Graphics.RenderMeshInstanced(render,mesh,0,batch.Matrices,batch.Count);
            }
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

        void Add(int index,Vector3 position,Quaternion rotation,bool model)
        {
            var batch = batches[index];
            // Atlas shares the original mesh. Only a modeled emitter requests the smaller silhouette.
            var scale = Vector3.one;
            if (model && index == 0) scale = new Vector3(.05f/.13f, .05f/.13f, .29f/.76f);
            if (model && index == Flash) scale = new Vector3(.12f/.44f, .12f/.44f, .14f/.52f);
            batch.Matrices[batch.Count++] = Matrix4x4.TRS(position,rotation,scale);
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
            if (commonSpore != null) Release(commonSpore);
            if (commonModelSpore != null) Release(commonModelSpore);
            commonSpore = null;
            commonModelSpore = null;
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
