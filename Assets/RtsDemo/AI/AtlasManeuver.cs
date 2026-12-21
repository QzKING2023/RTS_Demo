using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal readonly AtlasAssaultReview Assault = new();
    }

    // 只记本席成员到达的阵线和现场确认的收益，不保留敌方实体。
    internal sealed class AtlasAssaultReview
    {
        internal AtlasWave Paused;
        internal int2 Contact;
        internal AtlasCounterattack Counter;
        internal (uint id, float2 position)? BlockedScout;
        int following, reviewed;
        float? approach;
        int lossesBeforeContact;
        bool gained, mine;
        uint stillSince;
        readonly Dictionary<uint, float2> stationary = new();
        Dictionary<float2, float> defence = new(), visible = new();
        (int2 gate, float2 direction, uint tick)? previous;

        internal void Observe(AtlasDispatch d)
        {
            var front = d.Memory.Front;
            var c = d.Context;
            float cell = c.Map.Value.CellSize;
            if (front.Active is { } wave)
            {
                if (following != wave.Number)
                {
                    following = wave.Number;
                    stationary.Clear();
                    defence.Clear();
                    approach = null;
                    gained = false;
                    mine = OwnsMine(c, wave);
                    stillSince = c.Tick;
                }
                if (wave.Engaged && !approach.HasValue)
                {
                    // 只从真正接敌时开始计量突破幅度，长途赶往阵地不算战果。
                    approach = wave.Progress;
                    lossesBeforeContact = wave.Lost;
                    Contact = LeadingCell(d, wave);
                }
                if (Progress(d, wave))
                {
                    gained = true;
                    stillSince = c.Tick;
                }
                if (!Stranded(d, wave)) return;
                Contact = LeadingCell(d, wave);
                AtlasMainForce.Recall(d, AtlasTacticalReason.Stalled);
                Paused = wave;
                previous = null;
                reviewed = wave.Number;
                return;
            }

            if (front.Last is not { } ended || reviewed == ended.Number) return;
            reviewed = ended.Number;
            if (following != ended.Number || !approach.HasValue || ended.Progress < cell) return;
            if (gained || Progress(d, ended) || ended.Progress - approach.Value >= 2 * cell)
            {
                previous = null;
                return;
            }
            if (ended.Lost <= lossesBeforeContact || ended.EndReason != AtlasTacticalReason.InsufficientSupport) return;
            float2 direction = math.normalizesafe((float2)(ended.Goal - ended.Origin));
            if (previous is { } last && c.Tick - last.tick <= 90 * MatchState.TickRate &&
                math.distancesq((float2)last.gate, Contact) <= 25 && math.dot(last.direction, direction) >= .5f)
            {
                ended.EndReason = AtlasTacticalReason.Repelled;
                Paused = ended;
                previous = null;
                return;
            }
            previous = (Contact, direction, c.Tick);
        }

        static bool OwnsMine(DoctrineContext c, AtlasWave wave) =>
            wave.Mine is { } cell && c.Observation.Economy.ActiveExtractors > 0 &&
            c.Allies.Exists(u => u.Seat == c.Seat.SeatIndex && u.Definition.Economy.ExtractionRate > 0 &&
                math.all(c.Cell(u.Pose.Position) == cell));

        bool Progress(AtlasDispatch d, AtlasWave wave)
        {
            var c = d.Context;
            bool working = OwnsMine(c, wave);
            bool gain = working && !mine;
            mine = working;
            // 只比较连续目视、仍在原处驻守的防线。移动、回波或消失都中断比较，
            // 不能凭守军数量变少推断击毁，也不把观测到的损伤归功于某位射手。
            visible.Clear();
            foreach (var t in d.Contacts)
            {
                if ((t.Mask & IntelMask.Optical) == 0 || t.Health <= 0 || math.lengthsq(t.Velocity) > .0001f ||
                    !wave.Covers(c.Cell(t.Position)) ||
                    !t.TryTarget(c, out var enemy) || enemy.Weapon.Damage <= 0) continue;
                float strength = t.Health / enemy.Combat.MaxHealth;
                if (defence.TryGetValue(t.Position, out float atStart))
                {
                    if (atStart - strength >= 1f / 3) gain = true;
                    else strength = math.max(atStart, strength);
                }
                visible[t.Position] = strength;
            }
            (visible, defence) = (defence, visible);
            return gain;
        }

        static int2 LeadingCell(AtlasDispatch d, AtlasWave wave)
        {
            var c = d.Context;
            int2 result = wave.Goal;
            float distance = float.PositiveInfinity;
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit) || !wave.Actors.Contains(unit.Id) || wave.Removed.Contains(unit.Id)) continue;
                float near = math.distancesq(unit.Pose.Position, c.Center(wave.Goal));
                if (near >= distance) continue;
                distance = near;
                result = c.Cell(unit.Pose.Position);
            }
            return result;
        }

        bool Stranded(AtlasDispatch d, AtlasWave wave)
        {
            var c = d.Context;
            float cell = c.Map.Value.CellSize;
            // 正在原地射击的部队没有被道路堵住。停火后重新观察是否需要绕行。
            if (d.Memory.Siege.Firing(c))
            {
                stillSince = c.Tick;
                return false;
            }
            if (!d.Contacts.Exists(t => (t.Mask & IntelMask.Optical) != 0 && t.Health > 0 &&
                math.distancesq((float2)c.Cell(t.Position), wave.Goal) <= 4 && !d.Memory.GuardedTargets.Contains(c.Cell(t.Position))) ||
                !d.Members.Exists(u => d.Available(u) && u.Definition.Identity.Role == TacticalRole.ReconSensor))
            {
                stationary.Clear();
                stillSince = c.Tick;
                return false;
            }
            // 从真正接到推进命令开始计时。即使一步也走不出去，仍能判断出发处受阻。
            // 绕行时只要整队还有人在移动，或在原目标附近确认了收益，就重新观察。
            int committed = 0;
            foreach (var unit in d.Members)
            {
                if (!wave.Actors.Contains(unit.Id) || wave.Removed.Contains(unit.Id) || !d.Available(unit)) continue;
                if (!c.Movement.TryGetValue(unit.Id, out var move) || move.Task != AtlasTacticalTask.Advance ||
                    move.Wave != wave.Number || !c.Manager.GetComponentData<LandOrder>(unit.Entity).HasGoal)
                {
                    stationary.Remove(unit.Id);
                    continue;
                }
                committed++;
                if (!stationary.TryGetValue(unit.Id, out var at) ||
                    math.distancesq(at, unit.Pose.Position) >= cell * cell)
                {
                    stationary[unit.Id] = unit.Pose.Position;
                    stillSince = c.Tick;
                }
            }
            if (committed < 2) stillSince = c.Tick;
            return c.Tick - math.max(wave.LastProgress, stillSince) >= 15 * MatchState.TickRate;
        }
    }

    internal static class AtlasManeuver
    {
        internal static void Assign(AtlasDispatch d)
        {
            AtlasMainForce.Observe(d);
            var c = d.Context;
            var review = d.Memory.Assault;
            review.Observe(d);
            if (review.BlockedScout is { } blocked)
            {
                var unit = d.Members.Find(u => u.Id == blocked.id);
                if (unit.Id == 0 || math.distance(unit.Pose.Position, blocked.position) >= c.Map.Value.CellSize)
                    review.BlockedScout = null;
                else if (d.Available(unit) && d.Members.Exists(u => u.Id != blocked.id && d.Available(u) &&
                    u.Definition.Identity.Role == TacticalRole.ReconSensor))
                    // 前哨交给替补，旧车按普通搜索尝试出发。真正移动后才重新参与前哨选派。
                    d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Scout, AtlasTacticalReason.Stalled,
                        c.Routes.Explore(c, unit, c.Observation.Search)));
            }
            if (review.Paused is { } wave)
            {
                // 飞机可以重新找目标，不能替地面部队确认侧路。先结束旧任务，
                // 再让普通侦察和集结分别按本单位的通行条件决定目的地。
                if (c.AlliedOperations && !d.Members.Exists(u => d.Available(u) &&
                    u.Definition.Identity.Role == TacticalRole.ReconSensor && u.Definition.Identity.Domain == CombatDomain.Land))
                {
                    review.Counter?.Recall(d, AtlasTacticalReason.InsufficientSupport);
                    review.Counter = null;
                    review.Paused = null;
                    return;
                }
                FriendlyUnit scout = default;
                foreach (var member in d.Members)
                {
                    if (!d.Available(member) || member.Definition.Identity.Role != TacticalRole.ReconSensor) continue;
                    if (scout.Id == 0 && member.Definition.Identity.Domain == CombatDomain.Land) scout = member;
                    else d.Assign(member, d.Offer(member, AtlasTacticalTask.Hold, AtlasTacticalReason.Covered,
                        d.Context.Cell(member.Pose.Position)));
                }
                if (scout.Id == 0)
                {
                    review.Counter?.Recall(d, AtlasTacticalReason.InsufficientSupport);
                    review.Counter = null;
                    return;
                }
                review.Counter ??= new AtlasCounterattack(d, wave, review.Contact);
                if (!review.Counter.Assign(d, scout))
                {
                    review.Counter = null;
                    review.Paused = null;
                }
                return;
            }
            // A lost contact is a fixed place to revisit. It cannot justify a
            // new attack order for the main force or a claim of enemy losses.
            if (d.Contacts.Count != 0 || d.Memory.LastSeen is not { } last) return;
            bool substitute = AtlasVanguard.NeedsSubstitute(d);
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit) || !substitute && unit.Definition.Identity.Role != TacticalRole.ReconSensor) continue;
                var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(last.Position));
                bool reachable = math.distance(c.Center(goal), last.Position) <= unit.Definition.Combat.OpticalRange;
                var option = d.Offer(unit, AtlasTacticalTask.Investigate,
                    reachable ? AtlasTacticalReason.LastSeen : AtlasTacticalReason.Unreachable, goal, last,
                    eligible: reachable);
                if (!d.Assign(unit, option)) continue;
                if (substitute) d.CheckingSite = true;
                return;
            }
            CheckLostSite(d, last);
        }

        // 失去队友提供的目视、本席又没有合用的侦察车时，只让一名原追击成员返回核实。
        // 查探沿用最后一次观测的有效期。不能凭先前的据点身份下达攻击命令。
        static void CheckLostSite(AtlasDispatch d, AtlasTacticalObservation last)
        {
            if (!d.OpponentEliminated || d.HomeAtRisk || d.RecalledHome ||
                (last.Mask & IntelMask.Optical) == 0) return;
            var c = d.Context;
            var site = c.Cell(last.Position);
            bool lost = d.Memory.PursuedSite is { } previous && math.all(previous == site);
            var guard = AtlasMineWatch.IncomeGuard(d, out _);
            var reserve = d.Members.FindAll(unit => d.Available(unit) && unit.Id != guard.Id &&
                AtlasSiege.LandFighter(c, unit));
            if (reserve.Count <= AtlasFrontReserve.HomeGuard) return;
            FriendlyUnit scout = default;
            AtlasTacticalOption choice = default;
            float best = float.PositiveInfinity;
            foreach (var unit in reserve)
            {
                if (!c.Movement.TryGetValue(unit.Id, out var prior)) continue;
                bool continuing = prior.Reason == AtlasTacticalReason.LastSeen &&
                    math.all(c.Manager.GetComponentData<LandOrder>(unit.Entity).GoalCell == site);
                if (!continuing && !(lost && prior.Reason == AtlasTacticalReason.PursueStronghold)) continue;
                if (math.any(DoctrinePlanning.ReachableGoal(c, unit, site) != site)) continue;
                var option = d.Offer(unit, AtlasTacticalTask.Investigate, AtlasTacticalReason.LastSeen, site, last);
                float distance = math.distancesq(unit.Pose.Position, last.Position);
                if (distance >= best) continue;
                scout = unit;
                choice = option;
                best = distance;
            }
            if (scout.Id != 0) d.CheckingSite = d.Assign(scout, choice);
        }
    }
}
