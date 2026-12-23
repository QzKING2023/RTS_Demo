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
            bool legacyIcons = !display.CleanView && StrategicZoomMath.ComputeWeights(zoomPercent).TacticalIconAlpha > .001f;
            bool aids = !display.CleanView && !display.HideHeight && zoomPercent <= StrategicZoomMath.BlendStartZoom;
            using var query = manager.CreateEntityQuery(typeof(UnitLayerLinks), typeof(SimId), ComponentType.Exclude<EmbarkedState>());
            using var units = query.ToEntityArray(Allocator.Temp);
            foreach (var unit in units)
            {
                if (!SpectatorMotion.TryGetPose(manager, unit, out var pose, out uint continuity)) continue;
                var center = spectatorCamera.WorldToScreenPoint(pose.Center);
                if (center.z <= spectatorCamera.nearClipPlane || center.z > spectatorCamera.farClipPlane) continue;
                var links = manager.GetComponentData<UnitLayerLinks>(unit);
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                var definition = catalog.Value.GetByIndex(identity.CatalogIndex);
                var visual = manager.GetComponentData<UnitVisualState>(unit);
                if (manager.HasComponent<MotherMassState>(unit))
                    visual.VisualScale *= MotherMassRules.Scale(manager.GetComponentData<MotherMassState>(unit).CurrentMass);
                var body = new UnitLayerPose(definition, pose, default, visual, default, default);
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
                if (prefab != null && prefab.HasDetails)
                {
                    var samples = manager.GetComponentData<UnitPoseSamples>(unit);
                    item.Detail = CurrentView == SpectatorView.FullMap ? UnitDetail.Symbol :
                        ChooseDetail(samples.Detail, item.ModelPixels);
                    if (samples.Detail != item.Detail)
                    {
                        samples.Detail = item.Detail;
                        manager.SetComponentData(unit, samples);
                    }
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

        // Crossing several thresholds in one frame is legal. The last displayed
        // level owns its overlap band until identification continuity is lost.
        private static UnitDetail ChooseDetail(UnitDetail previous, float pixels)
        {
            if (pixels >= (previous == UnitDetail.Lod0 ? 180 : 210)) return UnitDetail.Lod0;
            if (pixels >= (previous is UnitDetail.Lod0 or UnitDetail.Lod1 ? 90 : 106)) return UnitDetail.Lod1;
            if (pixels >= (previous == UnitDetail.Symbol ? 48 : 40)) return UnitDetail.Lod2;
            return UnitDetail.Symbol;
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
