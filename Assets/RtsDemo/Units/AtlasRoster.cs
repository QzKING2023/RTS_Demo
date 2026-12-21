using System.Collections.Generic;
using RtsDemo.Core;
using UnityEngine;
using static RtsDemo.Core.TacticalRole;
using static RtsDemo.Core.TechTier;
using static RtsDemo.Units.HeightBand;

namespace RtsDemo.Units
{
    internal static class AtlasRoster
    {
        // 造价按物质、能量、总工作量排列。升阶与专精沿用同一编号，由实体记录已完成的阶梯。
        // 机动单位在生命值后依次列出移速、半径、全高、光学范围。建筑的占地由建筑网格判定。
        internal static List<UnitDefinitionAsset> Create()
        {
            var units = Products();
            foreach (var unit in units) AtlasWeapons.Configure(unit);
            return units;
        }

        private static List<UnitDefinitionAsset> Products() => new()
        {
            Product(102, "Bastion", T2, Ground, DirectFrontline, 600, 2160, 180, 1600, 4, 0.85f, 1.6f, 21),
            Product(104, "Sounder", T2, Shallow, MobileRaid, 750, 2700, 225, 1500, 7, 0.85f, 0.5f, 18, sonar: 32),
            Product(105, "Picket", T1, LowAir, AAInterceptor, 120, 400, 20, 100, 16, 0.55f, 0.6f, 20),
            Engineer(106, "Amphibious Engineer", T1, 35, 120, 6, 140, 1),
            Building(107, "Mass Extractor", T1, 36, 120, 6, 350, 0.6f, 10,
                economy: new EconomyProfile { BuildPower = 2, ExtractionRate = 4, MassStorage = 100 }),
            Building(108, "Universal Factory", T1, 90, 300, 15, 1000, 2, 10,
                economy: new EconomyProfile { BuildPower = 2 }),
            Building(109, "Generator", T1, 35, 120, 6, 280, 0.6f, 10,
                economy: new EconomyProfile { EnergyGeneration = 12, EnergyStorage = 120 }),
            Product(111, "Linebacker", T1, Ground, DirectFrontline, 120, 400, 20, 280, 5, 0.6f, 1.2f, 18),
            Product(113, "Surveyor", T1, Ground, ReconSensor, 60, 200, 10, 70, 8, 0.4f, 0.9f, 30),
            Product(114, "Cutter", T1, SeaSurface, DirectFrontline, 180, 600, 30, 480, 6, 0.9f, 1.4f, 20, sonar: 26),
            Product(115, "Hammer", T2, Ground, IndirectArtillery, 750, 2700, 225, 800, 3.5f, 0.9f, 1.8f, 16),
            Product(116, "Flakguard", T2, Ground, AAInterceptor, 450, 1620, 135, 950, 4.5f, 0.75f, 1.7f, 21),
            Product(117, "Depthguard", T2, SeaSurface, DirectFrontline, 900, 3240, 270, 2800, 5.5f, 1.2f, 1.8f, 24, radar: 60, sonar: 36),
            Product(118, "Taskmaster", T3, Ground, HeavyBreacher, 2160, 7200, 1200, 8500, 2, 1.45f, 4, 22),
            Product(119, "Ironclad", T3, SeaSurface, HeavyBreacher, 6480, 21600, 3600, 30000, 3, 2.3f, 2.8f, 30),
            Product(120, "Undertow", T3, Deep, MobileRaid, 2700, 9000, 1500, 6600, 7.5f, 1.1f, 0.8f, 24, sonar: 44),
            Product(121, "Osprey", T3, HighAir, ReconSensor, 1080, 3600, 600, 1320, 20, 0.9f, 0.9f, 60, radar: 110),
            Product(122, "Colossus", Experimental, Ground, HeavyBreacher, 43200, 144000, 24000, 180000, 1.6f, 4, 8, 32),

            Product(123, "Lobber", T1, Ground, IndirectArtillery, 150, 500, 25, 140, 4, 0.65f, 1.3f, 14),
            Product(124, "Skipper", T1, Ground, AAInterceptor, 90, 300, 15, 175, 5.5f, 0.55f, 1.2f, 18),
            Product(125, "Vanguard", T3, Ground, DirectFrontline, 2160, 7200, 1200, 6400, 3.5f, 1.15f, 2.2f, 24),
            Product(126, "Anvil", T3, Ground, IndirectArtillery, 2700, 9000, 1500, 3200, 2.8f, 1.25f, 2.5f, 18),
            Product(127, "Canopy", T3, Ground, AAInterceptor, 1620, 5400, 900, 3800, 3.8f, 1, 2.1f, 24),

            Product(128, "Light Bomber", T1, LowAir, MobileRaid, 150, 500, 25, 120, 10, 0.75f, 0.8f, 18),
            Product(129, "Light Transport", T1, LowAir, DirectFrontline, 150, 500, 25, 180, 10, 0.9f, 1.1f, 16),
            Product(130, "Scout Plane", T1, LowAir, ReconSensor, 60, 200, 10, 55, 15, 0.45f, 0.5f, 42),
            Product(131, "Fighter", T2, HighAir, AAInterceptor, 600, 2160, 180, 560, 19, 0.75f, 0.8f, 24),
            Product(132, "Tactical Bomber", T2, HighAir, MobileRaid, 750, 2700, 225, 680, 12, 1, 1, 21),
            Product(133, "Transport", T2, LowAir, DirectFrontline, 900, 3240, 270, 1200, 11, 1.25f, 1.4f, 19),
            Product(134, "Advanced Scout Plane", T2, HighAir, ReconSensor, 300, 1080, 90, 320, 17, 0.7f, 0.7f, 50, radar: 80),
            Product(135, "Gunship", T2, LowAir, MobileRaid, 750, 2700, 225, 480, 8, 0.95f, 1.1f, 21),
            Product(136, "Torpedo Bomber", T2, LowAir, AntiSub, 750, 2700, 225, 620, 13, 0.95f, 0.9f, 22),
            Product(137, "Air Superiority Fighter", T3, HighAir, AAInterceptor, 2160, 7200, 1200, 2300, 22, 0.95f, 1, 28),
            Product(138, "Strategic Bomber", T3, HighAir, MobileRaid, 2700, 9000, 1500, 2700, 13, 1.35f, 1.3f, 24),
            Product(139, "Heavy Transport", T3, LowAir, DirectFrontline, 3240, 10800, 1800, 4800, 12, 1.65f, 1.8f, 22),
            Product(140, "Heavy Gunship", T3, LowAir, MobileRaid, 2700, 9000, 1500, 1950, 9, 1.2f, 1.4f, 25),
            Product(141, "Heavy Torpedo Bomber", T3, LowAir, AntiSub, 2700, 9000, 1500, 2550, 15, 1.2f, 1.1f, 26),

            Product(142, "Heavy Destroyer", T3, SeaSurface, DirectFrontline, 3240, 10800, 1800, 12000, 5, 1.6f, 2.2f, 28, radar: 84, sonar: 48),
            Product(143, "Aircraft Carrier", T2, SeaSurface, AAInterceptor, 1350, 4860, 405, 3400, 4, 1.7f, 2, 30),
            Product(144, "Heavy Aircraft Carrier", T3, SeaSurface, AAInterceptor, 4860, 16200, 2700, 15000, 3.5f, 2.1f, 2.5f, 36),

            Building(145, "T1 Point Defense", T1, 120, 400, 20, 540, 1.3f, 18),
            Building(146, "T2 Point Defense", T2, 600, 2160, 90, 2700, 1.3f, 22),
            Building(147, "T3 Point Defense", T3, 2160, 7200, 450, 10800, 2, 26),
            Building(148, "T1 Air Defense", T1, 90, 300, 15, 320, 0.6f, 20, AAInterceptor),
            Building(149, "T2 Air Defense", T2, 450, 1620, 75, 1600, 1.3f, 24, AAInterceptor),
            Building(150, "T3 Air Defense", T3, 1620, 5400, 350, 6400, 1.3f, 28, AAInterceptor),
            Building(151, "T1 Torpedo Tower", T1, 120, 400, 20, 440, 1.3f, 16, AntiSub),
            Building(152, "T2 Torpedo Tower", T2, 600, 2160, 90, 2200, 1.3f, 20, AntiSub),
            Building(153, "T3 Torpedo Tower", T3, 2160, 7200, 450, 8800, 2, 24, AntiSub),
            Building(154, "T1 Radar Station", T1, 60, 200, 10, 180, 0.6f, 14, ReconSensor),
            Building(155, "T2 Radar Station", T2, 300, 1080, 45, 900, 1.3f, 18, ReconSensor),
            Building(156, "T3 Radar Station", T3, 1080, 3600, 200, 3600, 1.3f, 22, ReconSensor),
            Building(157, "T1 Sonar Station", T1, 60, 200, 10, 180, 0.6f, 14, ReconSensor),
            Building(158, "T2 Sonar Station", T2, 300, 1080, 45, 900, 1.3f, 18, ReconSensor),
            Building(159, "T3 Sonar Station", T3, 1080, 3600, 200, 3600, 1.3f, 22, ReconSensor),

            Building(160, "Long Range Artillery", T2, 1800, 6480, 270, 2400, 2, 10, IndirectArtillery),
            Building(161, "Heavy Long Range Artillery", T3, 12960, 43200, 1800, 9600, 3.3f, 10, IndirectArtillery),
            Building(162, "Tactical Missile Silo", T2, 1200, 4320, 180, 1800, 2, 10, IndirectArtillery),
            Building(163, "Strategic Nuclear Silo", T3, 15120, 50400, 2100, 9000, 3.3f, 10, IndirectArtillery),
            Building(164, "T2 Missile Defense", T2, 900, 3240, 135, 1500, 1.3f, 10, AAInterceptor),
            Building(165, "T3 Missile Defense", T3, 4320, 14400, 900, 6000, 2, 10, AAInterceptor),
            Building(166, "T2 Area Shield", T2, 1200, 4320, 180, 1200, 1.3f, 10),
            Building(167, "T3 Area Shield", T3, 4320, 14400, 900, 4800, 2, 10),

            Engineer(168, "T2 Amphibious Engineer", T2, 200, 720, 60, 350, 3),
            Engineer(169, "T3 Amphibious Engineer", T3, 720, 2400, 400, 840, 10),
            Building(170, "T2 Generator", T2, 210, 720, 36, 840, 1.3f, 10,
                economy: new EconomyProfile { EnergyGeneration = 72, EnergyStorage = 240 }),
            Building(171, "T3 Generator", T3, 720, 2430, 120, 2520, 2, 10,
                economy: new EconomyProfile { EnergyGeneration = 243, EnergyStorage = 480 }),
            Building(172, "Mass Storage", T1, 30, 100, 5, 140, 0.6f, 10,
                economy: new EconomyProfile { BuildPower = 2, MassStorage = 300 }),
            Building(173, "Energy Storage", T1, 30, 100, 5, 140, 0.6f, 10,
                economy: new EconomyProfile { BuildPower = 2, EnergyStorage = 1200 }),
            Building(174, "Mass Fabricator", T3, 480, 1620, 80, 1680, 1.3f, 10,
                economy: new EconomyProfile { EnergyUpkeep = 243 }),
            Building(175, "Core Base", T1, 360, 1200, 60, 3200, 3.3f, 18,
                economy: new EconomyProfile { BuildPower = 2, MassStorage = 210, EnergyStorage = 720 }),
        };

        private static UnitDefinitionAsset Engineer(ushort id, string name, TechTier tier,
            int mass, int energy, int work, int health, int power)
        {
            var unit = Product(id, name, tier, Ground, DirectFrontline, mass, energy, work, health, 4, .6f, 1.2f, 10);
            unit.Chassis.IsAmphibious = true;
            unit.Economy = new EconomyProfile { BuildPower = power, WorkRange = 8, ReclaimRate = 6 };
            return unit;
        }

        private static UnitDefinitionAsset Building(ushort id, string name, TechTier tier,
            int mass, int energy, int work, int health, float radius, int optical,
            TacticalRole role = DirectFrontline, EconomyProfile economy = default)
        {
            var unit = Product(id, name, tier, Ground, role, mass, energy, work, health, 0, radius, radius * 2, optical);
            unit.Chassis.IsStructure = true;
            unit.Chassis.IsUniversalFactory = id == 108;
            unit.Chassis.IsCommandCore = id == 175;
            unit.Economy = economy;
            return unit;
        }

        private static UnitDefinitionAsset Product(ushort id, string name, TechTier tier, HeightBand band,
            TacticalRole role, int mass, int energy, int work, int health, float speed, float radius, float height,
            int optical, int radar = 0, int sonar = 0)
        {
            var unit = ScriptableObject.CreateInstance<UnitDefinitionAsset>();
            unit.UnitId = id;
            unit.name = unit.DisplayName = name;
            unit.Faction = Faction.Atlas;
            unit.Domain = band switch
            {
                Ground => CombatDomain.Land,
                SeaSurface => CombatDomain.SeaSurface,
                LowAir or HighAir => CombatDomain.Air,
                Shallow or Deep => CombatDomain.Submerged,
                _ => throw new System.ArgumentOutOfRangeException(nameof(band))
            };
            unit.Tier = tier;
            unit.Role = role;
            unit.Chassis.ChassisRadius = radius;
            bool clearance = unit.Domain is CombatDomain.Air or CombatDomain.Submerged;
            unit.Space = new UnitSpace
            {
                Band = band, BodyHeight = height,
                ClearanceAbove = clearance ? .1f : 0, ClearanceBelow = clearance ? .2f : 0
            };
            unit.Combat = new UnitCombatStats
            {
                MassCost = mass, EnergyCost = energy, BuildTime = work, MaxHealth = health,
                MoveSpeed = speed, OpticalRange = optical, RadarRange = radar, SonarRange = sonar
            };
            unit.Weapon = PrimaryWeapon(id);
            if (unit.Weapon.Mode != WeaponMode.None && band is Ground or SeaSurface)
                unit.Turret = new UnitTurretConfig { HasTurret = true, TurretOffset = new Vector3(0, .12f, .03f) };
            return unit;
        }

        // 仅保留原有单武器接口能表达的主炮或鱼雷。新增兵种、多武器和专属动作由战斗规格接入。
        private const CombatDomainMask Surface = CombatDomainMask.Land | CombatDomainMask.SeaSurface;
        private const CombatDomainMask Water = CombatDomainMask.SeaSurface | CombatDomainMask.Submerged;

        private static WeaponProfile PrimaryWeapon(ushort id) => id switch
        {
            102 => Shot(Surface, 19, 46, 240, 36, 110),
            104 => Shot(Water, 18, 30, 600, 90, 75),
            105 => Shot(CombatDomainMask.Air, 16, 80, 30, 12, 150),
            111 => Shot(Surface, 16, 40, 40, 30, 150),
            114 => Shot(Surface, 18, 42, 60, 30, 75),
            115 => Shot(Surface, 48, 34, 540, 108, 55, 2.2f, 16),
            116 => Shot(CombatDomainMask.Air, 24, 80, 78, 9, 210, 1.5f),
            // 单武器目录沿用驱逐舰原有的反潜职责，舰炮与防空并行留给战斗规格。
            117 => Shot(CombatDomainMask.Submerged, 20, 30, 440, 60, 60),
            118 => Shot(Surface, 36, 38, 3600, 150, 45),
            119 => Shot(Surface, 46, 80, 6400, 60, 25),
            120 => Shot(Water, 24, 38, 2600, 90, 60),
            122 => Shot(Surface, 56, 60, 1800, 72, 36),
            _ => default
        };

        private static WeaponProfile Shot(CombatDomainMask targets, int range, int speed, int damage,
            int reloadTicks, int turnDegrees, float splashRadius = 0, float gravity = 0) => new()
        {
            Mode = gravity > 0 ? WeaponMode.Indirect : WeaponMode.Direct,
            Waterborne = (targets & CombatDomainMask.Submerged) != 0, TargetDomains = targets,
            Range = range, Speed = speed, Damage = damage, ReloadTicks = reloadTicks,
            TurnRate = turnDegrees * Mathf.Deg2Rad, MuzzleHeight = .7f, SplashRadius = splashRadius, Gravity = gravity
        };
    }
}
