using RtsDemo.Core;
using UnityEngine;
using System.Collections.Generic;

namespace RtsDemo.Units
{
    public static class UnitRosterFactory
    {
        // The caller owns the catalog and its definition assets.
        public static UnitCatalogAsset CreateDefaultCatalog()
        {
            var catalog = ScriptableObject.CreateInstance<UnitCatalogAsset>();
            catalog.name = "Default Unit Catalog";
            catalog.Definitions = new[]
            {
                Create(101, "Commander", Faction.Atlas, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.Experimental, core: true),
                Create(102, "Bastion", Faction.Atlas, CombatDomain.Land, TacticalRole.HeavyBreacher, TechTier.T2),
                Create(103, "Broadside", Faction.Atlas, CombatDomain.SeaSurface, TacticalRole.IndirectArtillery, TechTier.T3),
                Create(104, "Sounder", Faction.Atlas, CombatDomain.Submerged, TacticalRole.AntiSub, TechTier.T2, turret: false),
                Create(105, "Picket", Faction.Atlas, CombatDomain.Air, TacticalRole.AAInterceptor, TechTier.T1, turret: false),
                Create(111, "Linebacker", Faction.Atlas, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T1),
                Create(112, "Outrider", Faction.Atlas, CombatDomain.Land, TacticalRole.MobileRaid, TechTier.T1),
                Create(113, "Surveyor", Faction.Atlas, CombatDomain.Land, TacticalRole.ReconSensor, TechTier.T1, turret: false),
                Create(114, "Cutter", Faction.Atlas, CombatDomain.SeaSurface, TacticalRole.MobileRaid, TechTier.T1),
                Create(115, "Hammer", Faction.Atlas, CombatDomain.Land, TacticalRole.IndirectArtillery, TechTier.T2),
                Create(116, "Flakguard", Faction.Atlas, CombatDomain.Land, TacticalRole.AAInterceptor, TechTier.T2),
                Create(117, "Depthguard", Faction.Atlas, CombatDomain.SeaSurface, TacticalRole.AntiSub, TechTier.T2),
                Create(118, "Taskmaster", Faction.Atlas, CombatDomain.Land, TacticalRole.HeavyBreacher, TechTier.T3),
                Create(119, "Ironclad", Faction.Atlas, CombatDomain.SeaSurface, TacticalRole.HeavyBreacher, TechTier.T3),
                Create(120, "Undertow", Faction.Atlas, CombatDomain.Submerged, TacticalRole.AntiSub, TechTier.T3, turret: false),
                Create(121, "Osprey", Faction.Atlas, CombatDomain.Air, TacticalRole.ReconSensor, TechTier.T3, turret: false),
                Create(122, "Colossus", Faction.Atlas, CombatDomain.Land, TacticalRole.HeavyBreacher, TechTier.Experimental),

                Create(201, "Prime Core", Faction.Lattice, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.Experimental, core: true),
                Create(202, "Prism", Faction.Lattice, CombatDomain.Land, TacticalRole.ReconSensor, TechTier.T1, turret: false),
                Create(203, "Tangent", Faction.Lattice, CombatDomain.SeaSurface, TacticalRole.MobileRaid, TechTier.T2),
                Create(204, "Vector", Faction.Lattice, CombatDomain.Submerged, TacticalRole.AntiSub, TechTier.T3, turret: false),
                Create(205, "Apex", Faction.Lattice, CombatDomain.Air, TacticalRole.AAInterceptor, TechTier.T2),

                Create(211, "Sub-Core", Faction.Lattice, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T2, turret: false),
                Create(212, "Colonizer Pod", Faction.Lattice, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T2, turret: false),
                Create(213, "Lattice Relay", Faction.Lattice, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T1, turret: false),
                Create(214, "Dart", Faction.Lattice, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T1, turret: false),
                Create(215, "Secant", Faction.Lattice, CombatDomain.Land, TacticalRole.IndirectArtillery, TechTier.T2, turret: false),
                Create(216, "Fracture", Faction.Lattice, CombatDomain.Land, TacticalRole.HeavyBreacher, TechTier.T3, turret: false),
                Create(217, "Tesseract", Faction.Lattice, CombatDomain.Land, TacticalRole.HeavyBreacher, TechTier.Experimental, turret: false),

                Create(301, "Mother-Mass", Faction.Amalgam, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.Experimental, core: true),
                Create(302, "Burrower", Faction.Amalgam, CombatDomain.Land, TacticalRole.MobileRaid, TechTier.T1, turret: false),
                Create(303, "Breaker", Faction.Amalgam, CombatDomain.SeaSurface, TacticalRole.HeavyBreacher, TechTier.T3),
                Create(304, "Feelers", Faction.Amalgam, CombatDomain.Submerged, TacticalRole.ReconSensor, TechTier.T2, turret: false),
                Create(305, "Sporewing", Faction.Amalgam, CombatDomain.Air, TacticalRole.IndirectArtillery, TechTier.T3),
                Create(309, "Skysnare", Faction.Amalgam, CombatDomain.Air, TacticalRole.AAInterceptor, TechTier.T1, turret: false),
                Create(310, "Deepmaw", Faction.Amalgam, CombatDomain.Submerged, TacticalRole.AntiSub, TechTier.T2, turret: false),
                Create(311, "Lobe Guard", Faction.Amalgam, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T1, turret: false),
                Create(312, "Bloom Titan", Faction.Amalgam, CombatDomain.Land, TacticalRole.HeavyBreacher, TechTier.Experimental)
            };
            catalog.Definitions = WithEconomyDefinitions(catalog.Definitions);
            return catalog;
        }

        // Existing authored rosters can opt into the default economy units without rewriting their assets.
        public static UnitDefinitionAsset[] WithEconomyDefinitions(UnitDefinitionAsset[] authored)
        {
            var units = new List<UnitDefinitionAsset>(authored);
            foreach (Faction faction in new[] { Faction.Atlas, Faction.Lattice, Faction.Amalgam })
            {
                int first = 106 + 100 * (int)faction;
                if (faction == Faction.Amalgam)
                {
                    Add(307, "Siphon Cyst", true, new EconomyProfile { ExtractionRate = 4 });
                    continue;
                }
                Add(first, "Engineer", false, new EconomyProfile { BuildPower = 1, WorkRange = 8, ReclaimRate = 6 });
                Add(first + 1, "Mass Extractor", true, new EconomyProfile { ExtractionRate = 4, MassStorage = 100 });
                Add(first + 2, faction == Faction.Atlas ? "Universal Factory" : faction == Faction.Lattice ? "War-Gate" : "Factory", true,
                    new EconomyProfile { BuildPower = 2, WorkRange = 12 });
                Add(first + 3, "Generator", true, new EconomyProfile { EnergyGeneration = 12, EnergyStorage = 120 });
                Add(first + 4, "Shield Generator", true, new EconomyProfile
                {
                    EnergyUpkeep = 10, ShieldRadius = 8, ShieldHealth = 300,
                    ShieldRecharge = 60, ShieldCooldownTicks = 90
                });

                void Add(int id, string name, bool structure, EconomyProfile economy)
                {
                    if (units.Exists(unit => unit.UnitId == id)) return;
                    var unit = Create((ushort)id, name, faction, CombatDomain.Land, TacticalRole.DirectFrontline,
                        TechTier.T1, turret: false);
                    unit.Chassis.IsStructure = structure;
                    unit.Chassis.IsUniversalFactory = id == 108;
                    unit.Combat.MoveSpeed = structure ? 0 : 4;
                    unit.Chassis.IsSiphonCyst = id == 307;
                    if (faction == Faction.Lattice)
                    {
                        unit.Chassis.Hover = !structure;
                        unit.Chassis.NodeKind = id == 208 ? LatticeNodeKind.WarGate :
                            structure ? LatticeNodeKind.Facility : LatticeNodeKind.None;
                    }
                    unit.Weapon = default;
                    unit.Economy = economy;
                    units.Add(unit);
                }
            }
            return units.ToArray();
        }

        private static UnitDefinitionAsset Create(ushort id, string name, Faction faction, CombatDomain domain,
            TacticalRole role, TechTier tier, bool core = false, bool turret = true)
        {
            var definition = ScriptableObject.CreateInstance<UnitDefinitionAsset>();
            float rank = (byte)tier;
            bool recon = role == TacticalRole.ReconSensor;
            bool sonar = domain == CombatDomain.Submerged || role == TacticalRole.AntiSub;
            definition.name = name;
            definition.DisplayName = name;
            definition.UnitId = id;
            definition.Faction = faction;
            definition.Domain = domain;
            definition.Role = role;
            definition.Tier = tier;
            definition.Chassis = new UnitChassisConfig { ChassisRadius = core ? 1.3f : 0.45f + rank * 0.15f, IsCommandCore = core, IsStructure = id == 201 };
            definition.Turret = new UnitTurretConfig
            {
                HasTurret = turret,
                TurretOffset = turret ? new Vector3(0, 0.12f, 0.03f) : default
            };
            definition.Combat = new UnitCombatStats
            {
                MoveSpeed = id == 201 ? 0 : core ? 1.5f : domain == CombatDomain.Air ? 7f : 4f,
                MaxHealth = 140 * rank * rank,
                MassCost = 35 * rank * rank,
                EnergyCost = faction == Faction.Amalgam ? 0 : 120 * rank * rank,
                BuildTime = 6 * rank,
                OpticalRange = recon ? 18 : 10,
                RadarRange = recon || core ? 26 : 0,
                SonarRange = sonar ? 20 : 0,
                DetonationDamage = id == 101 ? 450f : 0,
                DetonationRadius = id == 101 ? 7f : 0
            };
            if (core) definition.Economy = new EconomyProfile { BuildPower = 2, WorkRange = 10 };
            bool torpedo = role == TacticalRole.AntiSub;
            bool aa = role == TacticalRole.AAInterceptor;
            if (id != 304)
                definition.Weapon = new WeaponProfile
                {
                    TargetDomains = aa ? CombatDomainMask.Air : CombatDomainMask.SeaSurface | (torpedo ? CombatDomainMask.Submerged : CombatDomainMask.Land),
                    Waterborne = torpedo,
                    Mode = id == 102 || role == TacticalRole.IndirectArtillery ? WeaponMode.Indirect : WeaponMode.Direct,
                    Range = 16, Speed = 18, Gravity = aa || torpedo ? 0 : 16, Damage = 95,
                    SplashRadius = id == 102 ? 2 : 0, TurnRate = 6, MuzzleHeight = .7f, ReloadTicks = 18
                };
            if (id == 301)
            {
                definition.Chassis.IsAmphibious = true;
                definition.Combat.MaxHealth = 560;
            }
            if (id == 312)
            {
                definition.Chassis.ChassisRadius = 2;
                definition.Combat.MoveSpeed = 2;
                definition.Combat.MaxHealth = 3360;
                definition.Weapon.Range = 22;
                definition.Weapon.Damage = 190;
                definition.Weapon.ReloadTicks = 30;
                definition.Weapon.SplashRadius = 2;
            }
            if (id >= 111 && id <= 122)
            {
                definition.Weapon.Speed = torpedo ? 22 : 32;
                definition.Weapon.Range = role == TacticalRole.IndirectArtillery ? 26 : id == 122 ? 22 : 16;
                definition.Weapon.Damage = role == TacticalRole.ReconSensor ? 25 : 45 + 25 * rank;
                definition.Weapon.ReloadTicks = role == TacticalRole.IndirectArtillery || id == 122 ? 30 : 18;
                if (role == TacticalRole.MobileRaid) definition.Combat.MoveSpeed = 6f;
                if (id == 122)
                {
                    definition.Chassis.ChassisRadius = 2f;
                    definition.Combat.MoveSpeed = 2f;
                    definition.Combat.MaxHealth *= 2f;
                    definition.Weapon.SplashRadius = 2f;
                }
            }
            if (faction == Faction.Lattice)
            {
                definition.Chassis.Hover = id is 202 or 203 or 212 or 214 or 215 or 216 or 217;
                definition.Chassis.IsColonizerPod = id == 212;
                definition.Chassis.NodeKind = id switch
                {
                    201 => LatticeNodeKind.Prime, 211 => LatticeNodeKind.SubCore,
                    213 => LatticeNodeKind.Relay, _ => LatticeNodeKind.None
                };
                if (id is 211 or 213)
                {
                    definition.Chassis.IsStructure = true;
                    definition.Combat.MoveSpeed = 0;
                }
                if (id == 211) definition.Economy = new EconomyProfile { BuildPower = 2, WorkRange = 10 };
                if (id is 211 or 212 or 213) definition.Weapon = default;
                else
                {
                    definition.Weapon.Mode = WeaponMode.Beam;
                    definition.Weapon.Gravity = 0;
                    definition.Weapon.EnergyPerShot = 5 * rank;
                    if (id == 215) definition.Weapon.Range = 26;
                    if (id == 217)
                    {
                        definition.Chassis.ChassisRadius = 2;
                        definition.Combat.MoveSpeed = 2;
                        definition.Combat.MaxHealth *= 2;
                        definition.Weapon.Damage *= 2;
                    }
                }
            }
            definition.Space = TrialSpace(id, domain, definition.Chassis.ChassisRadius);
            return definition;
        }

        // B0 trial values only. The horizontal radius seeds the initial height once, never at bake time.
        private static UnitSpace TrialSpace(ushort id, CombatDomain domain, float radius)
        {
            var band = domain switch
            {
                CombatDomain.Land => HeightBand.Ground,
                CombatDomain.SeaSurface => HeightBand.SeaSurface,
                CombatDomain.Air => id is 105 or 309 ? HeightBand.LowAir : HeightBand.HighAir,
                CombatDomain.Submerged => id is 104 or 304 ? HeightBand.Shallow : HeightBand.Deep,
                _ => HeightBand.Unspecified
            };
            return new UnitSpace
            {
                Band = band,
                BodyHeight = band switch
                {
                    HeightBand.LowAir or HeightBand.HighAir => .6f,
                    HeightBand.Shallow => .5f,
                    HeightBand.Deep => .8f,
                    _ => radius * 2
                },
                ClearanceAbove = domain is CombatDomain.Air or CombatDomain.Submerged ? .1f : 0,
                ClearanceBelow = domain is CombatDomain.Air or CombatDomain.Submerged ? .2f : 0
            };
        }
    }
}
