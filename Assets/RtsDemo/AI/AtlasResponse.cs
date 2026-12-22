using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.AI.DoctrinePlanning;

namespace RtsDemo.AI
{
    internal static class AtlasResponse
    {
        public static void Run(DoctrineContext c, HashSet<uint> busy, bool canRespond)
        {
            var memory = c.Observation.Influence;
            bool hasAir = false, hasLand = false;
            int defenders = 0;
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite || unit.Health <= 0) continue;
                if (unit.Definition.Identity.Role == TacticalRole.AAInterceptor) defenders++;
                if (!AtlasFactoryPolicy.Deployed(c, unit)) continue;
                var line = c.Factory(unit);
                hasAir |= line.ActiveModule == FactoryModuleKind.Air;
                hasLand |= line.ActiveModule == FactoryModuleKind.Land;
                bool known = memory.FactoryModuleSwitches.TryGetValue(unit.Id, out var last);
                if (!known || last.module != line.ActiveModule || line.Retooling)
                    memory.FactoryModuleSwitches[unit.Id] = (line.ActiveModule,
                        known || line.Retooling ? c.Tick : line.LastHotSwapTick);
            }

            bool air = false, submerged = false, ground = false, localGround = false;
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Structure) continue;
                air |= contact.Domain == CombatDomain.Air;
                submerged |= contact.Domain == CombatDomain.Submerged;
                if (contact.Domain != CombatDomain.Land) continue;
                ground = true;
                if (!hasLand && !localGround)
                    localGround = c.Allies.Exists(u => u.Seat == c.Seat.SeatIndex && !u.IsSite &&
                        (u.Definition.Identity.IsCommandCore || u.Definition.Identity.IsUniversalFactory) && Nearby(contact, u));
            }
            if (air) memory.LastAirThreatTick = c.Tick;
            if (!canRespond || !air && !ground && !submerged) return;
            Specialize(c, busy);
            if (air)
            {
                if (!hasAir && defenders < 2) SwitchLine(c, busy, FactoryModuleKind.Air);
            }
            else if (submerged)
            {
                if (!SwitchLine(c, busy, FactoryModuleKind.Naval))
                    SwitchLine(c, busy, FactoryModuleKind.Air, torpedo: true);
            }
            else if (!hasLand && localGround && c.Tick - memory.LastAirThreatTick >= 15 * MatchState.TickRate)
                SwitchLine(c, busy, FactoryModuleKind.Land);
        }

        static bool Occupied(DoctrineContext c, FriendlyUnit actor)
        {
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                if (command.FactorySimId == actor.Id) return true;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            uint assignment = c.Assignment(actor).OrderId;
            foreach (int index in c.Orders.Active)
            {
                var job = orders[index];
                if (job.SeatIndex == actor.Seat && job.ProducerId == actor.Id && job.IsAtlasLineWork &&
                    job.Status <= WorkStatus.Paused && job.Id != assignment) return true;
            }
            return false;
        }

        static ushort Counter(FactoryModuleKind module, TechTier tier, bool torpedo)
        {
            if (torpedo) return (ushort)(tier == TechTier.T2 ? 136 : 141);
            return module switch
            {
                FactoryModuleKind.Land => (ushort)(tier == TechTier.T1 ? 111 : tier == TechTier.T2 ? 102 : 118),
                FactoryModuleKind.Air => (ushort)(tier == TechTier.T1 ? 105 : tier == TechTier.T2 ? 131 : 137),
                _ => (ushort)(tier == TechTier.T1 ? 114 : tier == TechTier.T2 ? 117 : 142)
            };
        }

        static bool SwitchLine(DoctrineContext c, HashSet<uint> busy, FactoryModuleKind module,
            bool torpedo = false)
        {
            FriendlyUnit choice = default;
            UnitDefinitionBlob product = default;
            foreach (var factory in c.Allies)
            {
                if (!AtlasFactoryPolicy.Deployed(c, factory)) continue;
                var line = c.Factory(factory);
                if (torpedo && line.BaseTier < TechTier.T2) continue;
                if (line.Retooling)
                {
                    if (line.PendingRetool.TargetModule == module) return true;
                    continue;
                }
                if (!torpedo && line.ActiveModule == module) return true;
                c.Observation.Influence.FactoryModuleSwitches.TryGetValue(factory.Id, out var last);
                if (busy.Contains(factory.Id) || Occupied(c, factory) ||
                    last.tick != 0 && c.Tick - last.tick < 35 * MatchState.TickRate) continue;
                ushort id = Counter(module, line.BaseTier, torpedo);
                if (!c.Catalog.Value.TryGetById(id, out var def) || !AtlasFactoryPolicy.CanLaunch(c, factory, def))
                    continue;
                if (Active(c, factory, out var job))
                {
                    if (job.UnitId == id) return true;
                    if (module == FactoryModuleKind.Land || choice.Id != 0 || job.Kind != WorkKind.Production || job.Status != WorkStatus.Active ||
                        job.Progress >= .25f || AtlasBuilding.IsEngineer(job.UnitId) || job.UnitId == 122 ||
                        line.ActiveModule == module) continue;
                }
                else if (line.ActiveOrderId != 0) continue;
                choice = factory;
                product = def;
            }
            if (choice.Id == 0) return false;
            if (!Site(c, choice, product, out var exit)) exit = choice.Pose.Position;
            c.Commands.Retool(choice, product, exit);
            c.Observation.Influence.FactoryModuleSwitches[choice.Id] = (c.Factory(choice).ActiveModule, c.Tick);
            busy.Add(choice.Id);
            return true;
        }

        static bool Nearby(Contact contact, FriendlyUnit unit) =>
            (contact.Echo.Mask & IntelMask.Optical) != 0 && !contact.Structure &&
            math.distancesq(unit.Pose.Position, contact.Echo.Position) <= 24 * 24;

        static void Specialize(DoctrineContext c, HashSet<uint> busy)
        {
            var economy = c.Observation.Economy;
            var profile = c.AtlasProfile;
            bool prefersRadar = profile.Archetype == AtlasProfileMode.Defense ||
                !profile.SeededFactories && profile.Archetype == AtlasProfileMode.Standard ||
                (profile.SearchOrderSeed & 1u) != 0;
            bool radar = prefersRadar && c.Budget.Generator && c.Budget.Producers >= 2 &&
                economy.ActiveExtractors >= profile.RadarCoreMinExtractors &&
                economy.EnergyGeneration >= economy.EnergyDemand + 24f;
            foreach (var core in c.Allies)
            {
                if (core.Seat != c.Seat.SeatIndex || core.IsSite || core.Definition.Identity.UnitId != 175 ||
                    busy.Contains(core.Id) || Active(c, core, out _) || Occupied(c, core)) continue;
                var building = c.Manager.GetComponentData<AtlasBuilding>(core.Entity);
                if (!building.IsDeployed || building.CoreForm != AtlasCoreForm.Ordinary) continue;
                bool danger = c.Observation.Contacts.Exists(t => Nearby(t, core));
                if (!danger && !radar) continue;
                var form = danger ? AtlasCoreForm.Fortress : AtlasCoreForm.Radar;
                var tier = core.Definition.Identity.Tier;
                if (!danger && economy.EnergyGeneration - AtlasBuilding.CoreGeneration(tier).y <
                    economy.EnergyDemand + AtlasBuilding.CoreUpkeep(form, tier)) continue;
                c.Commands.Work(core, WorkKind.CoreSpecialization, core.Definition, core.Pose.Position,
                    specialization: form);
                if (c.Assignment(core).OrderId == 0) continue;
                busy.Add(core.Id);
                return;
            }
        }

        static bool CanPower(DoctrineContext c, UnitDefinitionBlob def) =>
            c.Observation.Economy.EnergyGeneration >= c.Observation.Economy.EnergyDemand + def.Economy.EnergyUpkeep;

        public static bool TryDefend(DoctrineContext c, FriendlyUnit worker)
        {
            bool air = false, ground = false, sea = false, distant = false;
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Structure) continue;
                if (!Nearby(contact, worker))
                {
                    distant |= contact.Domain != CombatDomain.Submerged;
                    continue;
                }
                air |= contact.Domain == CombatDomain.Air;
                ground |= contact.Domain == CombatDomain.Land;
                sea |= contact.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged;
            }
            if (air && Build(148) || ground && Build(145) || sea && (Build(151) || Build(157))) return true;
            if ((air || ground || sea) && !c.Budget.Shield && Build(166)) return true;
            if (distant && Build(154)) return true;
            return c.AtlasProfile.ProactiveBaseDefense && c.Observation.Economy.ActiveExtractors >= 2 &&
                (Build(145) || Build(154));

            bool Build(ushort id)
            {
                if (Has(c, id) || !c.Catalog.Value.TryGetById(id, out var def) ||
                    worker.Definition.Identity.Tier < def.Identity.Tier || !CanPower(c, def) ||
                    !c.Budget.CanFund(worker, def, WorkKind.Construction) || !Site(c, worker, def, out var site))
                    return false;
                c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
                c.Commands.Work(worker, WorkKind.Construction, def, site);
                return true;
            }
        }
    }
}
