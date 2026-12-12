using System;
using System.Collections.Generic;
using System.IO;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    // Cross-version evidence. Only explicit fields with stable meanings belong in this stream.
    internal sealed class SpaceReplay
    {
        readonly TextWriter output;
        readonly Dictionary<uint, (float2 position, float elevation, float hp)> previous = new();
        int eventsRead;

        public SpaceReplay(TextWriter output) => this.output = output;

        public void Capture(EntityManager manager, Entity match)
        {
            var state = manager.GetComponentData<MatchState>(match);
            uint tick = state.Tick;
            using var query = manager.CreateEntityQuery(typeof(SimId), typeof(UnitPose));
            using var units = query.ToEntityArray(Allocator.Temp);
            using var ids = query.ToComponentDataArray<SimId>(Allocator.Temp);
            var ordered = new (uint id, Entity unit)[units.Length];
            for (int i = 0; i < units.Length; i++) ordered[i] = (ids[i].Value, units[i]);
            Array.Sort(ordered, (a, b) => a.id.CompareTo(b.id));
            foreach (var (id, unit) in ordered)
            {
                var pose = manager.GetComponentData<UnitPose>(unit);
                var hp = manager.HasComponent<Health>(unit) ? manager.GetComponentData<Health>(unit).Current : 0;
                bool spawned = !previous.TryGetValue(id, out var last);
                if (spawned)
                {
                    var identity = manager.GetComponentData<UnitIdentity>(unit);
                    var owner = manager.GetComponentData<UnitSeatTeam>(unit);
                    output.WriteLine(Invariant($"{tick},Spawn,{id},{owner.SeatIndex},{identity.UnitId},{identity.Domain}"));
                }
                if (spawned || !last.position.Equals(pose.Position) || last.elevation != pose.Elevation)
                    WritePose(output, tick, id, pose);
                if (spawned || hp != last.hp) output.WriteLine(Invariant($"{tick},Health,{id},{hp:R}"));
                previous[id] = (pose.Position, pose.Elevation, hp);
            }

            var events = manager.GetBuffer<AiDoctrineEvent>(match, true);
            while (eventsRead < events.Length)
            {
                var e = events[eventsRead++];
                output.WriteLine(Invariant($"{tick},Doctrine,{e.Sequence},{e.Tick},{e.SeatIndex},{e.EventKind},{e.ActorSimId},{e.OrderId},{e.UnitId},{e.TargetCell.x},{e.TargetCell.y},{e.Position.x:R},{e.Position.y:R}"));
            }
            foreach (var s in manager.GetBuffer<SeatEconomy>(match, true))
                output.WriteLine(Invariant($"{tick},Economy,{s.SeatIndex},{s.MassStored:R},{s.EnergyStored:R},{s.MassSpent:R},{s.EnergySpent:R}"));
            foreach (var s in manager.GetBuffer<SeatState>(match, true))
                if (tick == 0 || s.EliminationTick == tick)
                    output.WriteLine(Invariant($"{tick},Seat,{s.SeatIndex},{s.TeamIndex},{s.LiveCores}"));
            if (state.Finished) output.WriteLine(Invariant($"{tick},Winner,{state.WinningTeam}"));
        }

        static void WritePose(TextWriter writer, uint tick, uint id, UnitPose pose) =>
            writer.WriteLine(Invariant($"{tick},Movement,{id},{pose.Position.x:R},{pose.Position.y:R},{pose.Elevation:R}"));

        public static string FirstDifference(TextReader expected, TextReader actual)
        {
            while (true)
            {
                string left = expected.ReadLine(), right = actual.ReadLine();
                if (left != right)
                {
                    var a = left?.Split(',');
                    var b = right?.Split(',');
                    var first = b == null || a != null && uint.Parse(a[0]) <= uint.Parse(b[0]) ? a : b;
                    return $"Tick {first[0]} {first[1]} expected [{left}] got [{right}]";
                }
                if (left == null) return null;
            }
        }

        public static void Controlled(TextWriter output, bool redirect = false, float visualScale = 1)
        {
            static MapCell Terrain(int x, int z)
            {
                if (z >= 4)
                    return new MapCell(x == 5 ? ElevationTier.Shallows : ElevationTier.Seabed);
                if (x == 4) return new MapCell(ElevationTier.Plains, RampDirection.PositiveX);
                return new MapCell(x < 4 ? ElevationTier.Plains : ElevationTier.Plateau);
            }

            var seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 101, 104, 105),
                CombatTestWorld.Seat(4, 12, 3, 201, troops: 0)
            };
            using var game = new CombatTestWorld(seats, terrain: Terrain, configure: def =>
            {
                def.Weapon.Mode = WeaponMode.None;
                def.Combat.MoveSpeed = def.UnitId == 201 ? 0 : 12;
            });

            void Move(uint id, int x, int z) => game.Manager.SetComponentData(game.Find(id),
                new LandOrder { HasGoal = true, GoalCell = new int2(x, z) });

            foreach (var unit in game.Units)
                game.Manager.AddComponentData(unit, new UnitVisualState { VisualScale = visualScale });
            for (int tick = 0; tick <= 90; tick++)
            {
                if (tick == 1)
                {
                    Move(1, 7, 3);
                    Move(2, 7, 4);
                    Move(3, 7, 3);
                }
                if (tick == 3 && redirect) Move(1, 1, 3);
                if (tick > 0) game.Step();
                foreach (var unit in game.Units)
                {
                    var id = game.Manager.GetComponentData<SimId>(unit).Value;
                    var pose = game.Manager.GetComponentData<UnitPose>(unit);
                    WritePose(output, game.State.Tick, id, pose);
                    if (id <= 3) output.WriteLine(Invariant($"{game.State.Tick},Passage,{id},{pose.Position.x >= 20}"));
                }
            }
        }
    }
}
