using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Units
{
    public static class UnitRosterFactory
    {
        // The caller owns the catalog and its definition assets.
        public static UnitCatalogAsset CreateDefaultCatalog()
        {
            var catalog = ScriptableObject.CreateInstance<UnitCatalogAsset>();
            catalog.name = "Default Unit Catalog";
            var units = AtlasRoster.Create();
            units.AddRange(new[]
            {
                Create(201, "Prime Core", Faction.Lattice, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.Experimental, core: true),
                Create(202, "Prism", Faction.Lattice, CombatDomain.Land, TacticalRole.ReconSensor, TechTier.T1, turret: false),
                Create(203, "Tangent", Faction.Lattice, CombatDomain.SeaSurface, TacticalRole.MobileRaid, TechTier.T2),
                Create(204, "Vector", Faction.Lattice, CombatDomain.Submerged, TacticalRole.AntiSub, TechTier.T3, turret: false),
                Create(205, "Apex", Faction.Lattice, CombatDomain.Air, TacticalRole.AAInterceptor, TechTier.T2),

                Support(206, "Engineer", Faction.Lattice, false, new EconomyProfile { BuildPower = 1, WorkRange = 8, ReclaimRate = 6 }),
                Support(207, "Mass Extractor", Faction.Lattice, true, new EconomyProfile { ExtractionRate = 4, MassStorage = 100 }),
                Support(208, "War-Gate", Faction.Lattice, true, new EconomyProfile { BuildPower = 2, WorkRange = 12 }),
                Support(209, "Generator", Faction.Lattice, true, new EconomyProfile { EnergyGeneration = 12, EnergyStorage = 120 }),
                Support(210, "Shield Generator", Faction.Lattice, true, new EconomyProfile
                {
                    EnergyUpkeep = 10, ShieldRadius = 8, ShieldHealth = 300, ShieldRecharge = 60, ShieldCooldownTicks = 90
                }),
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
                Support(307, "Siphon Cyst", Faction.Amalgam, true, new EconomyProfile { ExtractionRate = 4 }),
                Create(309, "Skysnare", Faction.Amalgam, CombatDomain.Air, TacticalRole.AAInterceptor, TechTier.T1, turret: false),
                Create(310, "Deepmaw", Faction.Amalgam, CombatDomain.Submerged, TacticalRole.AntiSub, TechTier.T2, turret: false),
                Create(311, "Lobe Guard", Faction.Amalgam, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T1, turret: false),
                Create(312, "Bloom Titan", Faction.Amalgam, CombatDomain.Land, TacticalRole.HeavyBreacher, TechTier.Experimental)
            });
            catalog.Definitions = units.ToArray();
            return catalog;
        }

        private static UnitDefinitionAsset Support(ushort id, string name, Faction faction, bool structure, EconomyProfile economy)
        {
            var unit = Create(id, name, faction, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.T1, turret: false);
            unit.Chassis.IsStructure = structure;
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
            return unit;
        }

        // 晶格网络和融聚母群暂时沿用既有参数。阿特拉斯由 AtlasRoster 逐款定价。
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
                SonarRange = sonar ? 20 : 0
            };
            if (core) definition.Economy = new EconomyProfile { BuildPower = 2, WorkRange = 10 };
            bool torpedo = role == TacticalRole.AntiSub;
            bool aa = role == TacticalRole.AAInterceptor;
            if (id != 304)
                definition.Weapon = new WeaponProfile
                {
                    TargetDomains = aa ? CombatDomainMask.Air : CombatDomainMask.SeaSurface | (torpedo ? CombatDomainMask.Submerged : CombatDomainMask.Land),
                    Waterborne = torpedo,
                    Mode = role == TacticalRole.IndirectArtillery ? WeaponMode.Indirect : WeaponMode.Direct,
                    Range = 16, Speed = 18, Gravity = aa || torpedo ? 0 : 16, Damage = 95,
                    TurnRate = 6, MuzzleHeight = .7f, ReloadTicks = 18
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
            definition.Space = DefaultSpace(id, domain, definition.Chassis.ChassisRadius);
            return definition;
        }

        // B0 v1. The horizontal radius seeds the initial height once, never at bake time.
        private static UnitSpace DefaultSpace(ushort id, CombatDomain domain, float radius)
        {
            var band = domain switch
            {
                CombatDomain.Land => HeightBand.Ground,
                CombatDomain.SeaSurface => HeightBand.SeaSurface,
                CombatDomain.Air => id == 309 ? HeightBand.LowAir : HeightBand.HighAir,
                CombatDomain.Submerged => id == 304 ? HeightBand.Shallow : HeightBand.Deep,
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
