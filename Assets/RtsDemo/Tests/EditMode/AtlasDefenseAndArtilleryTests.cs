using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasDefenseAndArtilleryTests
    {
        static DoctrineContext Context(CombatTestWorld world, int mines, float income, float power)
        {
            var manager = world.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var c = new DoctrineContext
            {
                Manager = manager, Match = world.Match, Tick = 15, Orders = new DecisionOrders(),
                Seat = manager.GetBuffer<SeatState>(world.Match)[0],
                Map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint,
                Catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog,
                Profiles = manager.GetBuffer<TraversalProfile>(world.Match, true),
                Terrain = manager.GetBuffer<TraversalCell>(world.Match, true),
                Observation = new StrategicObservation(), Movement = new(),
                AtlasOpening = AtlasOpeningVersion.Encounters
            };
            c.Commands = new DoctrineCommands(c);
            c.Routes = new TerrainRoutes(c.Map);
            c.Observation.Influence = new StrategicInfluenceMap(c.Map.Value.Size);
            c.Observation.Economy = new SeatEconomy
            {
                UsesEnergy = true, ActiveExtractors = mines, MassGeneration = income, EnergyGeneration = power,
                MassStored = 210, EnergyStored = 720
            };
            foreach (var entity in world.Units)
            {
                if (manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex != 0) continue;
                var id = manager.GetComponentData<UnitIdentity>(entity);
                c.Allies.Add(new FriendlyUnit
                {
                    Entity = entity, Id = manager.GetComponentData<SimId>(entity).Value,
                    Definition = world.Catalog.GetByIndex(id.CatalogIndex),
                    Pose = manager.GetComponentData<UnitPose>(entity), Health = 1
                });
            }
            c.IndexObservation();
            c.Observation.Budget = new AtlasFactionDoctrine.Budget(c);
            c.Budget.Prepare();
            return c;
        }

        [Test]
        public void ZoneDefenseProtectsSeparateBaseAndMineZonesWithoutSpammingOneZone()
        {
            using var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 5, 5, 175, 107, 106, 106, 106),
                CombatTestWorld.Funded(4, 34, 5)
            }, 40, 14, deposits: new[] { new int2(21, 5) });
            w.EnableAi(17, 0);
            w.Place(w.Units[0], 22, 22);
            w.Place(w.Units[1], 86, 22);
            w.Place(w.Units[2], 30, 22);
            w.Place(w.Units[3], 30, 30);
            w.Place(w.Units[4], 66, 22);
            var c = Context(w, 2, 10, 60);
            foreach (float x in new[] { 34f, 102f })
                c.Observation.Contacts.Add(new Contact
                {
                    Echo = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(x, 22) },
                    Domain = CombatDomain.Land, Health = 100
                });
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[2]), Is.True);
            c.Tick += 15;
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[3]), Is.False);
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[4]), Is.True);
            Assert.That(w.Orders.Length, Is.EqualTo(2));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(w.Orders[i].UnitId, Is.EqualTo(145));
                Assert.That(math.distance(w.Orders[i].Position, w.Pose(i).Position), Is.LessThanOrEqualTo(18f));
            }
        }

        [Test]
        public void AreaShields166And167TriggerWithAppropriateEngineerAndPowerHeadroom()
        {
            using var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 5, 5, 175, 160, 160, 168, 169, 169),
                CombatTestWorld.Funded(4, 38, 5)
            }, 44, 14);
            w.EnableAi(17, 0);
            for (int i = 0; i < 3; i++)
            {
                w.Place(w.Units[i], 22 + 48 * i, 22);
                w.Place(w.Units[i + 3], 30 + 48 * i, 22);
            }
            var c = Context(w, 3, 14, 47);
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[3]), Is.False);
            c.Observation.Economy.EnergyGeneration = 48;
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[3]), Is.True);
            c.Observation.Economy.MassGeneration = 28;
            c.Observation.Economy.EnergyGeneration = 179;
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[4]), Is.False);
            c.Observation.Economy.EnergyGeneration = 180;
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[4]), Is.True);
            Assert.That(AtlasResponse.TryDefend(c, c.Allies[5]), Is.False);
            Assert.That(w.Orders.Length, Is.EqualTo(2));
            Assert.That(w.Orders[0].UnitId, Is.EqualTo(166));
            Assert.That(w.Orders[1].UnitId, Is.EqualTo(167));
            Assert.That(math.distance(w.Orders[0].Position, w.Pose(0).Position), Is.LessThanOrEqualTo(12f));
            Assert.That(math.distance(w.Orders[1].Position, w.Pose(1).Position), Is.LessThanOrEqualTo(20f));
        }

        [Test]
        public void LongRangeArtillery160And161RequireLegalContactWithinWeaponRange()
        {
            foreach (ushort engineer in new ushort[] { 168, 169 })
            {
                using var w = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 5, 5, 175, 108, 108, engineer, 154),
                    CombatTestWorld.Funded(4, 55, 5)
                }, 60, 16);
                w.EnableAi(17, 0);
                w.Place(w.Units[1], 14, 46);
                w.Place(w.Units[2], 38, 46);
                w.Place(w.Units[3], 34, 22);
                bool heavy = engineer == 169;
                float targetX = heavy ? 154 : 94;
                w.Place(w.Units[4], 14, 14);
                w.Place(w.Units[5], targetX, 22);
                w.StepEconomy();
                Assert.That(w.Manager.GetComponentData<TeamIntel>(w.Units[5]).Team0.Mask, Is.EqualTo(IntelMask.None));
                var c = Context(w, heavy ? 4 : 3, heavy ? 36 : 20, heavy ? 220 : 96);
                var worker = c.Allies[3];
                Assert.That(AtlasResponse.TryDefend(c, worker), Is.False);
                foreach (float x in new[] { 38f, 222f })
                {
                    c.Observation.Contacts.Clear();
                    c.Observation.Contacts.Add(new Contact
                    {
                        Echo = new IntelEcho { Mask = IntelMask.Radar, Position = new float2(x, 22) },
                        Terrain = ElevationTier.Plains
                    });
                    Assert.That(AtlasResponse.TryDefend(c, worker), Is.False);
                }
                // 只前移雷达站，敌方核心和工程师都留在原位。
                w.Place(w.Units[4], targetX - 40, 22);
                w.StepEconomy();
                var echo = w.Manager.GetComponentData<TeamIntel>(w.Units[5]).Team0;
                Assert.That(echo.Mask, Is.EqualTo(IntelMask.Radar));
                c = Context(w, heavy ? 4 : 3, heavy ? 36 : 20, heavy ? 220 : 96);
                c.Observation.Contacts.Add(new Contact { Echo = echo, Terrain = ElevationTier.Plains });
                Assert.That(AtlasResponse.TryDefend(c, c.Allies[3]), Is.True);
                Assert.That(w.Orders.Length, Is.EqualTo(1));
                var order = w.Orders[0];
                Assert.That(order.UnitId, Is.EqualTo(heavy ? 161 : 160));
                Assert.That(w.Catalog.TryGetById(order.UnitId, out var def), Is.True);
                Assert.That(math.distance(order.Position, c.Observation.Contacts[0].Echo.Position),
                    Is.InRange(def.Weapon.MinRange, def.Weapon.Range));
            }
        }

        [Test]
        public void SettleArtilleryHoldsGroundAndFiresAtInRangeOpticalAndRadarTargets()
        {
            foreach (ushort id in new ushort[] { 123, 115, 126 })
            {
                using var w = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 5, 175, id, 154),
                    CombatTestWorld.Funded(4, 36, 5, 175, 109)
                }, 42, 14);
                w.EnableAi(17, 0, 4);
                w.Place(w.Units[1], 42, 22);
                w.Place(w.Units[2], 34, 22);
                w.Place(w.Units[4], id == 123 ? 54 : 78, 22);
                w.StepEconomy();
                var c = Context(w, 0, 0, 60);
                var gun = c.Allies[1];
                var echo = w.Manager.GetComponentData<TeamIntel>(w.Units[4]).Team0;
                if (id == 123) Assert.That(echo.Mask & IntelMask.Optical, Is.EqualTo(IntelMask.Optical));
                else Assert.That(echo.Mask, Is.EqualTo(IntelMask.Radar));
                var target = new Contact { Echo = echo, Terrain = ElevationTier.Plains };
                if (id == 123) Identify(ref target, 4);
                var core = new Contact
                {
                    Echo = new IntelEcho { Mask = IntelMask.Optical, Position = w.Pose(3).Position },
                    Terrain = ElevationTier.Plains
                };
                Identify(ref core, 3);
                c.Observation.Contacts.Add(core);
                c.Observation.Contacts.Add(target);
                int settle = gun.Definition.Weapon.SettleTicks;
                w.Manager.SetComponentData(gun.Entity, new WeaponState());
                for (int tick = 0; tick < settle + 45; tick += 15)
                {
                    c.Profiles = w.Manager.GetBuffer<TraversalProfile>(w.Match, true);
                    c.Terrain = w.Manager.GetBuffer<TraversalCell>(w.Match, true);
                    AtlasFrontCombat.Run(c);
                    var order = w.Manager.GetComponentData<LandOrder>(gun.Entity);
                    Assert.That(order.HasDestination, Is.True);
                    Assert.That(order.Destination, Is.EqualTo(gun.Pose.Position));
                    w.StepEconomy(15);
                    c.Tick += 15;
                    Assert.That(w.Pose(1).Position, Is.EqualTo(gun.Pose.Position));
                }
                var state = w.Manager.GetComponentData<WeaponState>(gun.Entity);
                Assert.That(state.StillTicks, Is.GreaterThanOrEqualTo(settle));
                Assert.That(state.ShotCount, Is.Positive);

                void Identify(ref Contact contact, int index)
                {
                    var identity = w.Manager.GetComponentData<UnitIdentity>(w.Units[index]);
                    contact.Identify(c, new OpticalUnit { Identity = identity }, 100, w.Pose(index).Elevation, false);
                }
            }
        }
    }
}
