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
    public partial class ProjectileVisualSystem
    {
        internal sealed class FrozenWreck
        {
            internal CombatEvent Death;
            internal Matrix4x4 Root;
            internal Vector3 Center;
            internal Mesh Close, Middle;
            internal UnitDetail Detail;
            internal float Extent, SmokeFade;
            internal bool Submerged, OwnsMiddle, SunkVessel;
            internal bool Drawn => Detail is UnitDetail.Lod0 or UnitDetail.Lod1;
        }

        // 近景保留最近一批独立姿态。中景按预制体复用静态简模，远景仍由原中立底盘负责。
        const int CloseLimit = 32;
        internal const int SmokeLimit = 8, SmokeTicks = MatchState.TickRate * 3;
        readonly List<FrozenWreck> wrecks = new();
        readonly Dictionary<UnitAppearance, Mesh> baked = new();
        readonly List<CombineInstance> pieces = new();
        Material wreckMaterial;
        internal Material WreckMaterial => wreckMaterial;
        // 从残骸色取一半的线性亮度。远景底盘直接使用这个灰度，近中景再按法线受光。
        internal static readonly float WreckReflectance =
            ((Color)Palette.GetColor(PaletteToken.WreckageNeutral)).linear.grayscale * .5f;
        internal bool IsCanal => events != null;
        internal IReadOnlyList<FrozenWreck> Wrecks => wrecks;
        internal bool ReplacesChassis(Entity entity)
        {
            foreach (var wreck in wrecks)
                if (wreck.Death.Subject == entity) return wreck.Drawn;
            return false;
        }

        internal static bool TryBed(ref MapBlueprintBlob map, float2 position, out float y) =>
            (map.HeightField.IsCreated ? map.HeightField.TryHeight(position, out y) :
                MapQuery.TryGetSurfaceHeight(ref map, position, out y)) && y < map.WaterY;

        internal float? SinkingHeight(UnitAppearance model, in CombatEvent death)
        {
            if (model is not AtlasVesselStudyAppearance) return null;
            var map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            if (!TryBed(ref map.Value, death.Pose.Position, out float bed)) return null;
            // 以侧倾后的船腹接触海床，演出和冻结模型共用这个根节点高度。
            var bounds = model.VisualBounds;
            var up = Quaternion.Inverse(CanalDestruction.Tilt(true)) * Vector3.up;
            float scale = model.transform.localScale.x;
            float center = Vector3.Dot(bounds.center, up) * scale;
            float half = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z))) * scale;
            // 水深不足时允许下半部埋进泥里，不能让倾斜后的舰桥重新露出水面。
            float resting = Mathf.Min(bed + half, map.Value.WaterY - half - .05f) - center;
            return Mathf.Min(resting, model.transform.position.y);
        }

        // 合并前保存每个可见分件相对于根节点的完整矩阵，包含父级旋转、非均匀缩放和关节偏移。
        // 当场烘入顶点，避免巨像的动态网格在演出中变形，或随实例释放。
        Mesh Bake(UnitAppearance model, bool middle)
        {
            pieces.Clear();
            var inverse = model.transform.worldToLocalMatrix;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.TryGetComponent<MeshRenderer>(out var renderer) || renderer.forceRenderingOff) continue;
                bool visible = renderer.enabled;
                var source = filter.sharedMesh;
                foreach (var part in model.Details)
                {
                    if (part == null || part.Filter != filter) continue;
                    visible |= model.Detail == UnitDetail.Lod2 && part.HiddenByDetail;
                    if (middle && part.Simplified) source = part.Simplified;
                    else if (!middle && model.Detail is UnitDetail.Lod1 or UnitDetail.Lod2)
                        source = part.Original ?? source;
                    break;
                }
                if (!visible || !source || !source.isReadable) continue;
                var matrix = inverse * filter.transform.localToWorldMatrix;
                for (int i = 0; i < source.subMeshCount; i++)
                    if (source.GetTopology(i) == MeshTopology.Triangles)
                        pieces.Add(new CombineInstance { mesh = source, subMeshIndex = i, transform = matrix });
            }
            if (pieces.Count == 0) return null;
            var mesh = new Mesh { name = middle ? "Canal wreck LOD1" : "Canal frozen wreck",
                indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(pieces.ToArray());
            pieces.Clear();
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal void CaptureWreck(UnitAppearance model, UnitAppearance prefab, in CombatEvent death)
        {
            // 目视敌人阵亡可播放毁灭演出，但绝不能因此获得其残骸外形或烟羽。
            if (!OwnWreck(death.Subject, events.Team)) return;
            // 只从最后获权的装配实例读取建筑等级、挂件、浮台与飞行外形。不能跨变体复用基础型。
            bool ownMiddle = model is AtlasStructureAppearance;
            if (!ownMiddle)
                foreach (var region in model.SeatRegions)
                    if (!region || !region.enabled || region.forceRenderingOff || !region.gameObject.activeInHierarchy)
                    {
                        ownMiddle = true;
                        break;
                    }
            Mesh middle;
            if (ownMiddle) middle = Bake(model, true);
            else if (!baked.TryGetValue(prefab, out middle)) baked.Add(prefab, middle = Bake(prefab, true));
            var close = Bake(model, false);
            if (!close && !middle) return;
            var position = new Vector3(death.Point.x, model.transform.position.y, death.Point.z);
            var rotation = Quaternion.Euler(0, death.Pose.HeadingRadians * Mathf.Rad2Deg, 0);
            var scale = model.transform.localScale;
            float? bed = SinkingHeight(model, death);
            if (bed.HasValue)
            {
                position.y = bed.Value;
                rotation *= CanalDestruction.Tilt(true);
            }
            else if (model is AtlasColossusStudyAppearance giant)
            {
                position.y -= giant.Height * .23f;
                rotation *= CanalDestruction.Tilt(false);
            }
            else if (model is AtlasAircraftStudyAppearance)
            {
                var map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
                if (MapQuery.TryGetSurfaceHeight(ref map.Value, death.Pose.Position, out float ground))
                    position.y = Mathf.Max(ground, map.Value.WaterY) - model.VisualBounds.min.y * scale.y;
            }
            else rotation = model.transform.rotation;
            var size = model.VisualBounds.size;
            var root = Matrix4x4.TRS(position, rotation, scale);
            var center = root.MultiplyPoint3x4(model.VisualBounds.center);
            bool underwater = bed.HasValue || death.UnderwaterDeath;
            wrecks.Add(new FrozenWreck { Death = death, Close = close, Middle = middle,
                Root = root, Center = center, Submerged = underwater, SunkVessel = bed.HasValue, OwnsMiddle = ownMiddle,
                Extent = Mathf.Max(size.x, size.z) * scale.x });
            if (wrecks.Count > CloseLimit)
            {
                var old = wrecks[wrecks.Count - CloseLimit - 1];
                if (old.Close) Release(old.Close);
                old.Close = null;
            }
        }

        bool OwnWreck(Entity unit, int team) => EntityManager.HasComponent<Wreckage>(unit) &&
            (team < 0 || EntityManager.GetComponentData<UnitSeatTeam>(unit).TeamIndex == team);

        void Chassis(Entity unit, bool show)
        {
            if (!EntityManager.HasComponent<UnitVisualParams>(unit)) return;
            var visual = EntityManager.GetComponentData<UnitVisualParams>(unit);
            float alpha = show ? 1 : 0;
            if (visual.Value.x == alpha) return;
            visual.Value.x = alpha;
            EntityManager.SetComponentData(unit, visual);
        }

        void RemoveWreck(int index, int team)
        {
            var wreck = wrecks[index];
            if (wreck.Close) Release(wreck.Close);
            if (wreck.OwnsMiddle && wreck.Middle) Release(wreck.Middle);
            Chassis(wreck.Death.Subject, OwnWreck(wreck.Death.Subject, team));
            wrecks.RemoveAt(index);
        }

        void ClearWrecks(int team)
        {
            while (wrecks.Count > 0) RemoveWreck(wrecks.Count - 1, team);
        }

        void DisposeWrecks()
        {
            ClearWrecks(events.Team);
            foreach (var mesh in baked.Values) if (mesh) Release(mesh);
            baked.Clear();
            if (wreckMaterial) Release(wreckMaterial);
            wreckMaterial = null;
        }

        void CullWrecks(bool skipped)
        {
            // 固定步逐刻撤销。即使下一绘制帧前恢复了视野，也只能看到原规则允许的中立底盘。
            int count = wrecks.Count;
            for (int i = wrecks.Count - 1; i >= 0; i--)
            {
                var wreck = wrecks[i];
                var death = wreck.Death;
                if (events.Tick - death.Tick >= death.DeathTicks)
                {
                    death.Point = wreck.Center;
                    if (wreck.SunkVessel) death.TargetBand = HeightBand.Deep;
                }
                if (skipped || !OwnWreck(death.Subject, events.Team) || !CanDisplay(death))
                    RemoveWreck(i, events.Team);
            }
            if (count != wrecks.Count && impacts.Plumes > 0) impacts.ClearParticles();
        }

        void DrawWrecks(bool hidden)
        {
            if (wrecks.Count == 0) return;
            if (events.Team >= 0) IndexSight(events.Tick, events.Team);
            CullWrecks(false);
            foreach (var wreck in wrecks)
            {
                var death = wreck.Death;
                float age = events.Tick - death.Tick + CombatPhase - death.DeathTicks;
                var previous = wreck.Detail;
                wreck.Detail = UnitDetail.Lod2;
                if (!hidden && age >= 0 && !events.Deaths.ContainsKey(death.Subject) && InView(wreck.Center))
                {
                    var projection = camera.projectionMatrix;
                    float depth = camera.WorldToViewportPoint(wreck.Center).z;
                    float w = projection.m33 - projection.m32 * depth;
                    float pixels = w <= 0 ? 0 : .5f * camera.pixelHeight * Mathf.Abs(projection.m11) * wreck.Extent / w;
                    var level = StrategicZoomController.ChooseDetail(previous, pixels);
                    if (level == UnitDetail.Lod0 && wreck.Close) wreck.Detail = UnitDetail.Lod0;
                    else if ((level is UnitDetail.Lod0 or UnitDetail.Lod1) && wreck.Middle) wreck.Detail = UnitDetail.Lod1;
                }
                if (previous != wreck.Detail) Chassis(death.Subject, !wreck.Drawn);
                if (!wreck.Drawn) continue;
                if (!wreckMaterial)
                {
                    wreckMaterial = new Material(Resources.Load<Shader>("CanalWreck"));
                    wreckMaterial.SetFloat("_Reflectance", WreckReflectance);
                }
                wreck.SmokeFade = wreck.Submerged ? 0 : Mathf.Clamp01(1 - age / SmokeTicks);
                var render = new RenderParams(wreckMaterial) { camera = camera,
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderMesh(render, wreck.Detail == UnitDetail.Lod0 ? wreck.Close : wreck.Middle, 0, wreck.Root);
            }
        }
    }
}
