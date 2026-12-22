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
        public static void Run(DoctrineContext c, HashSet<uint> busy)
        {
            bool air = false, submerged = false, ground = false;
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Structure) continue;
                air |= contact.Domain == CombatDomain.Air;
                submerged |= contact.Domain == CombatDomain.Submerged;
                ground |= contact.Domain == CombatDomain.Land;
            }
            if (!air && !ground && !submerged) return;
            Specialize(c, busy);
            // 留一条应对产线即可，避免同一架敌机让所有母厂逐轮停产改装。
            if (air) SwitchLine(c, busy, FactoryModuleKind.Air);
            else if (submerged)
            {
                if (!SwitchLine(c, busy, FactoryModuleKind.Naval))
                    SwitchLine(c, busy, FactoryModuleKind.Air, torpedo: true);
            }
            else SwitchLine(c, busy, FactoryModuleKind.Land);
            TrainShieldBuilder(c, busy);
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
                if (factory.Seat != c.Seat.SeatIndex || factory.IsSite ||
                    !factory.Definition.Identity.IsUniversalFactory ||
                    !c.Manager.GetComponentData<AtlasBuilding>(factory.Entity).IsDeployed) continue;
                var line = c.Factory(factory);
                if (torpedo && line.BaseTier < TechTier.T2) continue;
                if (line.Retooling)
                {
                    if (line.PendingRetool.TargetModule == module) return true;
                    continue;
                }
                if (!torpedo && line.ActiveModule == module) return true;
                if (busy.Contains(factory.Id) || Occupied(c, factory) || line.LastHotSwapTick != 0 &&
                    c.Tick - line.LastHotSwapTick < 15 * MatchState.TickRate) continue;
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
            busy.Add(choice.Id);
            return true;
        }

        static bool Nearby(Contact contact, FriendlyUnit unit) =>
            (contact.Echo.Mask & IntelMask.Optical) != 0 && !contact.Structure &&
            math.distancesq(unit.Pose.Position, contact.Echo.Position) <= 24 * 24;

        static void Specialize(DoctrineContext c, HashSet<uint> busy)
        {
            if (!c.Budget.HasMiningIncome || !c.Budget.Generator || c.Budget.Producers == 0) return;
            var economy = c.Observation.Economy;
            foreach (var core in c.Allies)
            {
                if (core.Seat != c.Seat.SeatIndex || core.IsSite || core.Definition.Identity.UnitId != 175 ||
                    busy.Contains(core.Id) || Active(c, core, out _) || Occupied(c, core)) continue;
                var building = c.Manager.GetComponentData<AtlasBuilding>(core.Entity);
                if (!building.IsDeployed || building.CoreForm != AtlasCoreForm.Ordinary) continue;
                bool danger = c.Observation.Contacts.Exists(t => Nearby(t, core));
                if (!danger && (economy.ActiveExtractors < c.AtlasProfile.RadarCoreMinExtractors || economy.MassGeneration <= economy.MassDemand ||
                    !c.Observation.Contacts.Exists(t => (t.Echo.Mask & IntelMask.Optical) != 0 &&
                        !t.Structure && t.Domain != CombatDomain.Submerged))) continue;
                var form = danger ? AtlasCoreForm.Fortress : AtlasCoreForm.Radar;
                var tier = core.Definition.Identity.Tier;
                float supply = economy.EnergyGeneration - AtlasBuilding.CoreGeneration(tier).y;
                if (supply < economy.EnergyDemand + AtlasBuilding.CoreUpkeep(form, tier)) continue;
                c.Commands.Work(core, WorkKind.CoreSpecialization, core.Definition, core.Pose.Position,
                    specialization: form);
                if (c.Assignment(core).OrderId == 0) continue;
                busy.Add(core.Id);
                return;
            }
        }

        static bool CanPower(DoctrineContext c, UnitDefinitionBlob def) =>
            c.Observation.Economy.EnergyGeneration >= c.Observation.Economy.EnergyDemand + def.Economy.EnergyUpkeep;

        static void TrainShieldBuilder(DoctrineContext c, HashSet<uint> busy)
        {
            if (c.Budget.Shield || Has(c, 168) || Has(c, 169) || !c.Budget.HasMiningIncome ||
                !c.Catalog.Value.TryGetById(166, out var shield) || !CanPower(c, shield) ||
                !c.Catalog.Value.TryGetById(168, out var worker)) return;
            foreach (var factory in c.Allies)
            {
                if (factory.Seat != c.Seat.SeatIndex || factory.IsSite || busy.Contains(factory.Id) ||
                    !factory.Definition.Identity.IsUniversalFactory ||
                    !c.Manager.GetComponentData<AtlasBuilding>(factory.Entity).IsDeployed ||
                    Active(c, factory, out _) || Occupied(c, factory)) continue;
                var line = c.Factory(factory);
                if (line.BaseTier < TechTier.T2 || line.ActiveOrderId != 0 || line.Retooling ||
                    !AtlasFactoryPolicy.CanLaunch(c, factory, worker) ||
                    !c.Observation.Contacts.Exists(t => Nearby(t, factory))) continue;
                if (!Site(c, factory, worker, out var exit)) exit = factory.Pose.Position;
                c.Commands.Retool(factory, worker, exit);
                busy.Add(factory.Id);
                return;
            }
        }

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
