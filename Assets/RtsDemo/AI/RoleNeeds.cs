using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // Requests are per seat. Fielded strength is fixed for this observation, but the
    // next producer sees orders placed by earlier producers in the same decision.
    internal sealed class RoleNeeds
    {
        readonly int[] required = new int[TacticalRoleRules.DirectCombatCount];
        readonly int[] fielded, pending;
        int confirmed;

        internal RoleNeeds(StrategicObservation observation)
        {
            fielded = observation.RoleCounts;
            pending = observation.Budget.PendingRoles;
        }

        internal void Request(TacticalRole role)
        {
            if (role.IsDirectCombat()) required[(int)role]++;
        }

        // An idle line can respond immediately. Interrupting paid work requires the
        // same shortfall on consecutive observations, at most half a second apart.
        internal void Observe(uint tick, ref (uint tick, int roles) previous)
        {
            int roles = 0;
            for (int i = 0; i < required.Length; i++)
                if (Missing((TacticalRole)i) > 0) roles |= 1 << i;
            if (tick > previous.tick && tick - previous.tick <= MatchState.TickRate / 2)
                confirmed = roles & previous.roles;
            previous = (tick, roles);
        }

        internal bool Confirmed(TacticalRole role) =>
            role.IsDirectCombat() && (confirmed & (1 << (int)role)) != 0 && Missing(role) > 0;

        internal int Missing(TacticalRole role)
        {
            if (!role.IsDirectCombat()) return 0;
            int i = (int)role;
            return math.max(0, required[i] - fielded[i] - pending[i]);
        }

        internal bool Any
        {
            get
            {
                for (int i = 0; i < required.Length; i++)
                    if (Missing((TacticalRole)i) > 0) return true;
                return false;
            }
        }

        internal int Priority(TacticalRole role, int weight)
        {
            if (!role.IsDirectCombat()) return 0;
            // A specialist already covering its threat should never win merely because
            // a large general-purpose force has driven all other scores below zero.
            const int scale = 1024, maxRoutine = 8;
            int missing = Missing(role);
            if (missing > 0) return maxRoutine * scale + missing;
            if (weight == 0) return 0;
            int i = (int)role;
            int covered = fielded[i] + pending[i];
            return math.max(1, math.min(maxRoutine, weight) * scale / (1 + covered));
        }
    }
}
