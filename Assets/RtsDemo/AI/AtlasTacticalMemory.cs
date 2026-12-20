using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // Owned by the seat's influence map. No previous contact carries an entity,
    // catalog index, health, altitude or battle result across sensor updates.
    internal sealed partial class AtlasTacticalMemory
    {
        internal AtlasTacticalObservation? LastSeen;
        internal int DeferredMineWave;
        readonly List<IntelEcho> previous = new();
        uint previousTick;

        internal void Sample(byte seat, uint tick, List<IntelEcho> signals)
        {
            Front.CheckSight(signals);
            // The velocity in a fresh echo describes the step just completed.
            // Check which old locations are still accounted for, without matching
            // identities. Coincident signals are deliberately indistinguishable.
            IntelEcho? lost = null;
            foreach (var point in previous)
            {
                bool present = false;
                foreach (var echo in signals)
                {
                    var from = echo.Position - echo.Velocity / MatchState.TickRate;
                    if (math.distancesq(point.Position, from) > .000001f) continue;
                    present = true;
                    break;
                }
                if (present) continue;
                if (!lost.HasValue || Key(point).CompareTo(Key(lost.Value)) < 0) lost = point;
            }
            // Only one scout is needed to check a stale point. Take a deterministic
            // location on simultaneous loss and retire it after 15 seconds.
            if (lost is { } last)
                LastSeen = new AtlasTacticalObservation
                {
                    Seat = seat, History = true, ObservedTick = previousTick,
                    Position = last.Position, Mask = last.Mask
                };
            if (LastSeen is { } history)
            {
                history.Tick = tick + 1;
                LastSeen = tick - history.ObservedTick <= 15 * MatchState.TickRate ? history : null;
            }
            previousTick = tick;
            previous.Clear();
            previous.AddRange(signals);

            static (float, float, byte) Key(IntelEcho echo) => (echo.Position.x, echo.Position.y, (byte)echo.Mask);
        }
    }
}
