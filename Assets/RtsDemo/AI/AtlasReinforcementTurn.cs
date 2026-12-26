using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed class AtlasReinforcement
    {
        readonly DoctrineContext context;
        readonly AtlasSquadSnapshot squads;
        readonly IAtlasReinforcementPolicy policy;
        readonly Dictionary<uint, FriendlyUnit> units;
        readonly Dictionary<uint, AtlasCapability> requests = new();
        internal readonly IReadOnlyDictionary<uint, AtlasCapability> Requests;
        internal readonly List<(uint, uint, AtlasSupportOffer, AtlasCommandResult)> Decisions = new();
        internal readonly Dictionary<uint, AtlasSupportOffer> Fire = new();
        internal readonly List<(AtlasSupportOffer, AtlasFireOrder, AtlasCommandResult,
            IReadOnlyList<(uint, LandOrder, LandOrder)>)> FireReceipts = new();

        internal AtlasReinforcement(DoctrineContext context, AtlasSquadSnapshot squads,
            IAtlasReinforcementPolicy policy)
        {
            this.context = context;
            this.squads = squads;
            this.policy = policy;
            units = context.Allies.Where(u => u.Seat == squads.Seat).ToDictionary(u => u.Id);
            Requests = new ReadOnlyDictionary<uint, AtlasCapability>(requests);
        }

        bool CanFire(AtlasSquadMember member)
        {
            if (!units.TryGetValue(member.Id, out var unit)) return false;
            var definition = unit.Definition;
            var weapon = definition.Weapon;
            return definition.Identity.Faction == Faction.Atlas && weapon.Mode == WeaponMode.Indirect &&
                (weapon.TargetDomains & (CombatDomainMask.Land | CombatDomainMask.SeaSurface)) != 0;
        }

        // 撤区或重新编组时才重新确定初始火力归属。单纯调走行军权不随迁火力。
        internal void AssignFire(IEnumerable<AtlasCommandSummary> reports,
            Dictionary<uint, AtlasSupportOffer> previous, Dictionary<uint, uint> destinations,
            Dictionary<uint, List<AtlasCommandSummary>> groups)
        {
            foreach (var report in reports)
            {
                uint leader = report.Key.Leader;
                if (!squads.ByMember[leader].Members.All(CanFire)) continue;
                var owner = report.Authority.HasValue && previous.TryGetValue(leader, out var old) &&
                    groups.ContainsKey(old.Owner.Commander) ? old.Owner : (destinations[leader], squads.Revision);
                Fire.Add(leader, new AtlasSupportOffer(AtlasCapability.GroundFire, report, squads.Tick, owner));
            }
        }

        internal void Allocate(AtlasTheaterView view, Dictionary<uint, uint> destinations,
            Dictionary<uint, List<AtlasCommandSummary>> groups)
        {
            if (policy == null) return;
            var offers = Fire.Values.Where(f => f.Owner.Version != squads.Revision).ToList();
            foreach (var (region, forces) in view.Regions)
            {
                var need = policy.Request(region, forces, view.FireSquads[region.Id]);
                if (need.HasValue) requests.Add(region.Id, need.Value);
                foreach (var report in groups[region.Id])
                    if (report.Authority?.Commander == region.Id)
                        offers.Add(new AtlasSupportOffer(AtlasCapability.March, report, squads.Tick,
                            report.Authority.Value));
            }
            if (requests.Count == 0) return;

            // 所有来源从同一份调配前清单挑选，不能在本刻再次转手。
            var claimed = new HashSet<(uint Leader, AtlasCapability Capability)>();
            foreach (var (source, destination) in policy.Allocate(view, Requests))
            {
                // 预备队的行军去向由 Continue 指定，仍由总指挥直属的火力可另行委派。
                if (source == destination || !groups.ContainsKey(source) ||
                    !requests.TryGetValue(destination, out var capability) ||
                    source == 0 && capability != AtlasCapability.GroundFire)
                {
                    Decisions.Add((source, destination, null, AtlasCommandResult.InvalidTarget));
                    continue;
                }
                var direct = offers.Where(o => o.Owner.Commander == source && o.Capability == capability).ToList();
                var choice = policy.Select(source, destination, capability, direct.AsReadOnly());
                var result = Transfer(destination, choice, direct);
                Decisions.Add((source, destination, choice, result));
            }

            AtlasCommandResult Transfer(uint destination, AtlasSupportOffer choice, List<AtlasSupportOffer> direct)
            {
                if (choice == null) return AtlasCommandResult.Unavailable;
                if (!direct.Contains(choice)) return AtlasCommandResult.Stale;
                var report = choice.Report;
                uint leader = report.Key.Leader;
                var claim = (leader, choice.Capability);
                if (claimed.Contains(claim)) return AtlasCommandResult.Duplicate;
                var squad = squads.ByMember[leader];
                if (!policy.Release(destination, choice, squad)) return AtlasCommandResult.Unavailable;
                var status = Check(squad);
                if (status != AtlasCommandResult.Kept) return status;

                claimed.Add(claim);
                if (choice.Capability == AtlasCapability.March)
                {
                    groups[choice.Owner.Commander].Remove(report);
                    groups[destination].Add(report);
                    destinations[leader] = destination;
                }
                else
                    Fire[leader] = new AtlasSupportOffer(choice.Capability, report, squads.Tick,
                        (destination, squads.Revision));
                return AtlasCommandResult.Changed;
            }
        }

        AtlasCommandResult Check(AtlasSquad squad, Dictionary<uint, LandOrder> marched = null)
        {
            foreach (var member in squad.Members)
            {
                var manager = context.Manager;
                if (!units.TryGetValue(member.Id, out var unit) || !manager.Exists(unit.Entity) ||
                    manager.GetComponentData<Health>(unit.Entity).Current <= 0 ||
                    manager.HasComponent<EmbarkedState>(unit.Entity) || manager.HasComponent<FactoryEgress>(unit.Entity))
                    return AtlasCommandResult.Unavailable;
                var work = manager.HasComponent<WorkAssignment>(unit.Entity) ? context.Assignment(unit) : default;
                if (work.OrderId != 0 || work.WreckId != 0 || member.Work.OrderId != 0 || member.Work.WreckId != 0)
                    return AtlasCommandResult.Unavailable;
                var expected = marched != null && marched.TryGetValue(member.Id, out var after) ? after : member.Order;
                if (!manager.GetComponentData<LandOrder>(unit.Entity).Equals(expected))
                    return AtlasCommandResult.Stale;
            }
            return AtlasCommandResult.Kept;
        }

        internal void ExecuteFire(IReadOnlyList<AtlasCommandReceipt> marches)
        {
            if (policy == null || Fire.Count == 0) return;
            // 执行被拒也有逐员证据。指挥链每队只受理一条最终行军令。
            var marched = marches.Where(m => m.Accepted).SelectMany(m => m.Execution)
                .ToDictionary(e => e.Member, e => e.After);
            foreach (var grant in Fire.Values)
            {
                var squad = squads.ByMember[grant.Report.Key.Leader];
                bool decided = false;
                foreach (var order in policy.GroundFire(grant, squad))
                {
                    var execution = new List<(uint, LandOrder, LandOrder)>();
                    var authority = order.Authority;
                    bool valid = authority != null && authority.Capability == AtlasCapability.GroundFire &&
                        authority.Tick == grant.Tick && authority.Report.Key == grant.Report.Key &&
                        authority.Owner == grant.Owner;
                    var result = !valid ? AtlasCommandResult.Stale :
                        decided ? AtlasCommandResult.Duplicate : Execute(squad, order, marched, execution);
                    decided |= AtlasCommandReceipt.IsAccepted(result);
                    FireReceipts.Add((grant, order, result, execution.AsReadOnly()));
                }
            }
        }

        AtlasCommandResult Execute(AtlasSquad squad, AtlasFireOrder order, Dictionary<uint, LandOrder> marched,
            List<(uint, LandOrder, LandOrder)> execution)
        {
            bool change = order.Action == AtlasCommandAction.Change;
            var cell = order.Target.GetValueOrDefault();
            if (change != order.Target.HasValue || change && (math.any(cell < 0) || math.any(cell >= context.Map.Value.Size)) ||
                !change && order.Action != AtlasCommandAction.Cancel && order.Action != AtlasCommandAction.Keep)
                return AtlasCommandResult.InvalidTarget;
            var status = Check(squad, marched);
            if (status != AtlasCommandResult.Kept) return status;
            if (!change && !squad.Order.AttackGround) return AtlasCommandResult.NoMission;
            var point = context.Center(cell);
            if (change && squad.Order.AttackGround && math.all(squad.Order.GroundPosition == point))
                return AtlasCommandResult.Unchanged;

            foreach (var member in squad.Members)
            {
                var entity = units[member.Id].Entity;
                var before = context.Manager.GetComponentData<LandOrder>(entity);
                var after = before;
                if (order.Action != AtlasCommandAction.Keep)
                {
                    after.AttackGround = change;
                    after.GroundPosition = change ? point : default;
                    context.Manager.SetComponentData(entity, after);
                }
                execution.Add((member.Id, before, context.Manager.GetComponentData<LandOrder>(entity)));
            }
            return change ? AtlasCommandResult.Changed : order.Action == AtlasCommandAction.Keep
                ? AtlasCommandResult.Kept : AtlasCommandResult.Cancelled;
        }
    }
}
