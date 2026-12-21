using System;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    [Serializable]
    internal sealed class CanalLoadReport
    {
        public bool Qualified;
        public int InitialMobile, InitialCombatMobile, Samples, MinMobile, MaxMobile, DistinctMoved;
        public double MeanMobile, MeanCombatMobile, MeanMoved;
        public int Lost, TotalLost, PeakWreckage, FinalWreckage, Orders, Events, NewOrders, NewEvents;
        public int[] ShootersBySeat = new int[8];
        public CanalTeamLoad Alpha = new(), Bravo = new();
    }

    [Serializable]
    internal sealed class CanalTeamLoad
    {
        public int DistinctShooters, Shots, Hits, MaxSilentTicks, MaxNoDamageTicks;
        public double Damage, ShieldDamage;
        public bool Sustained;
        int lastShot, lastDamage;

        internal void Record(int sample, ProjectileEvidence e)
        {
            if (e.Kind == ProjectileEvent.Launch)
            {
                Shots++;
                lastShot = sample;
            }
            else if (e.Kind == ProjectileEvent.Intercepted)
                ShieldDamage += e.Damage;
            else if (e.Kind == ProjectileEvent.Hit && e.Damage > 0)
            {
                Hits++;
                Damage += e.Damage;
                lastDamage = sample;
            }
        }

        internal void EndTick(int sample)
        {
            // 取样序号从 1 开始，开头和末尾的空档也在内。连续空 150 刻就有一整段五秒不合格。
            const int window = 5 * MatchState.TickRate;
            MaxSilentTicks = math.max(MaxSilentTicks, sample - lastShot);
            MaxNoDamageTicks = math.max(MaxNoDamageTicks, sample - lastDamage);
            Sustained = sample >= window && MaxSilentTicks < window && MaxNoDamageTicks < window;
        }
    }

    // 只读取逐刻结算结果。前 600 刻不计入负载，第 600 刻的位置是第一步移动的起点。
    internal sealed class CanalLoad : IDisposable
    {
        const int Warmup = 600, Duration = 600;
        readonly EntityManager manager;
        readonly Entity match;
        readonly EntityQuery bodies, wrecks;
        readonly CanalLoadReport report = new();
        readonly CanalTeamLoad[] teams = new CanalTeamLoad[8];
        readonly bool[] fighters;
        uint nextTick, lastId;
        int mobileTotal, combatTotal, movedTotal, initialLosses, initialOrders, initialEvents;

        struct Actor
        {
            public float2 Position;
            public bool Seen, Fighter, Moved, Fired;
        }

        Actor[] actors = Array.Empty<Actor>();

        internal CanalLoad(EntityManager manager, Entity match)
        {
            this.manager = manager;
            this.match = match;
            foreach (var seat in manager.GetBuffer<SeatState>(match, true))
                teams[seat.SeatIndex] = seat.TeamIndex == 0 ? report.Alpha : report.Bravo;
            // 机动总数沿用 ClashMetricsSampler。另按多人战报 Born 的 mobile 分类认定作战单位和射手。
            using var catalogs = manager.CreateEntityQuery(ComponentType.ReadOnly<UnitCatalogSingleton>());
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            fighters = new bool[catalog.Value.Count];
            for (int i = 0; i < fighters.Length; i++)
            {
                var def = catalog.Value.GetByIndex(i);
                fighters[i] = !def.Identity.IsStructure && !def.Identity.IsCommandCore &&
                    (def.Weapon.Mode != WeaponMode.None || def.Identity.Role == TacticalRole.ReconSensor);
            }
            bodies = manager.CreateEntityQuery(ComponentType.ReadOnly<SimId>(), ComponentType.ReadOnly<UnitPose>(),
                ComponentType.ReadOnly<UnitIdentity>());
            wrecks = manager.CreateEntityQuery(ComponentType.ReadOnly<Wreckage>());
        }

        internal void Sample(MatchState state)
        {
            if (state.Tick != nextTick || state.Tick > Warmup + Duration)
                throw new InvalidOperationException($"交火运河需要从第零刻连续取样。应为第 {nextTick} 刻，实际为第 {state.Tick} 刻。");
            nextTick++;
            if (state.Tick > 0 && state.Tick < Warmup && state.NextSimId == lastId) return;
            lastId = state.NextSimId;
            int mobile = CountMobiles(state, out int combat, out int moved);
            if (state.Tick == 0)
            {
                report.InitialMobile = mobile;
                report.InitialCombatMobile = combat;
            }
            if (state.Tick < Warmup) return;

            // 席位账目包含本席出局时一并损失的部队。订单和事件分别保留累计量与计量段新增量。
            report.TotalLost = 0;
            foreach (var seat in manager.GetBuffer<SeatLedger>(match, true)) report.TotalLost += seat.Lost;
            report.Orders = manager.GetBuffer<WorkOrder>(match, true).Length;
            report.Events = manager.GetBuffer<AiDoctrineEvent>(match, true).Length;
            if (state.Tick == Warmup)
            {
                initialLosses = report.TotalLost;
                initialOrders = report.Orders;
                initialEvents = report.Events;
                return;
            }
            report.Lost = report.TotalLost - initialLosses;
            report.NewOrders = report.Orders - initialOrders;
            report.NewEvents = report.Events - initialEvents;
            report.FinalWreckage = wrecks.CalculateEntityCount();
            report.PeakWreckage = math.max(report.PeakWreckage, report.FinalWreckage);

            report.Samples++;
            mobileTotal += mobile;
            combatTotal += combat;
            movedTotal += moved;
            report.MinMobile = report.Samples == 1 ? mobile : math.min(report.MinMobile, mobile);
            report.MaxMobile = math.max(report.MaxMobile, mobile);
            foreach (var e in manager.GetBuffer<ProjectileEvidence>(match, true))
            {
                if (e.Tick != state.Tick)
                    throw new InvalidOperationException($"第 {state.Tick} 刻仍有第 {e.Tick} 刻的弹体事件。");
                ref var actor = ref actors[e.Source];
                if (!actor.Fighter) continue;
                var team = teams[e.Seat];
                team.Record(report.Samples, e);
                if (e.Kind == ProjectileEvent.Launch && !actor.Fired)
                {
                    actor.Fired = true;
                    team.DistinctShooters++;
                    report.ShootersBySeat[e.Seat]++;
                }
            }
            report.Alpha.EndTick(report.Samples);
            report.Bravo.EndTick(report.Samples);
        }

        int CountMobiles(MatchState state, out int combat, out int moved)
        {
            if (state.NextSimId >= actors.Length)
                Array.Resize(ref actors, checked((int)state.NextSimId + 128));
            combat = moved = 0;
            int mobile = 0;
            bodies.CompleteDependency();
            manager.CompleteDependencyBeforeRO<Health>();
            var ids = manager.GetComponentTypeHandle<SimId>(true);
            var poses = manager.GetComponentTypeHandle<UnitPose>(true);
            var types = manager.GetComponentTypeHandle<UnitIdentity>(true);
            var health = manager.GetComponentTypeHandle<Health>(true);
            using var chunks = bodies.ToArchetypeChunkArray(Allocator.Temp);
            foreach (var chunk in chunks)
            {
                var id = chunk.GetNativeArray(ref ids).AsReadOnlySpan();
                var pose = chunk.GetNativeArray(ref poses).AsReadOnlySpan();
                var type = chunk.GetNativeArray(ref types).AsReadOnlySpan();
                var healthData = chunk.GetNativeArray(ref health);
                var hp = healthData.Length == 0 ? default : healthData.AsReadOnlySpan();
                for (int i = 0; i < id.Length; i++)
                {
                    if (type[i].IsStructure) continue;
                    ref var actor = ref actors[id[i].Value];
                    // 保留阵亡射手的身份。它发射的弹体可能在变成残骸后才抵达。
                    actor.Fighter = fighters[type[i].CatalogIndex];
                    if (hp.Length == 0 || hp[i].Current <= 0) continue;
                    mobile++;
                    if (actor.Fighter) combat++;
                    if (state.Tick > Warmup && actor.Seen && math.any(actor.Position != pose[i].Position))
                    {
                        moved++;
                        if (!actor.Moved) report.DistinctMoved++;
                        actor.Moved = true;
                    }
                    actor.Seen = true;
                    actor.Position = pose[i].Position;
                }
            }
            return mobile;
        }

        internal CanalLoadReport Finish()
        {
            if (report.Samples > 0)
            {
                report.MeanMobile = (double)mobileTotal / report.Samples;
                report.MeanCombatMobile = (double)combatTotal / report.Samples;
                report.MeanMoved = (double)movedTotal / report.Samples;
            }
            report.Qualified = report.Samples == Duration && report.MeanMobile >= 2000 &&
                report.Alpha.DistinctShooters >= 50 && report.Bravo.DistinctShooters >= 50 &&
                report.Alpha.Sustained && report.Bravo.Sustained;
            return report;
        }

        public void Dispose()
        {
            bodies.Dispose();
            wrecks.Dispose();
        }
    }
}
