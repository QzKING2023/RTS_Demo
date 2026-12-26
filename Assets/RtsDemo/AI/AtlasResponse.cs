using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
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
            using var decision = DecisionProbe.Measure(DecisionModule.Response);
#if UNITY_EDITOR
            using var profileScope = HeadlessDiagnostics.Measure(ManagedStage.AtlasResponse);
#endif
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

        static bool CanPower(DoctrineContext c, UnitDefinitionBlob def, float margin) =>
            c.Observation.Economy.EnergyGeneration >=
            c.Observation.Economy.EnergyDemand + def.Economy.EnergyUpkeep + margin;

        static ushort SelectTierUnit(ushort first, TechTier tier, float income)
        {
            bool aa = first == 148;
            if (tier >= TechTier.T3 && income >= (aa ? 28 : 32)) return (ushort)(first + 2);
            if (tier >= TechTier.T2 && income >= (aa ? 12 : 14)) return (ushort)(first + 1);
            return first;
        }

        static bool InArtilleryRange(DoctrineContext c, UnitDefinitionBlob def, float2 site)
        {
            var weapon = def.Weapon;
            foreach (var target in c.Observation.Contacts)
            {
                var mask = target.Echo.Mask;
                if ((mask & (IntelMask.Optical | IntelMask.Radar)) == 0 ||
                    (mask & IntelMask.Optical) != 0 && target.Health <= 0 ||
                    target.Terrain < ElevationTier.Shallows) continue;
                float d = math.distancesq(site, target.Echo.Position);
                if (d < weapon.MinRange * weapon.MinRange || d > weapon.Range * weapon.Range) continue;
                if (!c.Map.Value.HeightField.IsCreated) return true;
                var placement = UnitPlacement.At(ref c.Map.Value, def, site);
                if (placement.Allowed && AtlasFrontCombat.CanShoot(c, def,
                    new UnitOccupancy(def, placement).Pose, target)) return true;
            }
            return false;
        }

        public static bool TryDefend(DoctrineContext c, FriendlyUnit worker)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Defend);
#if UNITY_EDITOR
            using var profileScope = HeadlessDiagnostics.Measure(ManagedStage.AtlasResponse);
#endif
            var e = c.Observation.Economy;
            var tier = worker.Definition.Identity.Tier;
            var here = worker.Pose.Position;
            bool proactive = c.AtlasProfile.ProactiveBaseDefense;
            bool strategic = e.ActiveExtractors >= 3 && !e.MassStalled && !e.EnergyStalled;
            if (c.Observation.Contacts.Count == 0 && !proactive && (!strategic || tier < TechTier.T2)) return false;
            bool advanced = false;
            var defenses = new List<(ushort id, float2 position)>();
            var anchors = new List<FriendlyUnit>();
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != worker.Seat || unit.Health <= 0) continue;
                ushort id = unit.Definition.Identity.UnitId;
                if (id is >= 145 and <= 167)
                {
                    if (!unit.IsSite && !c.Manager.GetComponentData<AtlasBuilding>(unit.Entity).IsDeployed) continue;
                    defenses.Add((id, unit.Pose.Position));
                }
                if (unit.IsSite || id is not (107 or 108 or 175 or 160 or 161) ||
                    !c.Manager.GetComponentData<AtlasBuilding>(unit.Entity).IsDeployed) continue;
                advanced |= id is 160 or 161 || id == 108 && c.Factory(unit).BaseTier >= TechTier.T2;
                if (math.distancesq(here, unit.Pose.Position) <= 28 * 28) anchors.Add(unit);
            }
            // 有实体的工地已随己方建筑计入，只补上尚未落地的工单。
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            bool colossus = false;
            foreach (int index in c.Orders.Active)
            {
                var order = orders[index];
                if (order.SeatIndex != worker.Seat || order.Kind != WorkKind.Construction ||
                    order.Status > WorkStatus.Paused) continue;
                colossus |= order.UnitId == 122 && order.Status == WorkStatus.Active;
                if (order.SiteId == 0 && order.UnitId is >= 145 and <= 167)
                    defenses.Add((order.UnitId, order.Position));
            }

            bool distant = false;
            bool missileThreat = false;
            var zones = new List<(ushort first, float2 point)>();
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Health <= 0) continue;
                ushort enemyId = contact.Optical.Identity.UnitId;
                missileThreat |= AtlasStrategicRules.IsMissileSilo(enemyId) ||
                    AtlasStrategicRules.IsNuclearSubmarine(enemyId);
                if (contact.Structure) continue;
                ushort first = contact.Domain switch
                {
                    CombatDomain.Air => 148,
                    CombatDomain.Land => 145,
                    CombatDomain.SeaSurface or CombatDomain.Submerged => 151,
                    _ => 0
                };
                if (first == 0) continue;
                bool local = false;
                foreach (var anchor in anchors)
                {
                    if (anchor.Definition.Identity.UnitId is 160 or 161 || !Nearby(contact, anchor)) continue;
                    local = true;
                    var key = (first, anchor.Pose.Position);
                    if (!zones.Contains(key)) zones.Add(key);
                }
                if (!local && Nearby(contact, worker))
                {
                    local = true;
                    if (!zones.Contains((first, here))) zones.Add((first, here));
                }
                distant |= !local && contact.Domain != CombatDomain.Submerged;
            }

            zones.Sort((a, b) => math.distancesq(here, a.point).CompareTo(math.distancesq(here, b.point)));
            foreach (var zone in zones)
                if (CounterSite(zone.first, zone.point, zone.first == 145 ? 6 : zone.first == 148 ? 4 : 3) ||
                    zone.first == 151 && CounterSite(157, zone.point, 2)) return true;

            if (strategic && tier >= TechTier.T2 && c.Observation.Contacts.Count != 0)
            {
                float reach = worker.Definition.Economy.WorkRange;
                if (tier >= TechTier.T3 && e.ActiveExtractors >= 4 && e.MassGeneration >= 36 &&
                    e.EnergyGeneration >= 220 && (!colossus || e.MassGeneration >= 55) &&
                    !Has(c, 161) && Build(161, here, reach, 24)) return true;
                if (e.MassGeneration >= 20 && e.EnergyGeneration >= 96 && c.Budget.Producers >= 2 &&
                    !Has(c, 160) && Build(160, here, reach, 12)) return true;
            }

            if (strategic && tier >= TechTier.T2 &&
                (missileThreat || advanced && e.ActiveExtractors >= 4 && e.MassGeneration >= 24))
            {
                int antiMissiles = 0;
                foreach (var item in defenses)
                    if (item.id is 164 or 165) antiMissiles++;
                foreach (var anchor in anchors)
                {
                    if (antiMissiles >= 2) break;
                    ushort id = anchor.Definition.Identity.UnitId;
                    if (id != 175 && (id != 108 || c.Factory(anchor).BaseTier < TechTier.T2)) continue;
                    var point = anchor.Pose.Position;
                    if (defenses.Exists(d => d.id is 164 or 165 &&
                        math.distancesq(d.position, point) <=
                            AtlasStrategicRules.DefenseRadiusOf(d.id) * AtlasStrategicRules.DefenseRadiusOf(d.id)))
                        continue;
                    if (tier >= TechTier.T3 && e.MassGeneration >= 36 && e.EnergyGeneration >= 180 &&
                        Build(165, point, AtlasStrategicRules.StrategicDefenseRadius, 24)) return true;
                    if (Build(164, point, AtlasStrategicRules.TacticalDefenseRadius, 12)) return true;
                }
            }

            bool reactive = zones.Count > 0 && e.ActiveExtractors >= 2;
            if (tier >= TechTier.T2 && (reactive || strategic && (advanced || proactive)))
            {
                int shields = 0;
                foreach (var item in defenses)
                    if (item.id is 166 or 167) shields++;
                foreach (var anchor in anchors)
                {
                    if (shields >= 2) break;
                    ushort id = anchor.Definition.Identity.UnitId;
                    if (id == 107 || !reactive && id == 108 && c.Factory(anchor).BaseTier < TechTier.T2) continue;
                    var point = anchor.Pose.Position;
                    if (defenses.Exists(d => d.id is 166 or 167 &&
                        math.distancesq(d.position, point) <= (d.id == 166 ? 144 : 400))) continue;
                    if (tier >= TechTier.T3 && e.MassGeneration >= 28 && !defenses.Exists(d => d.id == 167) &&
                        Build(167, point, 20, 36)) return true;
                    if (e.MassGeneration >= 14 && !defenses.Exists(d => d.id == 166) &&
                        Build(166, point, 12, 12)) return true;
                }
            }
            if (strategic && tier >= TechTier.T2 && advanced &&
                e.ActiveExtractors >= 4 && e.MassGeneration >= 28 && e.EnergyGeneration >= 140 &&
                !defenses.Exists(d => d.id is 162 or 163))
            {
                float reach = worker.Definition.Economy.WorkRange;
                if (tier >= TechTier.T3 && e.MassGeneration >= 48 && e.EnergyGeneration >= 240 &&
                    Build(163, here, reach, 24)) return true;
                if (Build(162, here, reach, 12)) return true;
            }
            if (zones.Count == 0 && distant && CounterSite(154, here, 2)) return true;
            return proactive && e.ActiveExtractors >= 2 && anchors.Count > 0 &&
                (CounterSite(145, anchors[0].Pose.Position, 6) || CounterSite(154, here, 2));

            bool CounterSite(ushort first, float2 zone, int maximum)
            {
                bool sensor = first >= 154;
                int cap = sensor ? 2 : math.min(maximum, math.max(1, e.ActiveExtractors));
                int localCap = !sensor && tier >= TechTier.T2 && e.ActiveExtractors >= 3 &&
                    (proactive || c.AtlasProfile.Archetype == AtlasProfileMode.Defense) ? 2 : 1;
                int total = 0, local = 0;
                foreach (var item in defenses)
                {
                    if (item.id < first || item.id > first + 2) continue;
                    if (++total >= cap) return false;
                    if (math.distancesq(item.position, zone) <= 18 * 18 && ++local >= localCap) return false;
                }
                ushort id = SelectTierUnit(first, tier, e.MassGeneration);
                while (id > first && c.Catalog.Value.TryGetById(id, out var def) && !CanPower(c, def, 0)) id--;
                return Build(id, zone, 18, 0, sensor ? first : 0);
            }

            bool Build(ushort id, float2 zone, float radius, float margin, int sensor = 0)
            {
                if (!c.Catalog.Value.TryGetById(id, out var def) || !CanPower(c, def, margin) ||
                    !c.Budget.CanFund(worker, def, WorkKind.Construction)) return false;
                bool Covers(float2 point)
                {
                    if (math.distancesq(point, zone) > radius * radius) return false;
                    if (id is 160 or 161) return InArtilleryRange(c, def, point);
                    if (sensor != 0)
                        foreach (var item in defenses)
                            if (item.id >= sensor && item.id <= sensor + 2 &&
                                math.distancesq(item.position, point) < 24 * 24) return false;
                    return true;
                }

                if (!Site(c, worker, def, out var site) ||
                    !Covers(site) && !EdgeSite(c, worker, def, Covers, out site))
                {
                    if (id >= 154 || math.distancesq(here, zone) <= radius * radius) return false;
                    var approach = c.Routes.Resolve(c, worker, c.Cell(zone));
                    if (!c.Routes.CanReach(c, worker, approach)) return false;
                    c.Commands.Move(worker, approach, AiObjectiveKind.Defend);
                    return true;
                }
                c.Commands.Move(worker, c.Cell(here), AiObjectiveKind.Defend, here);
                c.Commands.Work(worker, WorkKind.Construction, def, site);
                return c.Assignment(worker).OrderId != 0;
            }
        }

        // 默认选址未覆盖目标时，在工程师施工范围内再找一个符合射程或覆盖要求的位置。
        static bool EdgeSite(DoctrineContext c, FriendlyUnit worker, UnitDefinitionBlob def,
            System.Func<float2, bool> covers, out float2 site)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.DefenseSite);
            var stats = decision.counter;
            float size = c.Map.Value.CellSize;
            float range = worker.Definition.Economy.WorkRange;
            var origin = BuildingGrid.At(def.Identity.UnitId, worker.Pose.Position, size);
            int radius = (int)math.ceil(range * 3 / size);
            for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                var area = new BuildingFootprint(origin.Min + new int2(x, y), origin.Side);
                site = area.Center(size);
                stats?.Candidate();
                if (!(math.distancesq(site, worker.Pose.Position) <= range * range)) { stats?.Reject(DecisionReject.Range); continue; }
                if (!covers(site)) { stats?.Reject(DecisionReject.NoCoverage); continue; }
                if (!c.Free(def, site)) { stats?.Reject(DecisionReject.Blocked); continue; }
                if (!TrafficScore(c, def.Identity.UnitId, area, out _, out _)) { stats?.Reject(DecisionReject.Traffic); continue; }
                if (!PreservesExits(c, def, site)) { stats?.Reject(DecisionReject.Exit); continue; }
                return true;
            }
            site = default;
            return false;
        }
    }
}
