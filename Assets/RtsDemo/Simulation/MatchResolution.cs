using System;
using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal struct Impact : IComparable<Impact>
    {
        public float Time, Damage;
        public uint Shot;
        public int Victim, ShotSlot;
        public float3 Point;
        public ProjectileImpact Collision;
        // 沿用原本溅射标记的一字节，避免增加无头飞行流每条记录的尺寸。
        readonly byte flags;
        public bool Splash => (flags & 1) != 0;
        public bool Water => (flags & 2) != 0;
        public bool Shield => Collision == ProjectileImpact.Shield;
        public byte SourceSeat, SourceTeam;
        public float DistanceSq;
        public uint Tie;
        public Impact(float time, Projectile shot, int victim, int shotSlot, float3 point,
            ProjectileImpact collision, bool splash = false, float distanceSq = 0, uint tie = 0, bool water = false)
        {
            Time = time;
            Damage = shot.Damage;
            Shot = shot.ShotId;
            Victim = victim;
            ShotSlot = shotSlot;
            Point = point;
            Collision = collision;
            flags = (byte)((splash ? 1 : 0) | (water ? 2 : 0));
            DistanceSq = distanceSq;
            Tie = tie;
            SourceSeat = shot.SourceId == 0 ? byte.MaxValue : shot.SourceSeat;
            SourceTeam = shot.Team;
        }
        public int CompareTo(Impact other)
        {
            int order = Time.CompareTo(other.Time);
            if (order != 0) return order;
            order = Shot.CompareTo(other.Shot);
            if (order != 0) return order;
            order = other.Shield.CompareTo(Shield);
            if (order != 0) return order;
            order = DistanceSq.CompareTo(other.DistanceSq);
            if (order != 0) return order;
            order = Tie.CompareTo(other.Tie);
            return order != 0 ? order : Victim.CompareTo(other.Victim);
        }
    }

    internal static class MatchResolution
    {
        // 只裁剪本次攻击可触及的高度。受击索引始终指向同一具躯体。
        internal static bool ReachableBody(in Body body, bool continuous, float waterY, bool waterborne,
            CombatDomainMask domains, out float bottom, out float top)
        {
            bottom = body.BottomY;
            top = body.TopY;
            var domain = body.Def.Identity.Domain;
            if (continuous && body.Def.Identity.UnitId == AtlasColossusFactory.UnitId &&
                !TryColossusDomain(waterY, waterborne, ref bottom, ref top, out domain)) return false;
            return domains == 0 || ((int)domains & (1 << (int)domain)) != 0;
        }

        internal static bool TryColossusDomain(float waterY, bool waterborne,
            ref float bottom, ref float top, out CombatDomain domain)
        {
            domain = waterborne ? CombatDomain.Submerged : CombatDomain.Land;
            if (waterborne) top = math.min(top, waterY);
            else bottom = math.max(bottom, waterY);
            return bottom < top;
        }

        public static void Apply(NativeList<Body> bodies,NativeList<Impact> impacts,
            DynamicBuffer<SeatState> seats, DynamicBuffer<SeatEconomy> economies,
            ComponentLookup<EnergyShield> shields, NativeList<byte> shotResults, bool hasEconomy,
            DynamicBuffer<SeatLedger> ledger, ref MatchState match,
            DynamicBuffer<Projectile> shots, DynamicBuffer<ProjectileEvidence> trace, DynamicBuffer<ProjectileEnd> ends, CombatCapture capture)
        {
            ResolveDeaths(bodies, seats, ledger, ref match);
            impacts.AsArray().Sort();
            int processed = 0;
            for (; processed < impacts.Length && !match.Finished; processed++)
            {
                var impact = impacts[processed];
                if (shotResults[impact.ShotSlot] == 2) continue;
                // 只有判定护盾是否真的截获之后，才知道本发炮弹是否飞到了这个终点。
                if (impact.Victim < 0)
                {
                    capture.End(impact);
                    ProjectileEnd.Record(ends, match.Tick, shots[impact.ShotSlot], impact);
                    continue;
                }
                var b = bodies[impact.Victim];
                if (!impact.Shield) capture.End(impact, b);
                if (b.Hp <= 0)
                {
                    // 同刻已被先到的炮弹击毁，仍挡住了本发弹体。溅射没有第二个落点。
                    if (ends.IsCreated && impact.Collision == ProjectileImpact.Body && !impact.Splash)
                        ProjectileEnd.Record(ends, match.Tick, shots[impact.ShotSlot], impact, b);
                    continue;
                }
                var source = new UnitSeatTeam { SeatIndex = impact.SourceSeat, TeamIndex = impact.SourceTeam };
                if (impact.Shield)
                {
                    var shield = shields[b.Entity];
                    if (shield.Current <= 0 || impact.Time >= shield.PoweredSeconds) continue;
                    Absorb(b,impact.Damage,match.Tick,shields,economies,hasEconomy,source,ledger);
                    if (trace.IsCreated)
                        ProjectileEvidence.Record(trace, ProjectileEvent.Intercepted, match.Tick,
                            shots[impact.ShotSlot], b, shield.Current - shields[b.Entity].Current, impact);
                    capture.End(impact, b);
                    shotResults[impact.ShotSlot] = 2;
                    continue;
                }
                float previous = b.Hp;
                Damage(ref b, impact.Damage, source, ledger);
                if (trace.IsCreated)
                    ProjectileEvidence.Record(trace, ProjectileEvent.Hit, match.Tick,
                        shots[impact.ShotSlot], b, previous - math.max(0, b.Hp), impact);
                bodies[impact.Victim] = b;
                if (b.Hp <= 0 && (b.Def.Combat.DetonationDamage > 0 || b.Def.Identity.IsCommandCore))
                    ResolveDeaths(bodies, seats, ledger, ref match);
            }
            if (match.Finished && !ends.IsCreated && capture.Samples.IsCreated)
                capture.TrimAfterFinish(processed > 0, processed > 0 ? impacts[processed - 1] : default);
        }

        internal static void Absorb(Body body, float damage, uint tick, ComponentLookup<EnergyShield> shields,
            DynamicBuffer<SeatEconomy> economies, bool hasEconomy, UnitSeatTeam source, DynamicBuffer<SeatLedger> ledger)
        {
            var shield = shields[body.Entity];
            float absorbed = Unity.Mathematics.math.min(shield.Current, damage);
            shield.Current -= absorbed;
            if (shield.Current <= 0)
            {
                shield.CooldownEndTick = tick + Unity.Mathematics.math.max(1u, shield.CooldownTicks);
                shield.PoweredSeconds = 0;
                if (shield.Mode != ShieldMode.EnergyStalled) shield.Mode = ShieldMode.Collapsed;
            }
            shields[body.Entity] = shield;
            if (source.TeamIndex != body.Owner.TeamIndex)
                SeatLedger.RecordDamage(ledger, source.SeatIndex, absorbed, SeenBy(body, source));
            for (int seat = 0; hasEconomy && seat < economies.Length; seat++)
            {
                var economy = economies[seat];
                if (economy.SeatIndex != body.Owner.SeatIndex) continue;
                economy.ShieldDamageIntercepted += absorbed;
                economies[seat] = economy;
                break;
            }
        }

        static bool SeenBy(in Body victim, UnitSeatTeam source) =>
            (victim.Intel.ForTeam(source.TeamIndex).Mask & IntelMask.Optical) != 0;

        internal static void Damage(ref Body body, float damage, UnitSeatTeam source, DynamicBuffer<SeatLedger> ledger)
        {
            float previousHp = body.Hp;
            if (body.IsMother)
                MotherMassRules.SetMass(ref body, body.Hp - damage);
            else
                body.Hp -= damage;
            if (previousHp <= 0 || source.TeamIndex == body.Owner.TeamIndex) return;
            bool confirmed = SeenBy(body, source);
            SeatLedger.RecordDamage(ledger, source.SeatIndex, math.min(previousHp, damage), confirmed);
            if (body.Hp <= 0)
            {
                body.FatalSourceSeat = source.SeatIndex;
                SeatLedger.RecordKill(ledger, source.SeatIndex, body.Def, confirmed);
            }
        }

        internal static void ResolveDeaths(NativeList<Body> bodies, DynamicBuffer<SeatState> seats,
            DynamicBuffer<SeatLedger> ledger, ref MatchState match)
        {
            for (int i = 0; i < bodies.Length && !match.Finished; i++)
            {
                var origin = bodies[i];
                if (origin.Hp > 0 || origin.Detonated || origin.ClearedByElimination) continue;
                var combat = origin.Def.Combat;
                bool core = origin.Def.Identity.IsCommandCore;
                bool explodes = combat.DetonationDamage > 0 && combat.DetonationRadius > 0 &&
                    !(core && origin.Def.Identity.Faction == Faction.Atlas);
                if (!explodes && !core) continue;
                origin.Detonated = true;
                bodies[i] = origin;
                if (core) CoreLost(bodies, i, seats, ref match);
                if (explodes && !match.Finished)
                {
                    for (int j = 0; j < bodies.Length; j++)
                    {
                        var other = bodies[j];
                        if (other.Hp <= 0 || math.distance(origin.Center, other.Center) > combat.DetonationRadius)
                            continue;
                        Damage(ref other, combat.DetonationDamage, origin.Owner, ledger);
                        bodies[j] = other;
                        if (other.Hp <= 0 && other.Def.Identity.IsCommandCore)
                        {
                            CoreLost(bodies, j, seats, ref match);
                            if (match.Finished) return;
                        }
                    }
                }
                // Cascades can kill bodies earlier in the SimId-sorted list.
                i = -1;
            }
        }

        private static void CoreLost(NativeList<Body> bodies, int index, DynamicBuffer<SeatState> seats,
            ref MatchState match)
        {
            var core = bodies[index];
            if (core.CoreLossResolved) return;
            core.CoreLossResolved = true;
            bodies[index] = core;
            if (core.IsMother)
            {
                for (int j = 0; j < bodies.Length; j++)
                {
                    var cyst = bodies[j];
                    if (cyst.Hp <= 0 || !cyst.Def.Identity.IsSiphonCyst ||
                        cyst.Cyst.ParentMotherId != core.Id) continue;
                    cyst.Hp = 0;
                    bodies[j] = cyst;
                }
            }
            var owner = core.Owner;
            int slot = 0;
            while (slot < seats.Length && seats[slot].SeatIndex != owner.SeatIndex) slot++;
            if (slot == seats.Length || seats[slot].LiveCores == 0) return;
            ref var seat = ref seats.ElementAt(slot);
            if (--seat.LiveCores > 0) return;
            seat.EliminationTick = match.Tick;
            seat.LastCoreId = core.Id;
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (b.Owner.SeatIndex != owner.SeatIndex) continue;
                if (b.Hp > 0) b.ClearedByElimination = true;
                b.Hp = 0;
                bodies[i] = b;
            }
            for (int i = 0; i < seats.Length; i++)
                if (seats[i].TeamIndex == owner.TeamIndex && seats[i].LiveCores > 0) return;
            match.Finished = true;
            match.WinningTeam = 1 - owner.TeamIndex;
        }

        internal static void CancelAtlasWork(in Body dead, DynamicBuffer<SeatState> seats, DynamicBuffer<WorkOrder> work)
        {
            // 出局后不会再轮到这个席位结算经济。最后一座核心连同该席其他未完订单一起处理。
            bool eliminated = false;
            if (dead.Def.Identity.IsCommandCore)
                foreach (var seat in seats)
                    if (seat.SeatIndex == dead.Owner.SeatIndex && seat.LiveCores == 0) eliminated = true;

            for (int i = 0; i < work.Length; i++)
            {
                ref var order = ref work.ElementAt(i);
                if (order.SeatIndex != dead.Owner.SeatIndex || order.Status > WorkStatus.Paused) continue;
                bool site = dead.Building.IsSite && dead.Building.SiteOrderId == order.Id;
                bool line = order.ProducerId == dead.Id && order.IsAtlasLineWork;
                if (eliminated || site || line) order.Status = WorkStatus.Canceled;
            }
        }

        public static void Convert(ref EntityCommandBuffer commands,Body b,DynamicBuffer<SeatLedger> ledger)
        {
            SeatLedger.RecordLoss(ledger, b.Owner.SeatIndex, b.Def);
            commands.AddComponent(b.Entity,new Wreckage { MassValue = b.Def.Combat.MassCost*b.Def.WreckageFraction });
            commands.RemoveComponent<TeamIntel>(b.Entity);
            commands.RemoveComponent<Health>(b.Entity);
            if (b.IsMother) commands.RemoveComponent<MotherMassState>(b.Entity);
            if (b.Def.Identity.IsSiphonCyst) commands.RemoveComponent<SiphonCystState>(b.Entity);
            if (b.Def.Identity.NodeKind != LatticeNodeKind.None)
                commands.RemoveComponent<LatticeConnection>(b.Entity);
            if (b.Def.Identity.NodeKind == LatticeNodeKind.WarGate)
                commands.RemoveComponent<WarGateState>(b.Entity);
            commands.RemoveComponent<WeaponState>(b.Entity);
            commands.RemoveComponent<LandOrder>(b.Entity);
            commands.RemoveComponent<UnitTurretYaw>(b.Entity);
        }
    }
}
