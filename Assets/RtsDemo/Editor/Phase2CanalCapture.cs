using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    internal static class Phase2CanalCapture
    {
        // 与 ColossusLandingTests 相同的起终点和车道。中间只取固定里程，不模拟逐刻避让。
        static readonly int[] Stations = { 184, 176, 168, 160, 152, 146, 138 };

        internal static void Run(string folder, Camera camera, Light sun, BattlefieldRenderer field)
        {
            var blueprint = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            ref var map = ref blob.Value;
            if (!camera.orthographic || !map.HeightField.IsCreated || !blueprint.BakeCliffs)
                throw new InvalidOperationException("交火运河需要正交机位、连续三角面与断崖。");
            field.Build(blueprint);
            field.SetMatchTime(2);
            var mesh = field.GetComponent<MeshFilter>().sharedMesh;
            var overlay = mesh.GetSubMesh(1);
            if (overlay.indexCount == 0) throw new InvalidOperationException("没有水面叠加层。");
            var hidden = overlay;
            hidden.indexCount = 0;
            using var sky = new SpectatorDaylight(sun, Daylight.Afternoon, MapPreset.CrossfireCanal);
            var roster = UnitRosterFactory.CreateDefaultCatalog();
            var pair = new AtlasColossusStudyAppearance[2];
            var target = RenderTexture.GetTemporary(1280, 800, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                using var catalog = UnitCatalogBlob.Create(roster, Allocator.Persistent);
                if (!catalog.Value.TryGetById(122, out var def))
                    throw new InvalidOperationException("目录缺少实验级巨像（122）。");
                var prefab = (AtlasColossusStudyAppearance)Phase2SampleCapture.Prefab(122);
                for (int i = 0; i < pair.Length; i++) pair[i] = Object.Instantiate(prefab);
                camera.aspect = (float)target.width / target.height;
                camera.farClipPlane = 150;
                Bank(ref map, false);
                Bank(ref map, true);

                void Bank(ref MapBlueprintBlob terrain, bool northeast)
                {
                    string bank = northeast ? "NE" : "SW";
                    int sign = northeast ? -1 : 1;
                    float heading = -sign * math.PI * .5f;
                    float2 size = terrain.HeightField.Size;
                    float2 Point(float x, float z) => northeast ? size - new float2(x, z) : new float2(x, z);
                    var poses = new UnitPose[2];
                    foreach (var model in pair) model.gameObject.SetActive(true);
                    for (int step = 0; step < Stations.Length; step++)
                    {
                        int x = Stations[step];
                        for (int lane = 0; lane < 2; lane++)
                        {
                            float2 end = Point(x, lane == 0 ? 108 : 120);
                            if (step == 0) poses[lane] = new UnitPose { Position = end, HeadingRadians = heading };
                            Place(ref terrain, def, pair[lane], ref poses[lane], end, 184 - x);
                            if (step == 0 || step == Stations.Length - 1)
                                CheckEnds(ref terrain, def, poses[lane], step == 0);
                        }
                        if (new UnitOccupancy(def, poses[0]).Conflicts(new UnitOccupancy(def, poses[1])))
                            throw new InvalidOperationException($"{bank} 两车在 {poses[0].Position} 附近重叠。");

                        string name = $"{bank}-{step + 1:00}";
                        Vector3 center = (pair[0].transform.position + pair[1].transform.position) * .5f;
                        mesh.SetSubMesh(1, overlay, MeshUpdateFlags.DontRecalculateBounds);
                        View(center, new Vector3(sign, 1.15f, -.35f * sign), 14, 45);
                        Save(name + "-Water");
                        mesh.SetSubMesh(1, hidden, MeshUpdateFlags.DontRecalculateBounds);
                        Save(name + "-Bed");
                        // 深海处相机仍高于水面。近裁面距焦点 5.6 米，去掉车道外 8 米处的岩壁。
                        View(pair[0].transform.position, new Vector3(0, .23f, -sign), 8, 56, 50.4f);
                        Save(name + "-Side");
                    }

                    // 直线路线没有横坡。另在坡中静置，按真实四点支撑检查侧倾。
                    pair[1].gameObject.SetActive(false);
                    float2 mid = Point(160, 114);
                    var cross = new UnitPose { Position = mid, HeadingRadians = heading + math.radians(20) };
                    Place(ref terrain, def, pair[0], ref cross, mid, 0);
                    var body = pair[0].transform;
                    View(body.position, new Vector3(sign, .26f, -.364f * sign), 8, 34, 23);
                    Save(bank + "-08-Roll");
                    pair[0].gameObject.SetActive(false);
                    if (!terrain.HeightField.TryHeight(mid, out float y))
                        throw new InvalidOperationException("无法读取坡面高度。");
                    View(new Vector3(mid.x, y, mid.y), new Vector3(sign, 1, -.4f * sign), 4, 16);
                    Save(bank + "-09-Faces");
                    // 两岸取同一段平原崖壁，视线从低侧越过崖脚前一米的海床折坡。
                    var focus = Cliff(ref terrain.HeightField, Point(171.5f, 100), sign);
                    View(focus, new Vector3(0, 1.1f, sign), 8, 26, 18.5f);
                    Save(bank + "-10-Cliff");
                }

                void Save(string name) => Phase2VisualCapture.SaveFrame(folder, name, camera, target, image);

                void View(Vector3 focus, Vector3 offset, float halfHeight, float distance, float near = .1f)
                {
                    camera.orthographicSize = halfHeight;
                    camera.nearClipPlane = near;
                    camera.transform.SetPositionAndRotation(focus + offset.normalized * distance,
                        Quaternion.LookRotation(-offset, Vector3.up));
                }
            }
            finally
            {
                mesh.SetSubMesh(1, overlay, MeshUpdateFlags.DontRecalculateBounds);
                foreach (var model in pair) if (model) Object.DestroyImmediate(model.gameObject);
                foreach (var asset in roster.Definitions) Object.DestroyImmediate(asset);
                Object.DestroyImmediate(roster);
                Object.DestroyImmediate(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        static void Place(ref MapBlueprintBlob map, UnitDefinitionBlob def, AtlasColossusStudyAppearance model,
            ref UnitPose pose, float2 end, float travel)
        {
            var site = DomainMovement.Sweep(ref map, def, pose, end, pose.HeadingRadians);
            if (!site.Allowed)
                throw new InvalidOperationException($"实验级巨像（122）从 {pose.Position} 到 {end} 受阻，原因 {site.Reason}。");
            pose.Position = end;
            pose.Elevation = site.Center.y;
            if (!MovementSupport.TryGet(ref map, def, pose, out var support) || !support.Allowed ||
                !math.all(math.isfinite(support.Normal)) || !(support.Normal.y > 0) ||
                !(math.abs(pose.BottomY(def.Space) - support.Height) <= .0001f))
                throw new InvalidOperationException($"实验级巨像（122）在 {end} 支撑无效。");

            // 与 AtlasModelPose.Align 一致，绕底部接地点旋转，模型原点离底部一个底盘半径。
            Quaternion rotation = MovementSupport.Rotation(pose.HeadingRadians, support.Normal);
            Vector3 sole = new(end.x, support.Height, end.y);
            model.transform.localScale = Vector3.one * def.ChassisRadius;
            model.transform.SetPositionAndRotation(sole + rotation * Vector3.up * def.ChassisRadius, rotation);
            var motion = new UnitMotion
            {
                Battlefield = true, GroundNormal = Vector3.up, Travel = travel,
                TransportPose = AtlasColossusFactory.IsWading(ref map, def, pose), ColossusMountsIndependent = true
            };
            Phase2ColossusSample.Apply(model, UnitDetail.Lod0, 480, Daylight.Afternoon, 0, motion);
            model.FitLanding(ref map.HeightField);
        }

        static void CheckEnds(ref MapBlueprintBlob map, UnitDefinitionBlob def, UnitPose pose, bool deep)
        {
            float level = deep ? map.Elevations.SeabedY : map.Elevations.PlainsY;
            if (math.abs(pose.BottomY(def.Space) - level) > .0001f ||
                AtlasColossusFactory.IsWading(ref map, def, pose) != deep)
                throw new InvalidOperationException($"起终点水深或支撑不符，位置 {pose.Position}。");
            foreach (int sign in new[] { -1, 1 })
                if (!map.HeightField.TryHeight(pose.Position + new float2(sign * 6.9f, 0), out float y) ||
                    math.abs(y - level) > .0001f)
                    throw new InvalidOperationException($"车体未完整处于海床或干地，位置 {pose.Position}。");
        }

        static Vector3 Cliff(ref TerrainHeightField field, float2 mid, int sign)
        {
            for (int i = 0; i < field.Walls.Length; i++)
            {
                var wall = field.Walls[i];
                if (wall.AlongZ || wall.Start.x + .5f != mid.x || wall.Start.y != mid.y) continue;
                float2 heights = wall.Heights(.5f);
                if (sign * (heights.x - heights.y) < 12) break;
                return new Vector3(mid.x, math.csum(heights) * .5f, mid.y);
            }
            throw new InvalidOperationException($"在 {mid} 未找到朝向与落差相符的平原断崖。");
        }
    }
}
