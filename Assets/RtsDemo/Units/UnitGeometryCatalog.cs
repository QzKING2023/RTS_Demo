using RtsDemo.Core;
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public enum DestructionKind : byte { Unspecified, Brief, Staged }

    // 单位为米。浮渡底盘按水线以上的台阶与各向坡度判定，不套用四点悬挂。
    public readonly struct LandSupport
    {
        public readonly float Clearance, Travel;
        // 上坡、下坡、横坡的坡度上限，最大上坡坡度时的速度比例。
        public readonly float4 Limits;

        LandSupport(float clearance, float travel, float4 limits)
        {
            Clearance = clearance;
            Travel = travel;
            Limits = limits;
        }

        public static LandSupport Tracked(float clearance, float travel) =>
            new(clearance, travel, new float4(.55f, .70f, .32f, .35f));
        public static LandSupport Floating => new(.375f, 0, new float4(.60f, .60f, .60f, 1));
        public static LandSupport Walker => new(.32f * 1.45f, .16f * 1.45f, new float4(.65f, .80f, .40f, .45f));
        public static LandSupport Colossus => new(1.15f, .45f, new float4(.60f, .75f, .44f, .30f));
    }

    // 水平距离仍从逻辑中心计算。结构点按中心、上部、下部排列，高度从底面起算。
    public readonly struct UnitGeometry
    {
        public readonly float Radius, HalfLength, ObservationY;
        public readonly LandSupport Support;
        public readonly float3 TargetHeights;
        public readonly int MountCount;
        public readonly DestructionKind Destruction;

        public UnitGeometry(float radius, float halfLength, LandSupport support, float observationY,
            float3 targetHeights, int mountCount, DestructionKind destruction)
        {
            Radius = radius;
            HalfLength = halfLength;
            Support = support;
            ObservationY = observationY;
            TargetHeights = targetHeights;
            MountCount = mountCount;
            Destruction = destruction;
        }

        // 保留已校准的履带外缘、六个炮位和部分出水时的上下受击点。
        internal static UnitGeometry Colossus => new(4, 6.9f, LandSupport.Colossus, ColossusMounts.Observation.y,
            new float3(ColossusMounts.HullTarget.y, .9f * ColossusMounts.BodyHeight, .1f * ColossusMounts.BodyHeight),
            ColossusMounts.Count, DestructionKind.Staged);
    }

    // 只读的版本化目录，按批次在独立文件中生成。未登记的型号继续走各自原有规则。
    public static partial class UnitGeometryCatalog
    {
        public const int Version = 1;

        // 建筑使用正方形子格，静态地基吸收高差。浮台偏移与模型装配共用。
        public const float FoundationRise = 1f, FoundationGrade = .60f;
        public const float FloatOffset = .2965f - .087f;

        static UnitGeometry Structure(float radius, float low, float high, float height, float shift, int slots)
        {
            low = math.max(0, low + shift);
            high = math.min(height, high + shift);
            return new UnitGeometry(radius, radius, default, high,
                new float3((low + high) * .5f, high, low), slots, DestructionKind.Brief);
        }

        // 离地飞行的核心与母厂沿用飞行受击体。工地和起降期间沿用玩法层已清空的武器状态。
        public static bool TryGet(in UnitDefinitionBlob unit, out UnitGeometry geometry)
        {
            ushort id = unit.Identity.UnitId;
            if (!unit.Identity.IsStructure) return TryGet(id, out geometry);
            int side = BuildingSide(id);
            if (side == 0) return TryGet(id, out geometry);
            geometry = default;
            if (unit.Identity.Domain == CombatDomain.Air) return false;
            geometry = Building(id, (int)unit.Identity.Tier, unit.Identity.Domain == CombatDomain.SeaSurface,
                side * (2f / 3f));
            int slots = unit.Weapon.Mode == WeaponMode.None ? 0 : id == 175 ? 2 : geometry.MountCount;
            if (slots != geometry.MountCount)
                geometry = new UnitGeometry(geometry.Radius, geometry.HalfLength, default, geometry.ObservationY,
                    geometry.TargetHeights, slots, geometry.Destruction);
            return true;
        }

        public static bool TryGet(ushort id, out UnitGeometry geometry)
        {
            if (TryLand(id, out geometry)) return true;
            geometry = Sea(id);
            if (geometry.Destruction == DestructionKind.Unspecified) geometry = Air(id);
            if (geometry.Destruction == DestructionKind.Unspecified)
                geometry = Building(id, 1, false, BuildingSide(id) * (2f / 3f));
            return geometry.Destruction != DestructionKind.Unspecified;
        }

        public static bool TryLand(ushort id, out UnitGeometry geometry)
        {
            geometry = Land(id);
            return geometry.Destruction != DestructionKind.Unspecified;
        }

        public static bool TryMount(ushort id, int index, bool missile, out UnitMountProfile mount)
        {
            mount = default;
            if (!TryGet(id, out var geometry) || (uint)index >= (uint)geometry.MountCount) return false;
            mount = BuildingSide(id) != 0 ? BuildingMount(id) :
                SeaMountCount(id, index) > 0 ? SeaMount(id, index, 0) :
                AirOutletCount(id) > 0 ? AirOutlet(id, 0) :
                id == 122 ? ColossusMounts.Get(index) : LandMount(id, missile);
            return true;
        }

        public static bool TryBuildingMount(in UnitDefinitionBlob unit, int index, out UnitMountProfile mount)
        {
            mount = default;
            ushort id = unit.Identity.UnitId;
            if (!unit.Identity.IsStructure || unit.Weapon.Mode == WeaponMode.None || BuildingSide(id) == 0 ||
                !TryGet(unit, out var geometry) || (uint)index >= (uint)geometry.MountCount) return false;
            mount = id == 175 ? FortressMount(index) : BuildingMount(id);
            return true;
        }
    }
}
