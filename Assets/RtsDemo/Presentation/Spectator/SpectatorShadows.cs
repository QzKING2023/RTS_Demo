using System;
using RtsDemo.Map;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RtsDemo.Presentation
{
    public sealed class SpectatorShadows : IDisposable
    {
        const int Resolution = 512;
        static readonly int Heights = Shader.PropertyToID("_RtsBlockingHeight");
        static readonly int Scale = Shader.PropertyToID("_RtsShadowScale");
        readonly Texture2D texture;
        readonly Camera camera;
        readonly StrategicZoomController zoom;
        UniversalRenderPipelineAsset pipeline;
        int resolution, cascades;
        float distance;

        // 从每个纹素中心向光源追到格边。以光线上升的世界高度为参数，
        // 避免从最后一个高地纹素中心提前下落，也避免斜射时按整行取整。
        public static float[] Bake(MapBlueprint map, Vector3 ray, int size = Resolution)
        {
            if (ray.y >= 0 || size < 2) throw new ArgumentOutOfRangeException();
            var direction = new float2(ray.x, ray.z) / (ray.y * map.CellSize);
            if (!math.all(math.isfinite(direction))) throw new ArgumentOutOfRangeException(nameof(ray));
            int2 step = (int2)math.sign(direction);
            var stride = new float2(step.x == 0 ? float.PositiveInfinity : 1f / math.abs(direction.x),
                step.y == 0 ? float.PositiveInfinity : 1f / math.abs(direction.y));
            var result = new float[size * size];
            for (int v = 0; v < size; ++v)
            for (int u = 0; u < size; ++u)
            {
                float2 point = new float2(u + .5f, v + .5f) * (float2)map.Size / size;
                int2 cell = (int2)point;
                float2 local = point - cell;
                float height = MapQuery.SurfaceHeight(map[cell], local, map.Elevations);
                float nextX = step.x == 0 ? float.PositiveInfinity : (step.x > 0 ? 1 - local.x : local.x) * stride.x;
                float nextZ = step.y == 0 ? float.PositiveInfinity : (step.y > 0 ? 1 - local.y : local.y) * stride.y;
                while (true)
                {
                    float rise = math.min(nextX, nextZ);
                    if (height + rise >= map.Elevations.PlateauY) break;

                    // 格内坡面是线性的，只需比较两端。断崖则要分别取格边两侧的高度。
                    float2 edge = point + direction * rise;
                    if (map[cell].Ramp != RampDirection.None)
                        height = math.max(height, MapQuery.SurfaceHeight(map[cell], math.saturate(edge - cell),
                            map.Elevations) - rise);
                    if (nextX == rise) { cell.x += step.x; nextX += stride.x; }
                    if (nextZ == rise) { cell.y += step.y; nextZ += stride.y; }
                    if (math.any(cell < 0 | cell >= map.Size)) break;
                    height = math.max(height, MapQuery.SurfaceHeight(map[cell], math.saturate(edge - cell),
                        map.Elevations) - rise);
                }
                result[v * size + u] = height;
            }
            return result;
        }

        public SpectatorShadows(MapBlueprint map, Light sun, Camera camera, StrategicZoomController zoom)
        {
            this.camera = camera;
            this.zoom = zoom;
            var data = Bake(map, sun.transform.forward);
            texture = new Texture2D(Resolution, Resolution, TextureFormat.RFloat, false, true)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            texture.SetPixelData(data, 0);
            texture.Apply(false, true);
            Shader.SetGlobalTexture(Heights, texture);
            Shader.SetGlobalVector(Scale, new Vector4(1f / (map.Size.x * map.CellSize),
                1f / (map.Size.y * map.CellSize), 1, 0));
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        public static bool Cast(bool identified, bool fullMap, float pixels) =>
            identified && !fullMap && pixels >= 40;

        // Limit temporary URP settings to the spectator camera's render.
        void Begin(ScriptableRenderContext context, Camera view)
        {
            if (view != camera || !zoom || pipeline ||
                GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset asset) return;
            pipeline = asset;
            resolution = asset.mainLightShadowmapResolution;
            cascades = asset.shadowCascadeCount;
            distance = asset.shadowDistance;
            bool near = zoom.ZoomPercent > StrategicZoomMath.BlendStartZoom;
            asset.shadowCascadeCount = near ? 2 : 1;
            asset.mainLightShadowmapResolution = near ? 2048 : 1024;
            asset.shadowDistance = zoom.CurrentView == SpectatorView.FullMap ? 0 :
                Vector3.Distance(view.transform.position, zoom.FocusPoint) + 2 * view.orthographicSize + 8;
        }

        void End(ScriptableRenderContext context, Camera view)
        {
            if (view == camera) Restore();
        }

        void Restore()
        {
            if (!pipeline) return;
            pipeline.shadowDistance = distance;
            pipeline.shadowCascadeCount = cascades;
            pipeline.mainLightShadowmapResolution = resolution;
            pipeline = null;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            Restore();
            Shader.SetGlobalVector(Scale, Vector4.zero);
            Shader.SetGlobalTexture(Heights, null);
            UnityEngine.Object.Destroy(texture);
        }
    }
}
