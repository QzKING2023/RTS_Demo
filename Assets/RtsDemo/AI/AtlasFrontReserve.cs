using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal int ReinforcedWave;
        internal AtlasSupportRoutes ReinforcementRoutes;
    }

    internal static class AtlasFrontReserve
    {
        const int HomeGuard = 4;
        const int Maximum = 8;

        internal static void Assign(AtlasDispatch d, AtlasTacticalObservation target)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            if (d.HomeAtRisk || front.Active is not { } wave || wave.Started == c.Tick ||
                (target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                !c.Catalog.Value.TryGetById(target.UnitId, out var enemy)) return;
            bool departing = d.Memory.ReinforcedWave != wave.Number;
            if (departing && !wave.Engaged && (wave.Progress < c.Map.Value.CellSize ||
                c.Tick - wave.LastProgress >= 2 * MatchState.TickRate)) return;

            // 新派接应时，防守、援助和巡矿先选人。另留四名能对地作战的后备，每轮只抽调一次。
            var reserve = d.Members.FindAll(u => d.Available(u) && !wave.Actors.Contains(u.Id) &&
                u.Definition.Identity.Domain == CombatDomain.Land &&
                u.Definition.Identity.Role != TacticalRole.ReconSensor &&
                (u.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0);
            int limit = math.min(Maximum, reserve.Count - HomeGuard);
            if (limit < (departing ? 2 : 1)) return;

            // 只给本轮前锋留出通行空间。有人停下绕行时，再空出他背后一格。
            var passage = new HashSet<int2>();
            float nearest = float.PositiveInfinity;
            foreach (var member in d.Members)
            {
                if (!wave.Actors.Contains(member.Id) || wave.Removed.Contains(member.Id)) continue;
                var cell = c.Cell(member.Pose.Position);
                nearest = math.min(nearest, math.distance(member.Pose.Position, target.Position));
                passage.Add(cell);
                if (c.Movement.TryGetValue(member.Id, out var prior) &&
                    (prior.Detour || prior.Reason == AtlasTacticalReason.DivertTraffic))
                    passage.Add(cell + (int2)math.round(math.normalizesafe(member.Pose.Position - target.Position)));
            }

            var routes = d.Memory.ReinforcementRoutes ??= new AtlasSupportRoutes();
            var center = c.Center(c.Cell(target.Position));
            var observed = new UnitPose { Position = target.Position, Elevation = target.Elevation };
            var candidates = new List<(FriendlyUnit member, int2 goal, float seconds, bool inRange)>();
            foreach (var unit in reserve)
            {
                // 后援不加入原前锋名单。改派后不再补入这一轮，也不计入前锋损失。
                if (departing)
                {
                    if (!front.Reserve.ContainsKey(unit.Id) ||
                        math.distance(unit.Pose.Position, target.Position) <= nearest) continue;
                }
                else if (!c.Movement.TryGetValue(unit.Id, out var move) ||
                    move.Reason != AtlasTacticalReason.ReinforceFront || move.Wave != wave.Number) continue;
                if (!LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, target.Mask)) continue;
                if (LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, unit.Pose,
                    enemy, observed, target.Mask))
                {
                    if (!departing) candidates.Add((unit, c.Cell(unit.Pose.Position), 0, true));
                    continue;
                }

                // 复用绕开已知建筑的通行图，只去能对目视目标开火的阵地。
                if (!routes.Estimate(c, unit, center, out var goal, out float seconds)) continue;
                var post = new UnitPose { Position = c.Center(goal) };
                if (!UnitPlacement.TryPlace(ref c.Map.Value, unit.Definition, post.Position, out post.Elevation) ||
                    !LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, post,
                        enemy, observed, target.Mask)) continue;
                candidates.Add((unit, goal, seconds, false));
            }
            candidates.Sort((a, b) => (a.seconds, a.member.Id).CompareTo((b.seconds, b.member.Id)));
            var selected = new List<(FriendlyUnit member, AtlasTacticalOption order)>();
            var mine = AtlasVanguard.NearbyMine(c, target.Position);
            foreach (var (unit, goal, seconds, inRange) in candidates)
            {
                var here = c.Cell(unit.Pose.Position);
                var next = inRange ? here : DoctrinePlanning.Waypoint(c, unit, goal);
                var step = here + (int2)math.round(math.normalizesafe((float2)(next - here)));
                if (passage.Contains(next) || passage.Contains(step)) next = here;
                bool stay = math.all(next == here);
                if (departing && stay) continue;
                var order = d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.ReinforceFront, next,
                    target, mine, stay ? unit.Pose.Position : c.Center(next), wave: wave.Number, travelSeconds: seconds,
                    focusVisibleCore: inRange && target.StationaryCore(c));
                selected.Add((unit, order));
                if (selected.Count == limit) break;
            }
            if (departing && selected.Count < 2) return;
            foreach (var (unit, order) in selected)
                if (d.Assign(unit, order)) d.Memory.ReinforcedWave = wave.Number;
        }
    }
}
