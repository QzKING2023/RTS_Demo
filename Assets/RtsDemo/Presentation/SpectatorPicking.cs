using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace RtsDemo.Presentation
{
    internal static class SpectatorPicking
    {
        // Use the matrices that actually drew the last frame. Icons share a foreground
        // plane, so rank those by proximity to their projected center, then by SimId.
        internal static Entity Pick(EntityManager manager, Camera camera, Vector2 pointer, Ray ray,
            System.Collections.Generic.IReadOnlyDictionary<Entity, SpectatorProjection> projections)
        {
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var map = maps.IsEmptyIgnoreFilter ? default : maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            using var query = manager.CreateEntityQuery(typeof(UnitLayerLinks), typeof(SimId));
            using var units = query.ToEntityArray(Allocator.Temp);
            var appearances = manager.World.GetExistingSystemManaged<UnitAppearanceSystem>();
            var best = Entity.Null;
            uint bestId = uint.MaxValue;
            float score = float.PositiveInfinity;
            bool symbol = false;
            foreach (var unit in units)
            {
                if (!projections.TryGetValue(unit, out var item) ||
                    !SpectatorMotion.TryGetPose(manager, unit, out _, out var current) || item.Continuity != current) continue;
                var links = manager.GetComponentData<UnitLayerLinks>(unit);
                uint id = manager.GetComponentData<SimId>(unit).Value;
                if (item.SideMark.Contains(pointer))
                {
                    float rank = (pointer - item.DisplayCenter).sqrMagnitude;
                    if (!symbol || rank < score || rank == score && id < bestId)
                    {
                        best = unit;
                        bestId = id;
                        score = rank;
                        symbol = true;
                    }
                }
                Check(links.IconEntity, true);
                if (symbol) continue;
                Check(links.ChassisEntity);
                Check(links.TurretEntity);
                if (manager.HasComponent<UniversalFactoryVisualLinks>(unit))
                {
                    var factory = manager.GetComponentData<UniversalFactoryVisualLinks>(unit);
                    Check(factory.GantryLand);
                    Check(factory.GantryAir);
                    Check(factory.GantryNaval);
                }

                void Check(Entity layer, bool icon = false)
                {
                    if (layer == Entity.Null || manager.GetComponentData<UnitVisualParams>(layer).Value.x <= .001f)
                        return;
                    if (manager.HasComponent<MaterialMeshInfo>(layer))
                    {
                        var meshes = manager.GetSharedComponent<RenderMeshArray>(layer);
                        var mesh = meshes.GetMesh(manager.GetComponentData<MaterialMeshInfo>(layer));
                        Consider(mesh, manager.GetComponentData<LocalToWorld>(layer).Value, icon);
                    }
                    else if (appearances?.VisibleModel(id) is UnitAppearance model)
                    {
                        foreach (var part in model.GetComponentsInChildren<MeshFilter>())
                            if (part.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled)
                                Consider(part.sharedMesh, part.transform.localToWorldMatrix, false);
                    }
                }

                void Consider(Mesh mesh, Matrix4x4 transform, bool icon)
                {
                    if (!Intersect(mesh, transform, ray, out float distance)) return;
                    var hit = ray.GetPoint(distance);
                    float depth = Vector3.Dot(hit - camera.transform.position, camera.transform.forward);
                    if (depth < camera.nearClipPlane || depth > camera.farClipPlane) return;
                    float rank = icon
                        ? (pointer - (Vector2)camera.WorldToScreenPoint(transform.GetColumn(3))).sqrMagnitude
                        : distance;
                    if (icon == symbol && (rank > score || rank == score && id >= bestId)) return;
                    if (!icon && map.IsCreated &&
                        MapQuery.IsBallisticPathBlocked(ref map.Value, hit, -ray.direction, 0, distance)) return;
                    best = unit;
                    bestId = id;
                    score = rank;
                    symbol = icon;
                }
            }
            return best;
        }

        // Two-sided triangle hits, including flat layers. Keep direction unnormalized
        // after inversion so hit distances compare across different model scales.
        private static bool Intersect(Mesh mesh, Matrix4x4 matrix, Ray ray, out float distance)
        {
            distance = float.PositiveInfinity;
            var inverse = matrix.inverse;
            var origin = inverse.MultiplyPoint3x4(ray.origin);
            var direction = inverse.MultiplyVector(ray.direction);
            var bounds = mesh.bounds;
            bounds.Expand(.001f);
            if (!bounds.IntersectRay(new Ray(origin, direction))) return false;
            var points = mesh.vertices;
            var indices = mesh.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = points[indices[i]];
                var b = points[indices[i + 1]] - a;
                var c = points[indices[i + 2]] - a;
                var normal = Vector3.Cross(direction, c);
                float determinant = Vector3.Dot(b, normal);
                if (Mathf.Abs(determinant) < 1e-8f) continue;
                var delta = origin - a;
                float u = Vector3.Dot(delta, normal) / determinant;
                if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(delta, b);
                float v = Vector3.Dot(direction, q) / determinant;
                if (v < 0 || u + v > 1) continue;
                float t = Vector3.Dot(c, q) / determinant;
                if (t >= 0 && t < distance) distance = t;
            }
            return float.IsFinite(distance);
        }
    }
}
