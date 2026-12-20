using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed partial class AtlasSupport
    {
        // 只保存上轮本队看过的友军防区和公开请求号。出局公告只提供存活变化。
        struct Sector
        {
            internal byte Owner;
            internal float2 Site;
            internal int Parent;
            internal uint Seen, MineId, Until;
        }

        readonly List<Sector> knownSectors = new();
        readonly List<Sector> recentMines = new();

        // 只记最近一次有队友守住或失联后仍未确认安全的矿区。原请求已经结束，不带入当时的敌情。
        void RememberMine(uint id, AtlasSupportEvent end)
        {
            int prior = recentMines.FindIndex(m => m.MineId == id);
            if (prior >= 0)
            {
                if (recentMines[prior].Parent > end.RequestId) return;
                recentMines.RemoveAt(prior);
            }
            recentMines.Add(new Sector
            {
                MineId = id, Owner = end.Requester, Site = end.Site, Parent = end.RequestId, Until = end.ExpiresTick
            });
        }

        void ReassignSectors(DoctrineContext c, int live)
        {
            foreach (var sector in knownSectors)
            {
                if ((live & (1 << sector.Owner)) != 0) continue;
                // 核心和仍在告急的防区先处理。已有接替任务能到场覆盖的矿点无需再派一组。
                if (sector.Until != 0 && (c.Tick >= sector.Until || requests.Exists(r =>
                    r.Call.Kind == AtlasSupportKind.Takeover &&
                    math.distance(r.Call.Site, sector.Site) <= AtlasSupportRoutes.Radius * c.Map.Value.CellSize)))
                    continue;

                // 由仍在场的友军提出检查任务。发起席可以自己出兵，其他幸存席也可以应答。
                AtlasDispatch issuer = null;
                (bool, float, byte) Rank(AtlasDispatch d) => (d.HomeAtRisk,
                    math.distancesq(d.Context.Center(d.Context.Observation.Home), sector.Site), d.Context.Seat.SeatIndex);
                foreach (var d in pending)
                    if (issuer == null || Rank(d).CompareTo(Rank(issuer)) < 0) issuer = d;

                // 出局后只有曾经发现的矿点仍有开采价值。不能从地形数据补出未知矿点。
                if (sector.MineId != 0 && !issuer.Context.Observation.Influence.KnownDeposits.Contains(c.Cell(sector.Site)))
                    continue;
                if (sector.Until != 0 && issuer.Context.Observation.Influence.Visible(c.Cell(sector.Site), c.Tick))
                    continue;
                var seat = issuer.Context.Seat;
                var request = new Request
                {
                    Call = new AtlasSupportEvent
                    {
                        Team = seat.TeamIndex, Requester = seat.SeatIndex, Seat = seat.SeatIndex,
                        PreviousOwner = sector.Owner, ParentId = sector.Parent,
                        Tick = c.Tick, OpenedTick = c.Tick, ObservedTick = sector.Seen, PositionTick = sector.Seen,
                        ExpiresTick = c.Tick + LifetimeTicks, Needed = 1, Ordinal = -1,
                        Kind = AtlasSupportKind.Takeover, Phase = AtlasSupportPhase.Requested,
                        Site = sector.Site, Position = sector.Site, Goal = c.Cell(sector.Site)
                    }
                };
                RecheckSector(issuer, request);
                if (request.End != AtlasTacticalReason.None) continue;
                request.Call.RequestId = ++nextId;
                requests.Add(request);
                Record(issuer.Context, request.Call, request.Threat);
            }

            knownSectors.Clear();
            foreach (var unit in c.Allies)
            {
                bool mine = unit.Definition.Economy.ExtractionRate > 0;
                if (!unit.Definition.Identity.IsCommandCore && !mine) continue;
                var previous = requests.Find(r => r.SiteId == unit.Id && !r.Threat.History);
                if (mine && previous == null) continue;
                // 原核心仍有公开请求在回查最后目视地点时，只沿用请求号，不把失联的敌人算作当前威胁。
                previous ??= requests.Find(r => r.SiteId == unit.Id && r.Call.Kind == AtlasSupportKind.Core &&
                    r.Call.Site.Equals(unit.Pose.Position));
                knownSectors.Add(new Sector
                {
                    Owner = unit.Seat, Site = unit.Pose.Position, Seen = c.Tick - 1,
                    Parent = previous?.Call.RequestId ?? 0, MineId = mine ? unit.Id : 0
                });
            }
            // 每轮核对原采矿机。原机被毁、替换或再次求援后，旧记录不再作为接替的依据。
            for (int i = recentMines.Count - 1; i >= 0; i--)
            {
                var mine = recentMines[i];
                if (c.Tick >= mine.Until || requests.Exists(r => r.SiteId == mine.MineId && r.Call.RequestId > mine.Parent) ||
                    !c.Allies.Exists(u => u.Id == mine.MineId && u.Seat == mine.Owner && u.Pose.Position.Equals(mine.Site)))
                {
                    recentMines.RemoveAt(i);
                    continue;
                }
                mine.Seen = c.Tick - 1;
                knownSectors.Add(mine);
            }
        }

        // 核实失去视野的防区时不指定敌人，能看清现场的空中成员也可以承担。
        static bool CanCheckSector(FriendlyUnit unit) => unit.Definition.Combat.OpticalRange > 0;

        // 检查失去视野的防区时，不单派一辆眼下可能被一发击毁的伤车。
        // 只用本队目视和公开武器、地形判断射界，不假定敌方已经瞄准或装填完毕。
        static bool ExposedToLethalFire(AtlasDispatch d, FriendlyUnit unit)
        {
            if (unit.Health >= unit.Definition.Combat.MaxHealth) return false;
            var c = d.Context;
            foreach (var contact in d.Contacts)
            {
                if ((contact.Mask & IntelMask.Optical) == 0 || contact.Health <= 0 ||
                    !c.Catalog.Value.TryGetById(contact.UnitId, out var enemy) || enemy.Weapon.Damage < unit.Health) continue;
                var pose = new UnitPose { Position = contact.Position, Elevation = contact.Elevation };
                if (LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, enemy, pose,
                    unit.Definition, unit.Pose, contact.Mask)) return true;
            }
            return false;
        }

        static void RecheckSector(AtlasDispatch observer, Request request)
        {
            var c = observer.Context;
            ref var call = ref request.Call;
            if (c.Tick >= call.ExpiresTick)
            {
                request.End = AtlasTacticalReason.Expired;
                return;
            }

            // 现场若还有目视威胁就按当前目标接战。没有目视时只检查原防区，不追踪失联的敌人。
            float nearest = float.PositiveInfinity;
            foreach (var contact in observer.Contacts)
            {
                if ((contact.Mask & IntelMask.Optical) == 0 || contact.Health <= 0 ||
                    !c.Catalog.Value.TryGetById(contact.UnitId, out var enemy) || enemy.Weapon.Damage <= 0) continue;
                float distance = math.distance(contact.Position, call.Site);
                if (distance >= nearest || distance > enemy.Weapon.Range + AtlasSupportRoutes.Radius * c.Map.Value.CellSize)
                    continue;
                nearest = distance;
                request.Threat = contact;
                request.Approaching = distance > enemy.Weapon.Range;
                call.ObservedTick = contact.ObservedTick;
                call.Role = DefenceRole(enemy.Identity.Domain);
                call.Reason = AtlasTacticalReason.OpticalContact;
            }
            if (math.isfinite(nearest)) return;
            if (c.Observation.Influence.Visible(call.Goal, c.Tick))
            {
                request.End = AtlasTacticalReason.NoThreat;
                return;
            }
            request.Approaching = true;
            request.Threat = new AtlasTacticalObservation
            {
                Seat = call.Seat, Tick = c.Tick, ObservedTick = call.PositionTick, Position = call.Site, History = true
            };
            call.Role = TacticalRole.ReconSensor;
            call.ObservedTick = call.PositionTick;
            call.Reason = AtlasTacticalReason.LastSeen;
        }
    }
}
