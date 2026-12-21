using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Units
{
    // Centers in world units. Each catalog bake owns its flight profile.
    [Serializable]
    public struct FlightProfile
    {
        public float LowOffset, MaxSlope, HighY;
        public static FlightProfile Default => new() { LowOffset = 1.5f, MaxSlope = .5f, HighY = 9 };
    }

    public struct UnitDefinitionBlob
    {
        public UnitIdentity Identity;
        public FixedString64Bytes DisplayName;
        public float ChassisRadius;
        public UnitSpace Space;
        public FlightProfile Flight;
        // 只在仿真读取的建筑副本上设置。目录本身不占用低空通道。
        public bool ReservesLowAir;
        public float3 TurretOffset;
        public UnitCombatStats Combat;
        public WeaponProfile Weapon;
        public EconomyProfile Economy;
        public float WreckageFraction;
    }

    public struct UnitCatalogSingleton : IComponentData
    {
        public BlobAssetReference<UnitCatalogBlob> Catalog;
    }

    public struct UnitCatalogBlob
    {
        private BlobArray<UnitDefinitionBlob> definitions;

        // 副炮配置由整份目录共享，不随每步仿真中的单位副本复制。
        private struct MountRange
        {
            public int Offset, Count;
            public bool ByTier;
        }
        private BlobArray<MountRange> mounts;
        private BlobArray<WeaponProfile> additionalWeapons;

        private BlobArray<int> commandCores;
        private BlobArray<int> subCores;

        public bool TryGetCommandCore(Core.Faction faction, out UnitDefinitionBlob definition) =>
            TryGetRole(ref commandCores, faction, out definition);

        public bool TryGetSubCore(Core.Faction faction, out UnitDefinitionBlob definition) =>
            TryGetRole(ref subCores, faction, out definition);

        private bool TryGetRole(ref BlobArray<int> indices, Core.Faction faction, out UnitDefinitionBlob definition)
        {
            int slot = (int)faction;
            int index = slot < indices.Length ? indices[slot] : -1;
            definition = index >= 0 ? definitions[index] : default;
            return index >= 0;
        }

        public int Count => definitions.Length;

        public UnitDefinitionBlob GetByIndex(int index) => definitions[index];

        // 炮位从 1 开始。工地、转移中的要塞和未专精的普通核心都没有可用主武器。
        public WeaponProfile GetAdditionalWeapon(in UnitDefinitionBlob unit, int index)
        {
            if (unit.Weapon.Mode == WeaponMode.None || index < 1) return default;
            var range = mounts[unit.Identity.CatalogIndex];
            if (index > range.Count) return default;
            int group = range.ByTier ? (int)unit.Identity.Tier - 1 : 0;
            if ((uint)group >= 3) return default;
            return additionalWeapons[range.Offset + group * range.Count + index - 1];
        }

        public bool TryGetById(ushort unitId, out UnitDefinitionBlob definition)
        {
            int first = 0;
            int last = definitions.Length - 1;
            while (first <= last)
            {
                int middle = first + (last - first) / 2;
                definition = definitions[middle];
                if (definition.Identity.UnitId == unitId)
                    return true;
                if (definition.Identity.UnitId < unitId)
                    first = middle + 1;
                else
                    last = middle - 1;
            }

            definition = default;
            return false;
        }

        // The caller owns the result unless it transfers ownership to a baker.
        public static BlobAssetReference<UnitCatalogBlob> Create(UnitCatalogAsset catalog, Allocator allocator,
            FlightProfile? flight = null)
        {
            if (catalog == null)
                throw new ArgumentNullException(nameof(catalog));
            if (catalog.Definitions == null || catalog.Definitions.Length == 0)
                throw new ArgumentException("The unit catalog must contain definitions.", nameof(catalog));

            var profile = flight ?? FlightProfile.Default;
            if (!math.isfinite(profile.LowOffset) || profile.LowOffset <= 0)
                throw new ArgumentException("LowOffset must be finite and positive.", nameof(flight));
            if (!math.isfinite(profile.MaxSlope) || profile.MaxSlope <= 0)
                throw new ArgumentException("MaxSlope must be finite and positive.", nameof(flight));
            if (!math.isfinite(profile.HighY))
                throw new ArgumentException("HighY must be finite.", nameof(flight));

            var sorted = (UnitDefinitionAsset[])catalog.Definitions.Clone();
            int mountCount = 0;
            for (int i = 0; i < sorted.Length; i++)
            {
                if (sorted[i] == null)
                    throw new ArgumentException($"Missing unit definition at catalog slot {i}.", nameof(catalog));
                mountCount += sorted[i].AdditionalWeapons?.Length ?? 0;
            }
            Array.Sort(sorted, (left, right) => left.UnitId.CompareTo(right.UnitId));

            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<UnitCatalogBlob>();
            var entries = builder.Allocate(ref root.definitions, sorted.Length);
            var mounts = builder.Allocate(ref root.mounts, sorted.Length);
            var additional = builder.Allocate(ref root.additionalWeapons, mountCount);
            int offsetInWeapons = 0;
            int factionCount = Enum.GetValues(typeof(Core.Faction)).Length;
            var commandCores = builder.Allocate(ref root.commandCores, factionCount);
            var subCores = builder.Allocate(ref root.subCores, factionCount);
            for (int i = 0; i < factionCount; i++)
                commandCores[i] = subCores[i] = -1;
            for (int i = 0; i < sorted.Length; i++)
            {
                var asset = sorted[i];
                if (i > 0 && sorted[i - 1].UnitId == asset.UnitId)
                    throw new ArgumentException($"Duplicate unit ID {asset.UnitId}.", nameof(catalog));
                Validate(asset);

                int faction = (int)asset.Faction;
                if (asset.Chassis.IsCommandCore && commandCores[faction] < 0) commandCores[faction] = i;
                if (asset.Chassis.NodeKind == LatticeNodeKind.SubCore && subCores[faction] < 0) subCores[faction] = i;

                byte flags = 0;
                if (asset.Chassis.IsAmphibious) flags |= UnitIdentity.AmphibiousFlag;
                if (asset.Chassis.IsSiphonCyst) flags |= UnitIdentity.SiphonCystFlag;
                if (asset.Chassis.Hover) flags |= 16;
                if (asset.Chassis.IsColonizerPod) flags |= 32;
                if (asset.Chassis.IsCommandCore)
                    flags |= UnitIdentity.CommandCoreFlag;
                if (asset.Chassis.IsStructure)
                    flags |= UnitIdentity.StructureFlag;
                if (asset.Chassis.IsUniversalFactory)
                    flags |= UnitIdentity.UniversalFactoryFlag;
                if (asset.Turret.HasTurret)
                    flags |= UnitIdentity.TurretFlag;
                Vector3 offset = asset.Turret.TurretOffset;
                var weapons = asset.AdditionalWeapons ?? Array.Empty<WeaponProfile>();
                mounts[i] = new MountRange
                {
                    Offset = offsetInWeapons, ByTier = asset.AdditionalWeaponsByTier,
                    Count = asset.AdditionalWeaponsByTier ? weapons.Length / 3 : weapons.Length
                };
                foreach (var weapon in weapons) additional[offsetInWeapons++] = BakeWeapon(asset, weapon);
                entries[i] = new UnitDefinitionBlob
                {
                    Identity = new UnitIdentity
                    {
                        UnitId = asset.UnitId, CatalogIndex = i, Faction = asset.Faction,
                        Domain = asset.Domain, Role = asset.Role, Tier = asset.Tier, Flags = flags, NodeKind = asset.Chassis.NodeKind
                    },
                    DisplayName = new FixedString64Bytes(asset.DisplayName),
                    ChassisRadius = asset.Chassis.ChassisRadius,
                    Space = asset.Space,
                    Flight = profile,
                    TurretOffset = asset.Turret.HasTurret ? new float3(offset.x, offset.y, offset.z) : default,
                    Weapon = BakeWeapon(asset, asset.Weapon), WreckageFraction = asset.WreckageFraction,
                    Combat = asset.Combat, Economy = asset.Economy
                };
            }
            return builder.CreateBlobAssetReference<UnitCatalogBlob>(allocator);
        }

        private static bool NonNegative(float4 values) => math.all(math.isfinite(values) & (values >= 0));

        private static WeaponProfile BakeWeapon(UnitDefinitionAsset asset, WeaponProfile weapon)
        {
            if (weapon.Mode != WeaponMode.None && weapon.TargetDomains == 0)
            {
                weapon.Waterborne = asset.Role == Core.TacticalRole.AntiSub;
                weapon.TargetDomains = asset.Role == Core.TacticalRole.AAInterceptor ? Core.CombatDomainMask.Air :
                    Core.CombatDomainMask.SeaSurface | (weapon.Waterborne ? Core.CombatDomainMask.Submerged : Core.CombatDomainMask.Land);
            }
            return weapon;
        }

        private static bool ValidWeapon(in WeaponProfile weapon) =>
            Enum.IsDefined(typeof(WeaponMode), weapon.Mode) &&
            (weapon.Mode == WeaponMode.None ||
             weapon.ReloadTicks > (weapon.ShortenEvenReload ? 1 : 0) &&
             math.all(math.isfinite(new float4(weapon.Range, weapon.Speed, weapon.Gravity, weapon.Damage))) &&
             math.all(math.isfinite(new float3(weapon.TurnRate, weapon.MuzzleHeight, weapon.SplashRadius))) &&
             math.isfinite(weapon.MinRange) && weapon.MinRange >= 0 && weapon.MinRange <= weapon.Range &&
             math.isfinite(weapon.HalfArcDegrees) && weapon.HalfArcDegrees >= 0 && weapon.HalfArcDegrees <= 180 &&
             weapon.Salvo >= 0 && weapon.SettleTicks >= 0 && weapon.Range > 0 &&
             (weapon.Mode == WeaponMode.Beam ? math.isfinite(weapon.EnergyPerShot) && weapon.EnergyPerShot > 0 : weapon.Speed > 0) &&
             weapon.Gravity >= 0 && weapon.Damage > 0 && weapon.TurnRate > 0 && weapon.MuzzleHeight > 0 && weapon.SplashRadius >= 0);

        private static void Validate(UnitDefinitionAsset asset)
        {
            // 退役编号只属于历史记录。旧资产不能在运行时占用或重定向这些编号。
            if (asset.UnitId is 101 or 103 or 110 or 112)
                throw new ArgumentException($"Unit {asset.UnitId} is a retired Atlas product.", nameof(asset));
            if (asset.UnitId == 0 || string.IsNullOrWhiteSpace(asset.DisplayName) ||
                !Enum.IsDefined(typeof(Core.Faction), asset.Faction) ||
                !Enum.IsDefined(typeof(Core.TacticalRole), asset.Role) ||
                !Enum.IsDefined(typeof(Core.TechTier), asset.Tier))
                throw new ArgumentException($"Unit {asset.UnitId} has an invalid or missing identity.", nameof(asset));

            var space = asset.Space;
            if ((space.ExcludedTargetBands & ~HeightBandMask.All) != 0)
                throw new ArgumentException($"Unit {asset.UnitId} has invalid ExcludedTargetBands.", nameof(asset));
            if (!math.isfinite(asset.Chassis.ChassisRadius) || asset.Chassis.ChassisRadius <= 0)
                throw new ArgumentException($"Unit {asset.UnitId} has invalid ChassisRadius.", nameof(asset));
            if (!math.isfinite(space.BodyHeight) || space.BodyHeight <= 0)
                throw new ArgumentException($"Unit {asset.UnitId} has invalid BodyHeight.", nameof(asset));
            if (!math.isfinite(space.ClearanceAbove) || space.ClearanceAbove < 0)
                throw new ArgumentException($"Unit {asset.UnitId} has invalid ClearanceAbove.", nameof(asset));
            if (!math.isfinite(space.ClearanceBelow) || space.ClearanceBelow < 0)
                throw new ArgumentException($"Unit {asset.UnitId} has invalid ClearanceBelow.", nameof(asset));
            bool compatible = asset.Domain switch
            {
                Core.CombatDomain.Land => space.Band == HeightBand.Ground,
                Core.CombatDomain.SeaSurface => space.Band == HeightBand.SeaSurface,
                Core.CombatDomain.Air => space.Band is HeightBand.LowAir or HeightBand.HighAir,
                Core.CombatDomain.Submerged => space.Band is HeightBand.Shallow or HeightBand.Deep,
                _ => false
            };
            if (!compatible)
                throw new ArgumentException($"Unit {asset.UnitId} has incompatible Domain {asset.Domain} and Band {space.Band}.", nameof(asset));

            if (!(asset.WreckageFraction >= 0 && asset.WreckageFraction <= 1) || !ValidWeapon(asset.Weapon))
                throw new ArgumentException($"Unit {asset.UnitId} has invalid weapon or wreckage data.", nameof(asset));
            var weapons = asset.AdditionalWeapons ?? Array.Empty<WeaponProfile>();
            int groups = asset.AdditionalWeaponsByTier ? 3 : 1;
            // WeaponState.Additional 使用 FixedList128Bytes，最多容纳六个独立炮位。
            if (weapons.Length % groups != 0 || weapons.Length / groups > 6)
                throw new ArgumentException($"Unit {asset.UnitId} has an invalid additional weapon count.", nameof(asset));
            foreach (var weapon in weapons)
                if (weapon.Mode is not (WeaponMode.Direct or WeaponMode.Indirect) || !ValidWeapon(weapon))
                    throw new ArgumentException($"Unit {asset.UnitId} has an invalid additional weapon.", nameof(asset));
            var economy = asset.Economy;
            if (!NonNegative(new float4(economy.BuildPower, economy.WorkRange, economy.ReclaimRate, economy.ExtractionRate)) ||
                !NonNegative(new float4(economy.EnergyGeneration, economy.MassStorage, economy.EnergyStorage, economy.EnergyUpkeep)) ||
                !NonNegative(new float4(economy.ShieldRadius, economy.ShieldHealth, economy.ShieldRecharge, economy.ShieldCooldownTicks)) ||
                (economy.ShieldHealth > 0 && (asset.Faction == Core.Faction.Amalgam ||
                    economy.ShieldRadius <= 0 || economy.EnergyUpkeep <= 0 || economy.ShieldRecharge <= 0)))
                throw new ArgumentException($"Unit {asset.UnitId} has invalid economy or shield data.", nameof(asset));

            var stats = asset.Combat;
            var required = new float2(stats.MaxHealth, stats.BuildTime);
            var costs = new float3(stats.MoveSpeed, stats.MassCost, stats.EnergyCost);
            var ranges = new float3(stats.OpticalRange, stats.RadarRange, stats.SonarRange);
            var offset = asset.Turret.TurretOffset;
            if (!math.all(math.isfinite(required) & (required > 0)) ||
                !math.all(math.isfinite(costs) & (costs >= 0)) ||
                !math.all(math.isfinite(ranges) & (ranges >= 0)) ||
                !math.isfinite(stats.DetonationDamage) || stats.DetonationDamage < 0 ||
                !math.isfinite(stats.DetonationRadius) || stats.DetonationRadius < 0 ||
                (stats.DetonationDamage > 0 && stats.DetonationRadius <= 0) ||
                (asset.Turret.HasTurret && !math.all(math.isfinite(new float3(offset.x, offset.y, offset.z)))))
                throw new ArgumentException($"Unit {asset.UnitId} has invalid chassis, turret, or combat data.", nameof(asset));
        }
    }
}
