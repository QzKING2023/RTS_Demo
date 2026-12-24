using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Rendering;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // Bottom-left output pixels. Anchor never moves with symbol layout.
    public struct SpectatorProjection
    {
        public uint SimId, Continuity;
        public HeightBand Band;
        public Vector2 Anchor, DisplayCenter;
        public Vector2? GuideEnd;
        public float ModelPixels;
        public bool Crowded;
        internal bool Expanded;
        public UnitDetail Detail;
        public Rect SymbolBounds, SideMark, HitBounds;
    }

    public sealed partial class StrategicZoomController
    {
        private readonly Dictionary<Entity, SpectatorProjection> projections = new();
        internal bool UseDynamicShadows { get; set; }
        public IReadOnlyDictionary<Entity, SpectatorProjection> Projections => projections;

        private void ProjectUnits()
        {
            projections.Clear();
            if (!configured || publishedWorld == null || !publishedWorld.IsCreated) return;
            var manager = publishedWorld.EntityManager;
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            using var displays = manager.CreateEntityQuery(typeof(SpectatorDisplay));
            if (catalogs.IsEmptyIgnoreFilter || displays.IsEmptyIgnoreFilter) return;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var terrain = maps.IsEmptyIgnoreFilter ? default : maps.GetSingleton<MapBlueprintSingleton>();
            var display = displays.GetSingleton<SpectatorDisplay>();
            var appearances = publishedWorld.GetExistingSystemManaged<UnitAppearanceSystem>();
            var cameraRotation = spectatorCamera.transform.rotation;
            bool fullMap = CurrentView == SpectatorView.FullMap;
            bool legacyIcons = !display.CleanView && StrategicZoomMath.ComputeWeights(zoomPercent).TacticalIconAlpha > .001f;
            bool aids = !display.CleanView && !display.HideHeight && zoomPercent <= StrategicZoomMath.BlendStartZoom;
            using var query = manager.CreateEntityQuery(typeof(UnitLayerLinks), typeof(SimId), ComponentType.Exclude<EmbarkedState>());
            using var units = query.ToEntityArray(Allocator.Temp);
            foreach (var unit in units)
            {
                if (!SpectatorMotion.TryGetPose(manager, unit, out var pose, out uint continuity)) continue;
                var links = manager.GetComponentData<UnitLayerLinks>(unit);
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                var definition = catalog.Value.GetByIndex(identity.CatalogIndex);
                var visual = manager.GetComponentData<UnitVisualState>(unit);
                if (manager.HasComponent<MotherMassState>(unit))
                    visual.VisualScale *= MotherMassRules.Scale(manager.GetComponentData<MotherMassState>(unit).CurrentMass);
                definition.Identity = identity;
                var body = new UnitLayerPose(definition, pose, default, visual, default, terrain);
                var center = spectatorCamera.WorldToScreenPoint(body.IconAnchor);
                if (center.z <= spectatorCamera.nearClipPlane || center.z > spectatorCamera.farClipPlane) continue;
                var frame = body.Get(UnitLayerKind.Chassis).Transform;
                uint source = manager.GetComponentData<SimId>(unit).Value;
                var prefab = appearances?.VisibleModel(source) ?? appearances?.Find(identity.UnitId);
                if (prefab != null && identity.Faction == Faction.Atlas)
                {
                    var building = manager.HasComponent<AtlasBuilding>(unit)
                        ? manager.GetComponentData<AtlasBuilding>(unit) : default;
                    AtlasModelPose.Align(ref frame, prefab, identity, definition, building, terrain);
                    if (building.IsAirborne) definition.Space.Band = HeightBand.LowAir;
                    else if (identity.Domain == CombatDomain.SeaSurface) definition.Space.Band = HeightBand.SeaSurface;
                    else if (identity.Domain == CombatDomain.Submerged && definition.Space.Band == HeightBand.Ground)
                        definition.Space.Band = HeightBand.Shallow;
                }
                var scale = Vector3.one * frame.Scale;
                Bounds bounds;
                if (prefab != null) bounds = prefab.VisualBounds;
                else
                {
                    var mesh = manager.GetComponentData<RenderBounds>(links.ChassisEntity).Value;
                    bounds = new Bounds(mesh.Center, mesh.Extents * 2);
                    scale.y = body.HullDepth;
                }
                var model = ProjectBounds(bounds, Matrix4x4.TRS(frame.Position, frame.Rotation, scale));
                var item = new SpectatorProjection
                {
                    Anchor = center, DisplayCenter = center, Band = definition.Space.Band,
                    SimId = source, Continuity = continuity,
                    ModelPixels = Mathf.Max(model.width, model.height)
                };
                bool icons = legacyIcons;
                if (prefab != null)
                {
                    bool detailed = prefab.HasDetails;
                    bool tank = prefab is LinebackerAppearance;
                    var hull = detailed && tank
                        ? TankIconPose(item.ModelPixels, fullMap, frame.Rotation, cameraRotation,
                            iconHeightPixels) : Vector3.zero;
                    item.Detail = PublishDetail(manager, unit, item.ModelPixels, detailed,
                        fullMap, UseDynamicShadows, hull, tank);
                    if (detailed)
                        icons = !display.CleanView && item.Detail == UnitDetail.Symbol;
                }
                var icon = manager.GetComponentData<RenderBounds>(links.IconEntity).Value;
                float px = iconHeightPixels / TacticalIconMeshLibrary.NominalHeight;
                var symbol = new Rect(item.Anchor + (Vector2)(Vector3)icon.Min * px, (Vector2)(Vector3)icon.Extents * (2 * px));
                if (aids && item.Band is HeightBand.LowAir or HeightBand.HighAir or HeightBand.Shallow or HeightBand.Deep)
                {
                    bool doubleMark = item.Band is HeightBand.HighAir or HeightBand.Deep;
                    float x = icons ? symbol.xMax : Mathf.Max(model.xMax, center.x + 8);
                    item.SideMark = new Rect(x + 2, center.y - (doubleMark ? 6 : 4), 12, doubleMark ? 14 : 9);
                    if (zoomPercent > StrategicZoomMath.BlendEndZoom && map != null)
                        item.GuideEnd = spectatorCamera.WorldToScreenPoint(
                            new Vector3(pose.Position.x, SurfaceHeight(pose.Position), pose.Position.y));
                    symbol.xMax = item.SideMark.xMax;
                    model.xMax = Mathf.Max(model.xMax, item.SideMark.xMax);
                    model.yMin = Mathf.Min(model.yMin, item.SideMark.yMin);
                    model.yMax = Mathf.Max(model.yMax, item.SideMark.yMax);
                }
                item.SymbolBounds = icons ? symbol : default;
                item.HitBounds = icons ? symbol : model;
                projections.Add(unit, item);
            }
        }

        public static UnitDetail PublishDetail(EntityManager manager, Entity unit, float pixels,
            bool detailed, bool fullMap, bool dynamicShadows, Vector3 hull = default, bool tank = false)
        {
            var samples = manager.GetComponentData<UnitPoseSamples>(unit);
            var detail = !detailed ? UnitDetail.Legacy :
                fullMap ? UnitDetail.Symbol : ChooseDetail(samples.Detail, pixels);
            bool cast = dynamicShadows && detail != UnitDetail.Symbol && SpectatorShadows.Cast(true, fullMap, pixels);
            var outline = OutlineFor(detail, pixels, tank);
            if (detail != UnitDetail.Symbol || fullMap) hull = default;
            if (samples.Detail != detail || samples.CastShadow != cast ||
                !samples.IconPose.Equals((Unity.Mathematics.float3)hull) ||
                samples.Outline.x != outline.x || samples.Outline.y != outline.y)
            {
                samples.IconPose = hull;
                samples.Outline = outline;
                samples.CastShadow = cast;
                samples.Detail = detail;
                manager.SetComponentData(unit, samples);
            }
            return detail;
        }

        // Crossing several thresholds in one frame is legal. The last displayed
        // level owns its overlap band until identification continuity is lost.
        public static UnitDetail ChooseDetail(UnitDetail previous, float pixels)
        {
            if (pixels >= (previous == UnitDetail.Lod0 ? 180 : 210)) return UnitDetail.Lod0;
            if (pixels >= (previous is UnitDetail.Lod0 or UnitDetail.Lod1 ? 90 : 106)) return UnitDetail.Lod1;
            if (pixels >= (previous == UnitDetail.Symbol ? 48 : 40)) return UnitDetail.Lod2;
            return UnitDetail.Symbol;
        }

        // 沿车身纵轴伸长八边形。方向外积对前后反向给出同一矩阵，横向行驶时也连续。
        // 三个分量存对称矩阵的 -xx、xy、yy，首项为负时才启用图标变形。
        public static Vector3 TankIconPose(float pixels, bool fullMap, Quaternion rotation,
            Quaternion cameraRotation, float iconHeight)
        {
            if (fullMap || pixels <= 24 || pixels >= 48) return default;
            float weight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(24, 39, pixels));
            var right = cameraRotation * Vector3.right;
            float x = Vector3.Dot(right, rotation * Vector3.forward);
            float y = Vector3.Dot(right, rotation * Vector3.right);
            float pitch = Mathf.Clamp(Mathf.Abs((cameraRotation * Vector3.forward).y), .55f, .85f);
            // 原包围盒包含炮管回转空间。临界处车体实际宽度约为投影长边的四成。
            float scale = Mathf.Clamp(.48f * pixels / iconHeight, .67f, .82f);
            float xx = scale * (.8f + .47f * x * x);
            float xy = scale * .47f * x * y * Mathf.Sqrt(pitch);
            float yy = scale * (.8f + .47f * y * y) * pitch;
            // 取八边形两组对称角点的最大投影。先整体缩放到原点击框内，再从原形线性过渡。
            float cross = Mathf.Abs(xy);
            float width = Mathf.Max(.8f * xx + .48f * cross, .6f * xx + .68f * cross);
            float height = Mathf.Max(.8f * cross + .48f * yy, .6f * cross + .68f * yy);
            float fit = Mathf.Min(1, Mathf.Min(.799f / width, .679f / height));
            return Vector3.Lerp(new Vector3(-1, 0, 1), new Vector3(-xx, xy, yy) * fit, weight);
        }

        // The last few model pixels converge towards the icon's flat seat paint.
        // The existing hysteresis still gives either the icon or the mesh sole ownership.
        public static Vector2 OutlineFor(UnitDetail detail, float pixels, bool tank = false)
        {
            if (detail == UnitDetail.Symbol || pixels < 40) return Vector2.zero;
            float far = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(210, 60, pixels));
            // 两个方向共用同一条曲线，拉近第一次出现模型时也已接近席位色。
            float handoff = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(tank ? 84 : 48, 40, pixels));
            return new Vector2(.25f + .95f * far + .25f * handoff, .55f * far + .45f * handoff);
        }

        private Rect ProjectBounds(Bounds bounds, Matrix4x4 transformMatrix)
        {
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            for (int i = 0; i < 8; ++i)
            {
                var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                Vector2 pixel = spectatorCamera.WorldToScreenPoint(transformMatrix.MultiplyPoint3x4(corner));
                min = Vector2.Min(min, pixel);
                max = Vector2.Max(max, pixel);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
