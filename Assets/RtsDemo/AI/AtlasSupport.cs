using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 每队每局一份。队友只收到明确发布的请求，不向其他席位传递预算、生产计划或命令队列。
    public sealed partial class AtlasSupport
    {
        public const int Version = 7;
        public const uint LifetimeTicks = 45 * MatchState.TickRate;

        internal AtlasSupport() { }

        readonly List<AtlasDispatch> pending = new();
        readonly List<Request> requests = new();
        readonly Dictionary<uint, Continuation> continuations = new();
        int nextId;

        sealed class Request
        {
            internal AtlasSupportEvent Call;
            internal AtlasTacticalObservation Threat;
            internal bool CanRespond(byte seat) => Call.Kind == AtlasSupportKind.Takeover || Call.Requester != seat;
            internal bool NeedsHelp => (Call.Kind == AtlasSupportKind.Takeover || !Threat.History) &&
                Members.Count < Call.Needed;
            internal (int, AtlasSupportKind) Priority => (Threat.History ? 2 : Approaching ? 1 : 0, Call.Kind);
            internal bool Approaching;
            internal int Attackers;
            internal int LostApproaches;
            internal bool Defended;
            internal bool Resizing => !Threat.History && Call.Kind != AtlasSupportKind.Takeover && Attackers != Call.Needed;
            internal uint SiteId;
            readonly AtlasSupportRoutes routes = new();
            internal readonly Dictionary<byte, AtlasTacticalReason> Replies = new();
            internal AtlasTacticalReason End;
            internal readonly List<Commitment> Members = new();

            internal AtlasTacticalReason CheckRoute(DoctrineContext c, FriendlyUnit unit, out int2 goal, out float seconds)
            {
                if (!routes.Estimate(c, unit, Call.Site, out goal, out seconds)) return AtlasTacticalReason.Unreachable;
                return ArrivalTick(c, seconds) >= Call.ExpiresTick ? AtlasTacticalReason.TooLate : AtlasTacticalReason.Ready;
            }
        }

        static uint ArrivalTick(DoctrineContext c, float seconds) => c.Tick + (uint)math.ceil(seconds * MatchState.TickRate);

        sealed class Commitment
        {
            internal AtlasSupportEvent Accepted;
            internal Unity.Entities.Entity Unit;
            internal bool Left, Present;
            internal int2? DefenceGoal;
        }

        sealed class Continuation
        {
            internal Request Request;
            internal Commitment Member;
            internal AtlasDispatch Owner;
            internal FriendlyUnit Unit;
            internal AtlasTacticalOption Option;
        }

        internal void Publish(AtlasDispatch d)
        {
            pending.Add(d);
            // 即使队友已经出局，本席仍按多人作战规则重新分配任务。只停止发出无人能答的请求。
            foreach (var unit in d.Members) if (!d.Available(unit)) d.Defenders++;
            ObserveSites(d, 1 << d.Context.Seat.SeatIndex, true);
        }

        void ObserveSites(AtlasDispatch d, int owners, bool publish)
        {
            var c = d.Context;
            if (d.Contacts.Count == 0) return;
            bool canAsk = publish && c.Allies.Exists(u => u.Seat != c.Seat.SeatIndex && u.Definition.Identity.IsCommandCore);
            // 同队各席都能看见友军设施。先按同一规则确认当下最受威胁的一处，只有它的主人发请求。
            var sites = c.Allies.FindAll(u => u.Definition.Identity.IsCommandCore ||
                u.Definition.Identity.IsUniversalFactory || u.Definition.Economy.ExtractionRate > 0);
            foreach (var target in d.Contacts)
            {
                if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                    !c.Catalog.Value.TryGetById(target.UnitId, out var enemy) || enemy.Weapon.Damage <= 0)
                    continue;

                // 同一敌人只触发一处请求。先救已经在射程内的设施，再看五秒内可能遭遇攻击的地点。
                FriendlyUnit site = default;
                (bool Distant, AtlasSupportKind Kind, float Distance, uint Id) best = default;
                foreach (var candidate in sites)
                {
                    if (!LandCombatSystem.IsCandidate(enemy, candidate.Definition, 0, target.Mask)) continue;
                    float distance = math.distance(target.Position, candidate.Pose.Position);
                    if (distance > enemy.Weapon.Range + 5 * enemy.Combat.MoveSpeed) continue;
                    var kind = candidate.Definition.Identity.IsCommandCore ? AtlasSupportKind.Core :
                        candidate.Definition.Identity.IsUniversalFactory ? AtlasSupportKind.Factory : AtlasSupportKind.Mine;
                    if (candidate.Seat == c.Seat.SeatIndex && kind == AtlasSupportKind.Core) d.HomeAtRisk = true;
                    var score = (distance > enemy.Weapon.Range, kind, distance, candidate.Id);
                    if (site.Id != 0 && best.CompareTo(score) <= 0) continue;
                    best = score;
                    site = candidate;
                }
                if (site.Id == 0 || (owners & (1 << site.Seat)) == 0) continue;
                var role = DefenceRole(enemy.Identity.Domain);
                var current = requests.Find(r => r.SiteId == site.Id && r.Call.Role == role);
                if (current != null)
                {
                    if (current.Threat.Tick == c.Tick)
                    {
                        current.Attackers++;
                        var previous = (current.Approaching, math.distance(current.Threat.Position, site.Pose.Position));
                        if (previous.CompareTo((best.Distant, best.Distance)) <= 0) continue;
                    }
                    else current.Attackers = 1;
                    current.Threat = target;
                    current.Approaching = best.Distant;
                    current.Call.ObservedTick = target.ObservedTick;
                    current.Call.Site = current.Call.Position = site.Pose.Position;
                    current.Call.PositionTick = c.Tick - 1;
                    current.Call.Goal = c.Cell(site.Pose.Position);
                    current.Call.Role = role;
                    continue;
                }
                if (!canAsk) continue;
                var call = new AtlasSupportEvent
                {
                    Team = c.Seat.TeamIndex, Requester = site.Seat, PreviousOwner = site.Seat, Seat = site.Seat, RequestId = ++nextId,
                    Tick = c.Tick, OpenedTick = c.Tick, ObservedTick = target.ObservedTick, PositionTick = c.Tick - 1,
                    ExpiresTick = c.Tick + LifetimeTicks, Needed = 1, Ordinal = -1,
                    Kind = best.Kind, Phase = AtlasSupportPhase.Requested, Role = role,
                    Reason = best.Kind switch
                    {
                        AtlasSupportKind.Mine => AtlasTacticalReason.MineThreat,
                        AtlasSupportKind.Factory => AtlasTacticalReason.FactoryThreat,
                        _ => AtlasTacticalReason.HomeThreat
                    },
                    Site = site.Pose.Position, Position = site.Pose.Position, Goal = c.Cell(site.Pose.Position)
                };
                requests.Add(new Request
                {
                    Call = call, Threat = target, SiteId = site.Id, Approaching = best.Distant, Attackers = 1
                });
            }
            if (!publish) return;
            // 同一设施、同类职责只发一项请求。先数完整轮的目视威胁，再公布人数。
            foreach (var request in requests)
            {
                if (request.Call.Requester != c.Seat.SeatIndex || request.Call.OpenedTick != c.Tick ||
                    request.Call.Kind == AtlasSupportKind.Takeover) continue;
                request.Call.Needed = request.Attackers;
                Record(c, request.Call, request.Threat);
            }
        }

        static TacticalRole DefenceRole(CombatDomain domain) => domain switch
        {
            CombatDomain.Air => TacticalRole.AAInterceptor,
            CombatDomain.Submerged => TacticalRole.AntiSub,
            _ => TacticalRole.DirectFrontline
        };

        internal void Resolve()
        {
            if (pending.Count == 0) return;
            var c = pending[0].Context;
            var seats = c.Manager.GetBuffer<SeatState>(c.Match, true);
            // 出局后席位仍保留在名单里。先读公开公告，不以开局人数过滤对手出局。
            int live = 0;
            bool opponentEliminated = false;
            foreach (var seat in seats)
            {
                if (seat.TeamIndex == c.Seat.TeamIndex)
                {
                    if (seat.LiveCores > 0) live |= 1 << seat.SeatIndex;
                }
                // 对手只公开席位出局公告。摧毁一座核心并不等于该席出局。
                else if (seat.EliminationTick != 0) opponentEliminated = true;
            }
            // 大队伍从开局就能接应和分流。两人一队时，只在敌方已减员后启用。
            bool multipleFronts = seats.Length >= 6 || opponentEliminated;
            bool Eliminated(byte seat) => (live & (1 << seat)) == 0;

            // 停供可能让一席提前决策。用同一份队伍目视复核其他席位已公开的请求，
            // 不替尚未到决策轮次的队友求援或调兵。
            int waiting = live;
            foreach (var d in pending) waiting &= ~(1 << d.Context.Seat.SeatIndex);
            if (waiting != 0 && requests.Count != 0) ObserveSites(pending[0], waiting, false);
            foreach (var request in requests)
            {
                if (Eliminated(request.Call.Requester)) request.End = AtlasTacticalReason.RequesterEliminated;
                else if (request.Call.Kind == AtlasSupportKind.Takeover)
                {
                    var role = request.Call.Role;
                    RecheckSector(pending[0], request);
                    if (request.End == AtlasTacticalReason.None && request.Call.Role != role)
                        AnnounceUpdate(c, request);
                }
                else if (!c.Allies.Exists(u => u.Id == request.SiteId)) request.End = AtlasTacticalReason.SiteLost;
                else if (request.Call.ExpiresTick <= c.Tick) request.End = AtlasTacticalReason.Expired;
                else if (request.Threat.Tick != c.Tick)
                {
                    var previous = request.Threat;
                    if (c.Observation.Influence.Visible(c.Cell(previous.Position), c.Tick))
                        request.End = AtlasTacticalReason.NoThreat;
                    else if (c.Tick - previous.ObservedTick > 15 * MatchState.TickRate)
                        request.End = AtlasTacticalReason.LostContact;
                    else
                    {
                        // 失联后只回查本队已知地点。留存观察时刻和探测方式，不推算目标还在何处。
                        request.Threat = new AtlasTacticalObservation
                        {
                            Seat = previous.Seat, Tick = c.Tick, ObservedTick = previous.ObservedTick, History = true,
                            Position = previous.Position, Mask = previous.Mask
                        };
                    }
                }
            }

            foreach (var d in pending)
                if (d.HomeGuard.Id == 0 &&
                    requests.Exists(r => r.End == AtlasTacticalReason.None && r.CanRespond(d.Context.Seat.SeatIndex)))
                    d.HomeGuard = Reserve(d);
            foreach (var request in requests)
            {
                for (int i = request.Members.Count - 1; i >= 0; i--)
                {
                    var member = request.Members[i];
                    var owner = pending.Find(d => d.Context.Seat.SeatIndex == member.Accepted.Seat);
                    if (owner == null && !Eliminated(member.Accepted.Seat) && request.End == AtlasTacticalReason.None)
                        continue;
                    if (!Continue(c, owner, request, member, Eliminated(member.Accepted.Seat)))
                        request.Members.RemoveAt(i);
                }
                if (request.End == AtlasTacticalReason.None)
                {
                    if (request.Resizing) Resize(c, request);
                    continue;
                }
                var end = Close(c, request, request.End);
                if (end.Kind == AtlasSupportKind.Mine && (end.Reason == AtlasTacticalReason.LostContact ||
                    end.Reason == AtlasTacticalReason.NoThreat && request.Defended))
                    RememberMine(request.SiteId, end);
            }
            requests.RemoveAll(r => r.End != AtlasTacticalReason.None);
            ReassignSectors(c, live);
            FillVacancies();
            foreach (var existing in continuations.Values)
                existing.Owner.Assign(existing.Unit, existing.Option);
            continuations.Clear();
            foreach (var d in pending)
            {
                // 拒绝求援本身不改变留在本席的单位的任务。
                if (KeepsGuard(d)) KeepGuard(d);
                d.MultipleFronts = multipleFronts;
                d.LiveAllyMask = live;
                d.OpponentEliminated = opponentEliminated;
                AtlasDispatch.Complete(d);
            }
            pending.Clear();
        }

        static AtlasSupportEvent Close(DoctrineContext c, Request request, AtlasTacticalReason reason)
        {
            var end = request.Call;
            end.Phase = AtlasSupportPhase.Closed;
            end.Reason = reason;
            end.Tick = c.Tick;
            Record(c, end, default);
            return end;
        }

        internal void Finish(DoctrineContext c)
        {
            foreach (var request in requests)
            {
                foreach (var member in request.Members)
                {
                    var row = member.Accepted;
                    row.Tick = c.Tick;
                    row.Ordinal = -1;
                    row.Phase = AtlasSupportPhase.Released;
                    row.Reason = AtlasTacticalReason.MatchFinished;
                    // 仍在场的成员用终局位置。已阵亡或随席位出局的成员只保留最后一次决策时的坐标。
                    if (c.Manager.HasComponent<Health>(member.Unit) && c.Manager.HasComponent<UnitPose>(member.Unit))
                    {
                        row.Position = c.Manager.GetComponentData<UnitPose>(member.Unit).Position;
                        row.PositionTick = c.Tick;
                    }
                    Record(c, row, default);
                }
                Close(c, request, AtlasTacticalReason.MatchFinished);
            }
            requests.Clear();
        }

        bool KeepsGuard(AtlasDispatch d) => d.HomeGuard.Id != 0 && (d.GuardingProduction || d.RecalledHome ||
            requests.Exists(r => r.Members.Exists(m => m.Accepted.Seat == d.Context.Seat.SeatIndex)));

        // 给本席留下能够接战的守军。先留基地旁的人，已有本土任务不再参与抽调。
        internal static FriendlyUnit Reserve(AtlasDispatch d, bool localStandbyOnly = false)
        {
            var c = d.Context;
            var home = c.Center(c.Observation.Home);
            FriendlyUnit guard = default;
            (bool, bool, bool, float, uint) Rank(FriendlyUnit unit) =>
                ((unit.Definition.Weapon.TargetDomains & CombatDomainMask.Land) == 0,
                    unit.Definition.Identity.Role == TacticalRole.ReconSensor,
                    !c.Movement.TryGetValue(unit.Id, out var last) || last.Task == AtlasTacticalTask.Support,
                    math.distancesq(unit.Pose.Position, home), unit.Id);
            foreach (var unit in d.Members)
                if (d.Available(unit) && (!localStandbyOnly || AtlasSiege.AtHomeOnStandby(c, unit)) &&
                    (guard.Id == 0 || Rank(unit).CompareTo(Rank(guard)) < 0)) guard = unit;
            return guard;
        }

        internal static void KeepGuard(AtlasDispatch d)
        {
            var c = d.Context;
            var unit = d.HomeGuard;
            var cell = c.Cell(unit.Pose.Position);
            var home = c.Observation.Home;
            if (math.distancesq((float2)cell, home) > 4)
            {
                // 只选择空闲且可达的位置，避开已知矿点。
                float nearest = float.PositiveInfinity;
                for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                {
                    var post = home + new int2(x, y);
                    float distance = math.distancesq(unit.Pose.Position, c.Center(post));
                    if (distance >= nearest || math.any(post < 0) || math.any(post >= c.Map.Value.Size) ||
                        c.Observation.Influence.KnownDeposits.Contains(post) ||
                        !c.Free(unit.Definition, c.Center(post), ignoreActor: unit.Id) ||
                        math.any(DoctrinePlanning.ReachableGoal(c, unit, post) != post)) continue;
                    cell = post;
                    nearest = distance;
                }
            }
            d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.HomeGuard, cell));
        }

        static bool AtSite(DoctrineContext c, AtlasSupportEvent row) =>
            math.distance(row.Position, row.Site) <= AtlasSupportRoutes.Radius * c.Map.Value.CellSize;

        bool Continue(DoctrineContext shared, AtlasDispatch d, Request request, Commitment member, bool eliminated)
        {
            var c = d?.Context ?? shared;
            var row = member.Accepted;
            var unit = c.Allies.Find(u => u.Seat == row.Seat && u.Id == row.Actor);
            row.Tick = c.Tick;
            row.ObservedTick = request.Call.ObservedTick;
            row.Site = request.Call.Site;
            row.Role = request.Call.Role;
            row.Ordinal = -1;
            bool Withdraw(AtlasTacticalReason reason)
            {
                row.Phase = AtlasSupportPhase.Withdrawn;
                row.Reason = reason;
                Record(c, row, default);
                return false;
            }
            if (eliminated) return Withdraw(AtlasTacticalReason.ResponderEliminated);
            if (unit.Id == 0)
            {
                // 能确认本席成员的损失，不能由此推断袭击者的身份或位置。
                // 对已失去的防区只允许补查一次。再度被截就停止，留给幸存席重新安排其他任务。
                if (request.End == AtlasTacticalReason.None && request.Call.Kind == AtlasSupportKind.Takeover &&
                    !member.Present && ++request.LostApproaches >= 2)
                    request.End = AtlasTacticalReason.Repelled;
                return Withdraw(AtlasTacticalReason.Intercepted);
            }
            row.Position = unit.Pose.Position;
            row.PositionTick = c.Tick - 1;
            member.Accepted = row;
            if (!member.Present)
            {
                bool there = AtSite(c, row);
                if (!member.Left && (there || math.distance(row.Position, row.Origin) >= c.Map.Value.CellSize))
                {
                    member.Left = true;
                    row.Phase = AtlasSupportPhase.Departed;
                    Record(c, row, default);
                }
                if (there)
                {
                    member.Present = true;
                    row.Phase = AtlasSupportPhase.Arrived;
                    request.Defended = true;
                    Record(c, row, default);
                }
            }
            if (request.End != AtlasTacticalReason.None)
            {
                row.Phase = AtlasSupportPhase.Released;
                row.Reason = request.End;
                Record(c, row, default);
                return false;
            }
            if (d.HomeAtRisk || !d.Available(unit)) return Withdraw(AtlasTacticalReason.HomeThreat);
            if (unit.Id == d.HomeGuard.Id)
            {
                d.RecalledHome = true;
                return Withdraw(AtlasTacticalReason.InsufficientSupport);
            }
            if (!request.Threat.History && c.Catalog.Value.TryGetById(request.Threat.UnitId, out var enemy) &&
                !LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, request.Threat.Mask))
                return Withdraw(AtlasTacticalReason.Incompatible);
            var route = request.CheckRoute(c, unit, out var goal, out float seconds);
            if (route != AtlasTacticalReason.Ready) return Withdraw(route);
            var target = request.Threat;
            target.Seat = c.Seat.SeatIndex;
            // 上轮确实在绕向防区内的目标时，短暂越界不能把目标改回刚离开的边缘。
            // 只沿用这次承诺在持续目视期间的绕行，失联或进入射程时清除。
            bool detour = member.DefenceGoal is { } previous && c.Movement.TryGetValue(unit.Id, out var move) &&
                move.Detour && math.any(c.Manager.GetComponentData<LandOrder>(unit.Entity).GoalCell != previous);
            member.DefenceGoal = null;
            // 到场后绕行时可能短暂越出边缘。接替任务去核实原防区，普通援军仍须从防区内回查。
            if (member.Present && target.History)
                goal = row.Kind == AtlasSupportKind.Takeover
                    ? DoctrinePlanning.ReachableGoal(c, unit, c.Cell(target.Position))
                    : AtlasSupportRoutes.ObservationPost(c, unit, row.Site, target.Position, goal);
            else if ((AtSite(c, row) || detour) &&
                math.distance(unit.Pose.Position, target.Position) > unit.Definition.Weapon.Range)
            {
                goal = DoctrinePlanning.ReachableGoal(c, unit, request.Call.Goal);
                if (row.Kind != AtlasSupportKind.Takeover) member.DefenceGoal = goal;
            }
            var reason = target.History ? AtlasTacticalReason.LastSeen : AtlasTacticalReason.Ready;
            var choice = d.Offer(unit, AtlasTacticalTask.Support, reason, goal,
                target, destination: c.Center(goal), wave: row.RequestId, travelSeconds: seconds);
            if (!request.Resizing && !requests.Exists(other => other.End == AtlasTacticalReason.None && other.CanRespond(row.Seat) &&
                other.Priority.CompareTo(request.Priority) < 0))
                return d.Assign(unit, choice);

            // 如果另一处更急，先比较空闲成员，再决定是否打断原任务。本轮只提交一次实际命令。
            continuations.Add(row.Actor, new Continuation
            {
                Owner = d, Request = request, Member = member, Unit = unit, Option = choice
            });
            return true;
        }

        void Withdraw(Continuation existing, AtlasTacticalReason reason)
        {
            var row = existing.Member.Accepted;
            row.Phase = AtlasSupportPhase.Withdrawn;
            row.Reason = reason;
            Record(existing.Owner.Context, row, default);
            existing.Request.Members.Remove(existing.Member);
            continuations.Remove(row.Actor);
        }

        void Resize(DoctrineContext c, Request request)
        {
            // 现场威胁减少后优先保留已到场和行程短的成员。若本轮某席不决策，等它能接令时再缩减。
            if (request.Members.Count > request.Attackers)
            {
                var active = new List<Continuation>();
                foreach (var member in request.Members)
                    if (continuations.TryGetValue(member.Accepted.Actor, out var plan)) active.Add(plan);
                if (active.Count != request.Members.Count) return;
                active.Sort((a, b) => (a.Option.TravelSeconds, a.Unit.Id).CompareTo((b.Option.TravelSeconds, b.Unit.Id)));
                for (int i = active.Count - 1; i >= request.Attackers; i--)
                    Withdraw(active[i], AtlasTacticalReason.Covered);
            }
            request.Call.Needed = request.Attackers;
            foreach (var member in request.Members) member.Accepted.Needed = request.Attackers;
            AnnounceUpdate(c, request);
            request.Replies.Clear();
        }

        static void AnnounceUpdate(DoctrineContext c, Request request)
        {
            var change = request.Call;
            change.Phase = AtlasSupportPhase.Updated;
            change.Tick = c.Tick;
            Record(c, change, request.Threat);
        }

        // 先让每席独立检查本席的所有可选任务。只比较愿意承担的任务、可到达时间与公开缺口。
        sealed class Reply
        {
            internal AtlasDispatch Owner;
            internal Request Request;
            internal AtlasSupportEvent Row;
            internal AtlasTacticalReason Refusal;
            internal bool Accepted;
        }

        struct Offer
        {
            internal Reply Reply;
            internal FriendlyUnit Actor;
            internal AtlasTacticalOption Option;
            internal bool Redirect;

            internal ((int, AtlasSupportKind), bool, float, uint, float, float, uint) Rank =>
                (Reply.Request.Priority, Redirect, Option.TravelSeconds, Reply.Row.ExpiresTick,
                    Reply.Row.Site.x, Reply.Row.Site.y, Actor.Id);
        }

        void FillVacancies()
        {
            if (!requests.Exists(r => r.NeedsHelp)) return;
            var replies = new List<Reply>();
            var offers = new List<Offer>();
            foreach (var request in requests)
            {
                if (!request.NeedsHelp) continue;
                foreach (var d in pending)
                    if (request.CanRespond(d.Context.Seat.SeatIndex))
                        replies.Add(Consider(d, request, offers));
            }
            // 已经进入射程的威胁优先。同等急迫时先救核心，再按真实路线和车速比较。
            offers.Sort((a, b) => a.Rank.CompareTo(b.Rank));
            // 在兵力允许时先让各条战线有人接手，再按相同次序增派。
            for (int pass = 0; pass < 2; pass++)
            foreach (var offer in offers)
            {
                var reply = offer.Reply;
                if (pass == 0 && reply.Request.Members.Count > 0) continue;
                if (reply.Request.Members.Count >= reply.Row.Needed || !reply.Owner.Available(offer.Actor)) continue;
                if (offer.Redirect) Withdraw(continuations[offer.Actor.Id], AtlasTacticalReason.OtherFront);
                Accept(offer);
            }
            foreach (var reply in replies)
            {
                if (reply.Accepted) continue;
                var call = reply.Row;
                var request = reply.Request;
                var reason = reply.Refusal;
                if (call.Available > 0)
                    reason = request.Members.Count >= call.Needed
                        ? AtlasTacticalReason.Covered : AtlasTacticalReason.OtherFront;
                if (request.Replies.TryGetValue(call.Seat, out var previous) && previous == reason) continue;
                request.Replies[call.Seat] = call.Reason = reason;
                call.Phase = AtlasSupportPhase.Declined;
                // 同轮还可能答应了其他请求，按最终指派核对是否确实留人。
                if (KeepsGuard(reply.Owner)) call.Retained++;
                Record(reply.Owner.Context, call, request.Threat);
            }
        }

        Reply Consider(AtlasDispatch d, Request request, List<Offer> offers)
        {
            var c = d.Context;
            var call = request.Call;
            c.Catalog.Value.TryGetById(request.Threat.UnitId, out var enemy);
            var target = request.Threat;
            target.Seat = c.Seat.SeatIndex;
            call.Tick = c.Tick;
            call.PositionTick = c.Tick - 1;
            call.Seat = c.Seat.SeatIndex;
            bool atRisk = d.HomeAtRisk;
            if (d.HomeGuard.Id == 0) d.HomeGuard = Reserve(d);
            var candidates = d.Members.FindAll(d.Available);
            call.Retained = d.Defenders;
            var reply = new Reply { Owner = d, Request = request };
            var refusal = atRisk ? AtlasTacticalReason.HomeThreat : candidates.Count == 0 ?
                AtlasTacticalReason.InsufficientSupport : AtlasTacticalReason.Incompatible;
            foreach (var unit in candidates)
            {
                var goal = c.Cell(unit.Pose.Position);
                float seconds = 0;
                bool redirect = continuations.TryGetValue(unit.Id, out var current);
                if (redirect && current.Request == request) continue;
                var reason = atRisk ? AtlasTacticalReason.HomeThreat
                    : redirect && current.Request.Priority.CompareTo(request.Priority) <= 0 ? AtlasTacticalReason.OtherFront
                    : !(target.History ? CanCheckSector(unit) :
                        LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, target.Mask))
                    ? AtlasTacticalReason.Incompatible
                    : unit.Id == d.HomeGuard.Id ? AtlasTacticalReason.HomeGuard
                    : request.CheckRoute(c, unit, out goal, out seconds);
                if (reason == AtlasTacticalReason.Ready && call.Kind == AtlasSupportKind.Takeover &&
                    target.History && seconds > 0 && ExposedToLethalFire(d, unit))
                    reason = AtlasTacticalReason.RouteRisk;
                var choice = d.Offer(unit, AtlasTacticalTask.Support, reason, goal, target,
                    destination: c.Center(goal), eligible: reason == AtlasTacticalReason.Ready, wave: call.RequestId,
                    travelSeconds: seconds);
                if (choice.Eligible)
                {
                    call.Available++;
                    offers.Add(new Offer { Reply = reply, Actor = unit, Option = choice, Redirect = redirect });
                }
                else if (reason == AtlasTacticalReason.HomeGuard)
                {
                    if (candidates.Count == 1) refusal = AtlasTacticalReason.InsufficientSupport;
                }
                else if (refusal == AtlasTacticalReason.Incompatible || reason == AtlasTacticalReason.TooLate)
                    refusal = reason;
            }
            reply.Row = call;
            reply.Refusal = refusal;
            return reply;
        }

        static void Accept(Offer offer)
        {
            var reply = offer.Reply;
            var call = reply.Row;
            var request = reply.Request;
            var d = reply.Owner;
            var c = d.Context;
            var actor = offer.Actor;
            var option = offer.Option;
            call.Actor = actor.Id;
            call.Phase = AtlasSupportPhase.Accepted;
            if (d.HomeGuard.Id != 0) call.Retained++;
            call.Reason = option.Reason;
            call.Ordinal = option.Ordinal;
            call.Goal = option.Goal;
            call.Origin = call.Position = actor.Pose.Position;
            call.TravelSeconds = option.TravelSeconds;
            call.EstimatedTick = ArrivalTick(c, call.TravelSeconds);
            if (!d.Assign(actor, option, call)) return;
            reply.Accepted = true;
            request.Replies.Remove(call.Seat);
            bool present = AtSite(c, call);
            request.Members.Add(new Commitment { Accepted = call, Unit = actor.Entity, Present = present });
            if (present)
            {
                call.Phase = AtlasSupportPhase.OnSite;
                request.Defended = true;
                Record(c, call, request.Threat);
            }
        }

        internal static void Record(DoctrineContext c, AtlasSupportEvent row, AtlasTacticalObservation threat)
        {
            if (c.Manager.HasBuffer<AtlasSupportEvent>(c.Match))
                c.Manager.GetBuffer<AtlasSupportEvent>(c.Match).Add(row);
            // 请求方或响应方可能刚出局。沿原席位记录结束原因，不借另一席的命令接口发令。
            var events = c.Manager.GetBuffer<AiDoctrineEvent>(c.Match);
            events.Add(new AiDoctrineEvent
            {
                Sequence = (uint)events.Length + 1, Tick = row.Tick,
                MatchTimeSeconds = row.Tick / (double)MatchState.TickRate, SeatIndex = row.Seat,
                TeamIndex = row.Team, Faction = Faction.Atlas, EventKind = AiEventKind.Support,
                ActorSimId = row.Actor, Position = row.Position, TargetCell = c.Cell(row.Site),
                Task = AtlasTacticalTask.Support, Reason = row.Reason, Role = row.Role,
                IntelMask = threat.Mask, IntelPosition = threat.Position, ObservedTick = row.ObservedTick,
                HistoricalIntel = threat.History, Route = (int)row.Phase, Wave = row.RequestId,
                Support = new AtlasSupportSummary
                {
                    Kind = row.Kind, PreviousOwner = row.PreviousOwner, ParentId = row.ParentId,
                    Needed = row.Needed, Available = row.Available, Retained = row.Retained,
                    ExpiresTick = row.ExpiresTick, EstimatedTick = row.EstimatedTick
                },
                ValidFields = AiEventFields.Location | (row.Actor == 0 ? 0 : AiEventFields.Actor)
            });
        }
    }
}
