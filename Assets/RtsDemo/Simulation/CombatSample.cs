using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // 仅观战端按需挂载。全知原始数据只保留一刻，表现消费者只读过滤后的 CombatEvent。
    [InternalBufferCapacity(0)]
    public struct CombatSample : IBufferElementData
    {
        public uint Tick;
        public Projectile Round;
        public bool Beam, Water, Site;
        public HeightBand Band;
        public ProjectileImpact Collision;
        public float Time;
        public float3 Point;
        public uint Unit;
        public Entity Subject;
        public UnitSeatTeam Owner;
        public TeamIntel Intel;
        public UnitIdentity Identity;
        public UnitPose Pose;
        public UnitTurretYaw Turret;
        public readonly bool Death => Collision == ProjectileImpact.None && Unit != 0;

        internal void SetUnit(in Body b)
        {
            Unit = b.Id;
            Subject = b.Entity;
            Owner = b.Owner;
            Intel = b.Intel;
            Identity = b.Def.Identity;
            Band = b.Def.Space.Band;
            Site = b.Building.IsSite;
            Pose = b.Pose;
            Turret = b.Yaw;
        }
    }

    internal struct CombatCapture
    {
        public DynamicBuffer<CombatSample> Samples;
        int firstRound;

        // 光束已在开火时终裁。余下弹体在移除、交换槽位前各占一格，溅射不占格。
        public void BeginFlight(uint tick, DynamicBuffer<Projectile> shots)
        {
            if (!Samples.IsCreated) return;
            firstRound = Samples.Length;
            for (int i = 0; i < shots.Length; i++)
                Samples.Add(new CombatSample { Tick = tick, Round = shots[i] });
        }

        // 无回放时，纯地形终点没有参加伤害排序。终局截断按完全相同的排序键排除未结算部分。
        public void TrimAfterFinish(bool resolvedAny, in Impact last)
        {
            if (!Samples.IsCreated) return;
            for (int i = firstRound; i < Samples.Length; i++)
            {
                ref var row = ref Samples.ElementAt(i);
                if (row.Collision is not (ProjectileImpact.Terrain or ProjectileImpact.Expired or ProjectileImpact.OutOfBounds))
                    continue;
                var end = new Impact(row.Time, row.Round, -1, i - firstRound, row.Point, row.Collision);
                if (!resolvedAny || end.CompareTo(last) > 0)
                    row = new CombatSample { Tick = row.Tick, Round = row.Round };
            }
        }

        public void End(in Impact hit, in Body target = default)
        {
            if (!Samples.IsCreated || hit.Splash) return;
            ref var row = ref Samples.ElementAt(firstRound + hit.ShotSlot);
            row.Collision = hit.Collision;
            row.Point = hit.Point;
            row.Time = hit.Time;
            row.Water = hit.Water;
            if (hit.Victim >= 0) row.SetUnit(target);
        }
    }
}
