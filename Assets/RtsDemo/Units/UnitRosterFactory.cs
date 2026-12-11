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

                Create(201, "Prime Core", Faction.Lattice, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.Experimental, core: true),
                Create(202, "Prism", Faction.Lattice, CombatDomain.Land, TacticalRole.ReconSensor, TechTier.T1, turret: false),
                Create(203, "Tangent", Faction.Lattice, CombatDomain.SeaSurface, TacticalRole.MobileRaid, TechTier.T2),
                Create(204, "Vector", Faction.Lattice, CombatDomain.Submerged, TacticalRole.AntiSub, TechTier.T3, turret: false),
                Create(205, "Apex", Faction.Lattice, CombatDomain.Air, TacticalRole.AAInterceptor, TechTier.T2),

                Create(301, "Mother-Mass", Faction.Amalgam, CombatDomain.Land, TacticalRole.DirectFrontline, TechTier.Experimental, core: true),
                Create(302, "Burrower", Faction.Amalgam, CombatDomain.Land, TacticalRole.MobileRaid, TechTier.T1, turret: false),
                Create(303, "Breaker", Faction.Amalgam, CombatDomain.SeaSurface, TacticalRole.HeavyBreacher, TechTier.T3),
                Create(304, "Feelers", Faction.Amalgam, CombatDomain.Submerged, TacticalRole.ReconSensor, TechTier.T2, turret: false),
                Create(305, "Sporewing", Faction.Amalgam, CombatDomain.Air, TacticalRole.IndirectArtillery, TechTier.T3)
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
                Add(first, "Engineer", false, new EconomyProfile { BuildPower = 1, WorkRange = 8, ReclaimRate = 6 });
                Add(first + 1, "Mass Extractor", true, new EconomyProfile { ExtractionRate = 4, MassStorage = 100 });
                Add(first + 2, "Factory", true, new EconomyProfile { BuildPower = 2, WorkRange = 12 });
                if (faction != Faction.Amalgam)
                {
                    Add(first + 3, "Generator", true, new EconomyProfile { EnergyGeneration = 12, EnergyStorage = 120 });
                    Add(first + 4, "Shield Generator", true, new EconomyProfile
                    {
                        EnergyUpkeep = 10, ShieldRadius = 8, ShieldHealth = 300,
                        ShieldRecharge = 60, ShieldCooldownTicks = 90
                    });
                }

                void Add(int id, string name, bool structure, EconomyProfile economy)
                {
                    if (units.Exists(unit => unit.UnitId == id)) return;
                    var unit = Create((ushort)id, name, faction, CombatDomain.Land, TacticalRole.DirectFrontline,
                        TechTier.T1, turret: false);
                    unit.Chassis.IsStructure = structure;
                    unit.Combat.MoveSpeed = structure ? 0 : 4;
                    unit.Combat.EnergyCost = faction == Faction.Amalgam ? 0 : unit.Combat.EnergyCost;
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
                EnergyCost = 120 * rank * rank,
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
                    Mode = id == 102 || role == TacticalRole.IndirectArtillery ? WeaponMode.Indirect : WeaponMode.Direct,
                    Range = 16, Speed = 18, Gravity = aa || torpedo ? 0 : 16, Damage = 95,
                    SplashRadius = id == 102 ? 2 : 0, TurnRate = 6, MuzzleHeight = .7f, ReloadTicks = 18
                };
            return definition;
        }
    }
}
