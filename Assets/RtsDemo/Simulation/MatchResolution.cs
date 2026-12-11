using System;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Simulation
{
    internal struct Impact : IComparable<Impact>
    {
        public float Time, Damage;
        public uint Shot;
        public int Victim;
        public Impact(float time,Projectile shot,int victim)
        { Time = time; Damage = shot.Damage; Shot = shot.ShotId; Victim = victim; }
        public int CompareTo(Impact other)
        {
            int order = Time.CompareTo(other.Time);
            if (order != 0) return order;
            order = Shot.CompareTo(other.Shot);
            return order != 0 ? order : Victim.CompareTo(other.Victim);
        }
    }

    internal static class MatchResolution
    {
        public static void Apply(NativeList<Body> bodies,NativeList<Impact> impacts,
            DynamicBuffer<SeatState> seats,ref MatchState match)
        {
            for (int i = 0; i < bodies.Length && !match.Finished; i++)
                if (bodies[i].Hp <= 0 && bodies[i].Def.Identity.IsCommandCore)
                    CoreLost(bodies,bodies[i].Owner,seats,ref match);
            impacts.AsArray().Sort();
            for (int i = 0; i < impacts.Length && !match.Finished; i++)
            {
                var impact = impacts[i];
                var b = bodies[impact.Victim];
                if (b.Hp <= 0) continue;
                b.Hp -= impact.Damage;
                bodies[impact.Victim] = b;
                if (b.Hp <= 0 && b.Def.Identity.IsCommandCore) CoreLost(bodies,b.Owner,seats,ref match);
            }
        }
        private static void CoreLost(NativeList<Body> bodies,UnitSeatTeam owner,DynamicBuffer<SeatState> seats,
            ref MatchState match)
        {
            for (int i = 0; i < seats.Length; i++)
            {
                var seat = seats[i];
                if (seat.SeatIndex != owner.SeatIndex || seat.LiveCores == 0) continue;
                seat.LiveCores--;
                if (seat.LiveCores == 0) seat.EliminationTick = match.Tick;
                seats[i] = seat;
                if (seat.LiveCores > 0) return;
                break;
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (b.Owner.SeatIndex != owner.SeatIndex) continue;
                b.Hp = 0;
                bodies[i] = b;
            }
            for (int i = 0; i < seats.Length; i++)
                if (seats[i].TeamIndex == owner.TeamIndex && seats[i].LiveCores > 0) return;
            match.Finished = true;
            match.WinningTeam = 1-owner.TeamIndex;
        }
        public static void Convert(ref EntityCommandBuffer commands,Body b)
        {
            commands.AddComponent(b.Entity,new Wreckage { MassValue = b.Def.Combat.MassCost*b.Def.WreckageFraction });
            commands.RemoveComponent<Health>(b.Entity);
            commands.RemoveComponent<WeaponState>(b.Entity);
            commands.RemoveComponent<LandOrder>(b.Entity);
            commands.RemoveComponent<UnitTurretYaw>(b.Entity);
        }
    }
}
