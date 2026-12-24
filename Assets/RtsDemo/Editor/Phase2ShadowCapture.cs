using System;
using System.Reflection;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    public static class Phase2ShadowCapture
    {
        // 编辑器程序集没有表现层的内部访问权。复用正式方法，签名变化时直接中止。
        static MethodInfo Hook(Type type, string name, Type argument) =>
            type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { argument }, null)
            ?? throw new MissingMethodException(type.Name, name);

        static readonly MethodInfo Detail = Hook(typeof(UnitAppearance), "SetDetail", typeof(UnitDetail));
        static readonly MethodInfo Casting = Hook(typeof(UnitAppearance), "SetCasting", typeof(bool));
        static readonly MethodInfo Passage = Hook(typeof(UniversalFactoryAppearance), "SetPassage", typeof(Bounds?));

        public static void OpenGate(UniversalFactoryAppearance factory, bool open)
        {
            var box = new Bounds(factory.Exit.position + Vector3.up * .6f, new Vector3(1.26f, 1.36f, 2));
            Passage.Invoke(factory, new object[] { open ? (Bounds?)box : null });
        }

        public static void ApplyModel(UnitAppearance model, UnitDetail detail, float pixels)
        {
            Detail.Invoke(model, new object[] { detail });
            Casting.Invoke(model, new object[] { SpectatorShadows.Cast(true, false, pixels) });
            var ink = StrategicZoomController.OutlineFor(detail, pixels, model is LinebackerAppearance);
            model.SetColors(UnitSeatColor.FromSeat(0).Value, new Vector4(1, 0, ink.x, ink.y));
            model.Pose(new UnitMotion { GroundNormal = Vector3.up, Battlefield = true, Tick = 60, Time = 2 });
        }

        internal static void Run(string folder, Camera camera, Volume volume, Light sun, BattlefieldRenderer field)
        {
            if (!camera.orthographic || sun.shadows == LightShadows.None ||
                !camera.GetUniversalAdditionalCameraData().renderShadows)
                throw new InvalidOperationException("观战正交机位或主光阴影未启用。");
            using var sky = new SpectatorDaylight(sun, Daylight.Afternoon);
            SpectatorGrade.Select(volume, TonemappingMode.AgX);
            var target = RenderTexture.GetTemporary(960, 600, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            camera.aspect = (float)target.width / target.height;
            var oldHeight = Shader.GetGlobalTexture("_RtsBlockingHeight");
            var oldScale = Shader.GetGlobalVector("_RtsShadowScale");
            var height = new Texture2D(512, 512, TextureFormat.RFloat, false, true)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            try
            {
                var tank = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/111"))
                    .GetComponent<UnitAppearance>();
                tank.transform.SetPositionAndRotation(new Vector3(32.95f, 4.6f, 64), Quaternion.Euler(0, 145, 0));
                tank.transform.localScale = Vector3.one * .6f;
                Frame(new Vector3(33, 5, 64), 36, -32, 3);
                ApplyModel(tank, UnitDetail.Lod0, ProjectedExtent(tank, camera) * target.height / camera.orthographicSize);
                Terrain(5);
                Shot("Cliff-Low");
                Terrain(6);
                Shot("Cliff-High");

                var origin = new Vector3(80, 4, 64);
                var factory = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/108"))
                    .GetComponent<UniversalFactoryAppearance>();
                factory.transform.SetPositionAndRotation(origin + Vector3.up * 2, Quaternion.identity);
                factory.transform.localScale = Vector3.one * 2;
                factory.SetConfiguration(FactoryModuleKind.Land, TechTier.T1);
                Frame(factory.Exit.position + Vector3.up, 28, 204, 3);
                ApplyModel(factory, UnitDetail.Lod0, ProjectedExtent(factory, camera) * target.height / camera.orthographicSize);
                OpenGate(factory, false);
                Shot("Gate-Closed");
                OpenGate(factory, true);
                Shot("Gate-Open");
                factory.gameObject.SetActive(false);

                // 最远一帧的地面半宽约 57 米，缩放组单独对准 128 米地图中心。
                tank.transform.position = new Vector3(64, 4.6f, 64);
                Frame(tank.transform.position, 44, 0, 1);
                CaptureZoom(tank, camera, target.height, Shot);
            }
            finally
            {
                Shader.SetGlobalTexture("_RtsBlockingHeight", oldHeight);
                Shader.SetGlobalVector("_RtsShadowScale", oldScale);
                Object.DestroyImmediate(height);
                Object.DestroyImmediate(image);
                RenderTexture.ReleaseTemporary(target);
            }

            void Shot(string name) => Phase2VisualCapture.SaveFrame(folder, name, camera, target, image);

            void Frame(Vector3 focus, float pitch, float yaw, float size)
            {
                camera.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
                camera.transform.position = focus - camera.transform.forward * 28;
                camera.orthographicSize = size;
            }

            void Terrain(float plateau)
            {
                var cells = new MapCell[32 * 32];
                for (int i = 0; i < cells.Length; ++i)
                    cells[i] = new MapCell(i % 32 < 8 ? ElevationTier.Plateau : ElevationTier.Plains);
                var map = new MapBlueprint(new int2(32, 32), 4, new MapElevations(-11, -3, 3, 4, plateau),
                    MapSymmetry.MirrorZ, cells, Array.Empty<int2>());
                field.Build(map, heightShadows: true);
                field.SetMatchTime(2);
                // 编辑模式下即时释放贴图，使用正式烘焙和场景管线的阴影设置。
                height.SetPixelData(SpectatorShadows.Bake(map, sun.transform.forward, height.width), 0);
                height.Apply(false, false);
                Shader.SetGlobalTexture("_RtsBlockingHeight", height);
                Shader.SetGlobalVector("_RtsShadowScale", new Vector4(1f / 128, 1f / 128, 1, 0));
            }
        }

        static float ProjectedExtent(UnitAppearance model, Camera camera)
        {
            // 用八个包围盒角点的正交投影反算机位，避免依赖批处理窗口的分辨率。
            var bounds = model.VisualBounds;
            var view = camera.worldToCameraMatrix * model.transform.localToWorldMatrix;
            var projected = new Bounds(view.MultiplyPoint3x4(bounds.center), Vector3.zero);
            for (int i = 0; i < 8; ++i)
                projected.Encapsulate(view.MultiplyPoint3x4(new Vector3(
                    (i & 1) == 0 ? bounds.min.x : bounds.max.x, (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (i & 4) == 0 ? bounds.min.z : bounds.max.z)));
            return Mathf.Max(projected.extents.x, projected.extents.y);
        }

        static void CaptureZoom(UnitAppearance tank, Camera camera, int height, Action<string> shot)
        {
            float extent = ProjectedExtent(tank, camera);
            var icon = new GameObject("T1 轻型坦克战术图标", typeof(MeshFilter), typeof(MeshRenderer));
            var mesh = TacticalIconMeshLibrary.BuildMesh(TacticalIconShape.SurfaceHull, TechTier.T1, Faction.Atlas);
            var material = new Material(Shader.Find("RtsDemo/UnitDotsUnlit"));
            material.SetVector("_SeatColor", UnitSeatColor.FromSeat(0).Value);
            icon.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = icon.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var focus = tank.transform.position;
            var view = camera.transform;
            icon.transform.rotation = view.rotation;
            try
            {
                var detail = UnitDetail.Legacy;
                foreach (var (label, pixels) in new[] { ("Near", 240), ("Mid", 120), ("Far", 60),
                    ("Out", 48), ("Out", 44), ("Out", 40), ("Out", 39),
                    ("In", 40), ("In", 44), ("In", 47), ("In", 48) })
                {
                    camera.orthographicSize = extent * height / pixels;
                    // 俯角 44° 时，画面下沿比中心少约半高 × cot(44°) 的视深。
                    // 另留 5 米容纳高地和近裁面，最远机距约 42 米，坦克仍在主光的 50 米内。
                    float distance = Mathf.Max(28, camera.orthographicSize / Mathf.Tan(44 * Mathf.Deg2Rad) + 5);
                    view.position = focus - view.forward * distance;
                    detail = StrategicZoomController.ChooseDetail(detail, pixels);
                    bool symbol = detail == UnitDetail.Symbol;
                    tank.gameObject.SetActive(!symbol);
                    icon.SetActive(symbol);
                    if (symbol)
                    {
                        var hull = StrategicZoomController.TankIconPose(pixels, false, tank.transform.rotation,
                            view.rotation, 28);
                        material.SetVector("_VisualParams", new Vector4(1, hull.x, hull.y, hull.z));
                        // 沿同一条正交视线移到近裁面后方，保持锚点和像素尺寸，避免地面截断阶位条。
                        icon.transform.position = view.position + view.forward * (camera.nearClipPlane + 1);
                        icon.transform.localScale = Vector3.one * (28 * 2 * camera.orthographicSize /
                            (height * TacticalIconMeshLibrary.NominalHeight));
                    }
                    else ApplyModel(tank, detail, pixels);
                    shot($"{label}-{pixels}");
                }
            }
            finally
            {
                Object.DestroyImmediate(icon);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
