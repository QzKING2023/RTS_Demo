using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // Height 为车身中心正下方的支撑平面标高，已计入悬挂抬升。Normal 使用世界坐标。
    public struct MovementSupport
    {
        public float Height;
        public float3 Normal;
        public float ClearanceRemaining;
        public readonly bool Allowed => ClearanceRemaining >= 0;

        // 在支撑平面内保留水平投影的朝向。模拟附件和显示层共用这一旋转。
        public static quaternion Rotation(float headingRadians, float3 normal)
        {
            var heading = quaternion.RotateY(headingRadians);
            if (normal.x == 0 && normal.z == 0) return heading;
            float3 forward = math.forward(heading);
            forward.y = -math.dot(forward, normal) / normal.y;
            return quaternion.LookRotationSafe(forward, normal);
        }

        internal static bool Applies(ref MapBlueprintBlob map, UnitIdentity id) =>
            map.HeightField.IsCreated && !id.IsStructure && (id.WalksOnSeabed ||
                id.Domain == CombatDomain.Land && !id.Hover && !id.IsAmphibious && !id.IsUniversalFactory);

        // 工程初值，单位为米。四个接地点均落在组合圆盘内，纵向支撑长取车长的八成。
        // 巨像的半支撑长为 5.52 米，按登陆坡主体坡度折到水平面需约 1.49 米余量。
        internal readonly struct Geometry
        {
            public readonly float Reach, HalfTrack, Nose, Clearance, Travel;

            public Geometry(in UnitDefinitionBlob def)
            {
                var shape = MovementFootprint.For(def);
                Reach = .8f * shape.HalfLength;
                HalfTrack = .5f * shape.Radius;
                Nose = shape.HalfLength;
                var support = UnitGeometryCatalog.TryLand(def.Identity.UnitId, out var geometry)
                    ? geometry.Support : LandSupport.Tracked(.32f * shape.Radius, .16f * shape.Radius);
                Clearance = support.Clearance;
                Travel = support.Travel;
            }
        }

        // 工程初值均为高差 / 水平距离。巨像允许沿交火运河主体坡（69/128）直行。
        // 第四项是达到最大上坡坡度时的速度比例。四项共同参与通行缓存分组。
        internal static float4 Limits(ushort id) => UnitGeometryCatalog.TryLand(id, out var geometry)
            ? geometry.Support.Limits : LandSupport.Tracked(0, 0).Limits;

        internal static float SpeedFactor(float grade, float4 limits)
        {
            if (grade >= 0) return math.lerp(1f, limits.w, math.saturate(grade / limits.x));
            // 下坡在下限的四分之一处达到最高速，随后逐渐制动。
            float descent = math.saturate(-grade / limits.y);
            return descent <= .25f ? 1f + .6f * descent : math.lerp(1.15f, .5f, (descent - .25f) / .75f);
        }

        // 避让与直行共享起点的四点支撑坡度，各自按实际位移投影。
        internal static float2 StartSlope(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose pose)
        {
            if (!Applies(ref map, def.Identity)) return default;
            var g = new Geometry(def);
            float2 p = pose.Position;
            if (math.any(p < 0 | p >= (float2)map.HeightField.Size) ||
                Flat(ref map.HeightField, p, p, g.Nose, out _)) return default;
            float2 axis = MovementFootprint.Axis(pose.HeadingRadians);
            if (!Contacts(ref map.HeightField, g, p, axis, out _, out float pitch, out float roll))
                return default; // 提交扫掠会拒绝无支撑的姿态。
            return pitch * axis + roll * new float2(axis.y, -axis.x);
        }

        // 跨壁时没有共同支撑面。查询成功后仍需检查 Allowed，作战域由 Sweep 负责。
        public static bool TryGet(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose pose,
            out MovementSupport support)
        {
            support = default;
            if (!Applies(ref map, def.Identity)) return false;
            var g = new Geometry(def);
            float2 p = pose.Position;
            if (math.all(p >= g.Nose & p <= (float2)map.HeightField.Size - g.Nose) &&
                Flat(ref map.HeightField, p, p, g.Nose, out float y))
            {
                support.Height = y;
                support.Normal = math.up();
                support.ClearanceRemaining = g.Clearance + g.Travel;
                return true;
            }
            float2 axis = MovementFootprint.Axis(pose.HeadingRadians);
            if (TouchesWall(ref map.HeightField, MovementFootprint.For(def), p, axis)) return false;
            return Sample(ref map.HeightField, g, p, axis, out support, out _);
        }

        // 显示和静态姿态查询没有经过移动扫掠。按相同的组合圆盘检查壁面，
        // 即使落差小于悬挂余量，也不能把断崖两侧的高度拟合成斜面。
        static bool TouchesWall(ref TerrainHeightField field, MovementFootprint shape, float2 p, float2 axis)
        {
            if (field.Walls.Length == 0) return false;
            int2 size = field.Size / TerrainHeightField.Side;
            int2 lo = math.max(0, (int2)math.ceil((p - shape.HalfLength) / TerrainHeightField.Side) - 1);
            int2 hi = math.min(size - 1, (int2)math.floor((p + shape.HalfLength) / TerrainHeightField.Side));
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var macro = field.Macros[z * size.x + x];
                for (int i = macro.FirstWall; i < macro.FirstWall + macro.WallCount; i++)
                {
                    var wall = field.Walls[i];
                    for (int j = -shape.Pairs; j <= shape.Pairs; j++)
                    {
                        float2 center = p + axis * (j * shape.Spacing);
                        var disk = new FootprintSweep(center, center, shape.Radius);
                        if (math.isfinite(disk.Entry(wall.Start, wall.End))) return true;
                    }
                }
            }
            return false;
        }

        static bool Contacts(ref TerrainHeightField field, in Geometry g, float2 p, float2 axis,
            out float center, out float pitch, out float roll)
        {
            center = pitch = roll = 0;
            if (!(g.Reach > 0 && g.HalfTrack > 0)) return false;
            float2 right = new float2(axis.y, -axis.x);
            float2 side = right * g.HalfTrack, front = axis * g.Reach;
            if (!field.TryHeight(p - front - side, out float rl) ||
                !field.TryHeight(p - front + side, out float rr) ||
                !field.TryHeight(p + front - side, out float fl) ||
                !field.TryHeight(p + front + side, out float fr)) return false;

            center = (rl + rr + fl + fr) * .25f;
            pitch = (fl + fr - (rl + rr)) * .25f / g.Reach;
            roll = (rr + fr - (rl + fl)) * .25f / g.HalfTrack;
            return true;
        }

        static bool Sample(ref TerrainHeightField field, in Geometry g, float2 p, float2 axis,
            out MovementSupport support, out float2 slope)
        {
            support = default;
            slope = default;
            if (!Contacts(ref field, g, p, axis, out float center, out float pitch, out float roll)) return false;
            float2 right = new float2(axis.y, -axis.x);
            float2 side = right * g.HalfTrack;
            slope = pitch * axis + roll * right;
            float2 range = 0;
            for (int rail = -1; rail <= 1; rail++)
            {
                float length = rail == 0 ? g.Nose : g.Reach;
                if (!Profile(ref field, p + side * rail, axis, length, center + rail * roll * g.HalfTrack,
                    pitch, ref range)) return false;
            }
            // 凸起按车底净空抬升，凹折按同一纵向通过角限制。对称折坡的临界夹角
            // 为 2 * atan((Clearance + Travel) / Reach)，单一斜面不消耗余量。
            support.Height = center + math.clamp(range.y - g.Clearance, 0, g.Travel);
            support.Normal = math.normalize(new float3(-slope.x, 1, -slope.y));
            support.ClearanceRemaining = g.Clearance + g.Travel - math.cmax(math.abs(range));
            return true;
        }

        // 三角面内地面与底盘的高差是线性的，极值只能出现在端点或三角边上。
        // 棋盘对角线所在直线为 x+z 或 x-z 等于偶数。
        static bool Profile(ref TerrainHeightField field, float2 p, float2 axis, float length,
            float height, float pitch, ref float2 range)
        {
            if (!field.TryHeight(p - axis * length, out float a) ||
                !field.TryHeight(p + axis * length, out float b)) return false;
            Include(a - (height - pitch * length), ref range);
            Include(b - (height + pitch * length), ref range);
            float4 origin = new float4(p, (p.x + p.y) * .5f, (p.x - p.y) * .5f);
            float4 delta = new float4(axis, (axis.x + axis.y) * .5f, (axis.x - axis.y) * .5f);
            for (int i = 0; i < 4; i++)
            {
                float extent = math.abs(delta[i]) * length;
                if (extent == 0) continue;
                for (int k = (int)math.floor(origin[i] - extent) + 1; k < origin[i] + extent; k++)
                {
                    float t = (k - origin[i]) / delta[i];
                    if (!field.TryHeight(p + axis * t, out float y)) return false;
                    Include(y - (height + pitch * t), ref range);
                }
            }
            return true;
        }

        static void Include(float value, ref float2 range) =>
            range = new float2(math.min(value, range.x), math.max(value, range.y));

        internal static void Sweep(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose start,
            float2 end, float heading, float angle, ref UnitSite site, bool estimateTime, out float timeRatio)
        {
            timeRatio = 1;
            var g = new Geometry(def);
            ref var field = ref map.HeightField;
            if (Flat(ref field, start.Position, end, g.Nose, out float y))
            {
                SetHeight(ref map, def, y, ref site);
                return;
            }

            // 平移与转动共用一个步长上限，车头每步至多移动四分之一米。
            float distance = math.distance(start.Position, end) + math.abs(angle) * g.Nose;
            float spacing = math.clamp(g.Reach * .25f, .05f, .25f);
            int count = (int)math.ceil(distance / spacing);
            // 小底盘转身也要检查弧内侧倾，半周时显式经过横坡姿态。
            if (angle != 0)
            {
                count = math.max(count, (int)math.ceil(math.abs(angle) / math.radians(4f)));
                count += count & 1;
            }
            float2 travel = math.normalizesafe(end - start.Position);
            bool moving = math.any(travel != 0);
            float4 limits = Limits(def.Identity.UnitId);
            float duration = 0;
            for (int i = 0; i <= count; i++)
            {
                float t = i == count ? 1 : (float)i / count;
                float2 p = i == count ? end : math.lerp(start.Position, end, t);
                float2 axis = MovementFootprint.Axis(i == count ? heading : start.HeadingRadians + angle * t);
                if (!Sample(ref field, g, p, axis, out var support, out float2 slope) || !support.Allowed)
                {
                    site.Block(PlacementBlock.GroundClearance, p);
                    return;
                }
                // 行驶上下坡按位移判定（包括倒车），侧倾始终相对车身。
                float grade = math.dot(slope, moving ? travel : axis);
                float roll = math.dot(slope, new float2(axis.y, -axis.x));
                if (grade > limits.x + .0001f || grade < -limits.y - .0001f ||
                    math.abs(roll) > limits.z + .0001f)
                {
                    site.Block(PlacementBlock.GroundClearance, p);
                    return;
                }
                // 等距梯形积分，复用支撑采样，不为流场重复扫掠。
                if (estimateTime) duration += (i == 0 || i == count ? .5f : 1f) / SpeedFactor(grade, limits);
                if (i == count) SetHeight(ref map, def, support.Height, ref site);
            }
            if (estimateTime && count > 0) timeRatio = duration / count;
        }

        static void SetHeight(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float height, ref UnitSite site)
        {
            map.HeightField.TryHeight(site.Center.xz, out site.TerrainY);
            site.Center.y = height + def.Space.HalfHeight;
            if (def.Identity.WalksOnSeabed)
                site.Space.Band = site.TopY <= map.WaterY ? HeightBand.Shallow : HeightBand.Ground;
        }

        // 仅在整段包围盒内所有宏格严格同高时省去剖面。外边界与壁面已由足迹筛过。
        static bool Flat(ref TerrainHeightField field, float2 a, float2 b, float radius, out float height)
        {
            int2 size = field.Size / TerrainHeightField.Side;
            int2 lo = math.max(0, (int2)math.ceil((math.min(a, b) - radius) / TerrainHeightField.Side) - 1);
            int2 hi = math.min(size - 1, (int2)math.floor((math.max(a, b) + radius) / TerrainHeightField.Side));
            height = field.Macros[lo.y * size.x + lo.x].MinY;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = field.Macros[z * size.x + x];
                if (cell.MinY != height || cell.MaxY != height) return false;
            }
            return true;
        }
    }
}
