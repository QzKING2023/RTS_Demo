using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class AtlasRosterAndUniversalFactoryTests
    {
        [Test]
        public void AtlasRosterCoversAllDomainsSevenRolesFourTiersEconomyAndValidatesDetonation()
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                using var blob = UnitCatalogBlob.Create(asset, Allocator.Persistent);
                ref var catalog = ref blob.Value;
                var atlas = new List<UnitDefinitionBlob>();
                for (int i = 0; i < catalog.Count; i++)
                {
                    var def = catalog.GetByIndex(i);
                    if (def.Identity.Faction == Faction.Atlas) atlas.Add(def);
                }

                var transports = atlas.Where(u => u.Identity.Role == TacticalRole.TransportSupport);
                Assert.That(transports.Select(u => u.Identity.UnitId), Is.EquivalentTo(new ushort[] { 129, 133, 139 }));
                var combat = atlas.Where(SeatBudget.IsCombat).ToArray();
                Assert.That(combat.Select(u => u.Identity.Domain).Distinct(),
                    Is.EquivalentTo(Enum.GetValues(typeof(CombatDomain))));
                Assert.That(combat.Select(u => u.Identity.Role).Distinct(),
                    Is.EquivalentTo(TacticalRoleRules.DirectCombatRoles));
                Assert.That(combat.Select(u => u.Identity.Tier).Distinct(),
                    Is.EquivalentTo(Enum.GetValues(typeof(TechTier))));
                Assert.That(combat.Any(u => u.Identity.Tier == TechTier.Experimental && !u.Identity.IsCommandCore), Is.True);

                Assert.That(atlas.Any(u => u.Economy.BuildPower > 0 && u.Economy.ReclaimRate > 0 && !u.Identity.IsStructure), Is.True);
                Assert.That(atlas.Any(u => u.Economy.ExtractionRate > 0 && u.Identity.IsStructure), Is.True);
                Assert.That(atlas.Any(u => u.Identity.IsUniversalFactory && u.Identity.IsStructure && u.Economy.BuildPower > 0), Is.True);
                Assert.That(atlas.Any(u => u.Economy.EnergyGeneration > 0 && u.Identity.IsStructure), Is.True);
                Assert.That(atlas.Any(u => u.Economy.ShieldHealth > 0 && u.Identity.IsStructure), Is.True);

                Assert.That(catalog.TryGetById(101, out var commander), Is.True);
                Assert.That(commander.Identity.IsCommandCore, Is.True);
                Assert.That(commander.Identity.IsStructure, Is.False);
                Assert.That(commander.Combat.MoveSpeed, Is.GreaterThan(0));
                Assert.That(commander.Economy.BuildPower, Is.GreaterThan(0));
                Assert.That(commander.Weapon.Mode, Is.Not.EqualTo(WeaponMode.None));
                Assert.That(commander.Combat.DetonationDamage, Is.GreaterThan(0));
                Assert.That(commander.Combat.DetonationRadius, Is.GreaterThan(0));

                Assert.That(catalog.TryGetById(108, out var factory), Is.True);
                Assert.That(factory.DisplayName.ToString(), Is.EqualTo("Universal Factory"));
                Assert.That(factory.Identity.IsUniversalFactory, Is.True);
                Assert.That(factory.Identity.IsStructure, Is.True);
                Assert.That(factory.Identity.Tier, Is.EqualTo(TechTier.T1));

                var invalid = Array.Find(asset.Definitions, d => d.UnitId == 101);
                float savedRadius = invalid.Combat.DetonationRadius;
                invalid.Combat.DetonationRadius = 0f;
                try
                {
                    Assert.That(() =>
                    {
                        using var bad = UnitCatalogBlob.Create(asset, Allocator.Persistent);
                    }, Throws.ArgumentException);
                }
                finally { invalid.Combat.DetonationRadius = savedRadius; }
            }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }

        [Test]
        public void AtlasCommanderMovesBuildsFightsAndDetonatesOnAssassination()
        {
            var seat0 = StreamingEconomyTests.Seat(0);
            seat0.StartingMass = 100;
            seat0.StartingEnergy = 300;
            seat0.EnergyStorageCap = 300;
            var seat1 = CombatTestWorld.Seat(4, 12, 3, 201, troops: 0);
            seat1.Loadout = new[]
            {
                new StartingUnit { UnitId = 201, Count = 1 },
                new StartingUnit { UnitId = 202, Count = 2 }
            };
            using var f = new CombatTestWorld(new[] { seat0, seat1 }, configure: a =>
            {
                if (a.UnitId == 107) { a.Combat.MassCost = 20; a.Combat.EnergyCost = 20; a.Combat.BuildTime = 1; }
                if (a.UnitId == 202) { a.Combat.MoveSpeed = 0; a.Weapon = default; a.Combat.MaxHealth = 600; }
                if (a.UnitId == 201) { a.Weapon = default; }
            });

            var commander = f.Units[0];
            var nearEnemy = f.Units[2];
            var farEnemy = f.Units[3];
            var startPos = f.Pose(0).Position;

            // Commander builds a structure while stationary in range.
            StreamingEconomyTests.AddOrder(f, 1, WorkKind.Construction, 107, startPos + new float2(0, 4));
            StreamingEconomyTests.Assign(f, 0, 1);
            f.StepEconomy(16);
            Assert.That(f.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));

            // Commander is mobile and fires at enemy units in range.
            f.Place(nearEnemy, startPos.x + 5f, startPos.y);
            f.Place(farEnemy, startPos.x + 12f, startPos.y);
            f.Manager.SetComponentData(commander, new LandOrder { HasGoal = true, GoalCell = new int2(4, 3) });
            f.Step(25);
            Assert.That(math.distance(f.Pose(0).Position, startPos), Is.GreaterThan(.2f));
            float nearHpBeforeDetonation = f.Manager.GetComponentData<Health>(nearEnemy).Current;
            Assert.That(nearHpBeforeDetonation, Is.LessThan(600f));

            // Position nearEnemy inside 7u detonation radius and farEnemy outside 7u, then kill Atlas Commander.
            var cmdPos = f.Pose(0).Position;
            f.Place(nearEnemy, cmdPos.x + 4f, cmdPos.y);
            f.Place(farEnemy, cmdPos.x + 11f, cmdPos.y);
            f.Manager.SetComponentData(nearEnemy, new Health { Current = 600f });
            f.Manager.SetComponentData(farEnemy, new Health { Current = 600f });
            f.Kill(0);
            f.Step();

            Assert.That(f.Manager.GetComponentData<Health>(nearEnemy).Current, Is.EqualTo(150f).Within(1e-3f));
            Assert.That(f.Manager.GetComponentData<Health>(farEnemy).Current, Is.EqualTo(600f).Within(1e-3f));
            Assert.That(f.Manager.GetBuffer<SeatState>(f.Match)[0].LiveCores, Is.Zero);
            Assert.That(f.State.Finished, Is.True);
            Assert.That(f.State.WinningTeam, Is.EqualTo(1));
        }

        [Test]
        public void UniversalFactoryDeploysOnLandAndSeaSurfaceRetainsBaseTierAndEnforcesModuleAndTier()
        {
            var seat0 = StreamingEconomyTests.Seat(0, 106, 108);
            seat0.StartingMass = 400;
            seat0.StartingEnergy = 1200;
            seat0.MassStorageCap = 500;
            seat0.EnergyStorageCap = 1500;
            using var f = new CombatTestWorld(new[] { seat0, StreamingEconomyTests.Seat(4) }, width: 16, height: 10,
                terrain: (x, z) => x >= 8 ? new MapCell(ElevationTier.Seabed) : new MapCell(ElevationTier.Plains),
                configure: a =>
                {
                    StreamingEconomyTests.Quiet(a);
                    if (a.UnitId == 108) { a.Combat.MassCost = 10; a.Combat.EnergyCost = 10; a.Combat.BuildTime = .1f; }
                });

            // Construct a second Universal Factory directly on SeaSurface (Seabed cell x=10, z=4 => pos 42, 18).
            var engineer = f.Units[1];
            f.Place(engineer, 30, 18); // near shoreline within work range
            f.Place(f.Units[0], 30, 14);
            var seaFactoryPos = new float2(34, 18); // x=8.5 => Seabed (WaterY = 3)
            StreamingEconomyTests.AddOrder(f, 1, WorkKind.Construction, 108, seaFactoryPos);
            StreamingEconomyTests.Assign(f, 1, 1);
            f.StepEconomy(4);
            Assert.That(f.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));

            Entity seaFactory = Entity.Null;
            using (var query = f.Manager.CreateEntityQuery(typeof(UniversalFactoryState), typeof(UnitPose)))
            using (var entities = query.ToEntityArray(Allocator.Temp))
                foreach (var e in entities)
                    if (math.distance(f.Manager.GetComponentData<UnitPose>(e).Position, seaFactoryPos) < 1f)
                        seaFactory = e;
            Assert.That(seaFactory, Is.Not.EqualTo(Entity.Null));
            Assert.That(f.Manager.GetComponentData<UnitPose>(seaFactory).Elevation, Is.EqualTo(3.6f).Within(1e-4f));
            Assert.That(f.Manager.GetComponentData<UniversalFactoryState>(seaFactory).BaseTier, Is.EqualTo(TechTier.T1));

            // Upgrade land factory (f.Units[2]) to T2, hot-swap Land -> Air -> Naval, verify BaseTier is preserved.
            var landFactory = f.Units[2];
            uint landFactoryId = f.Manager.GetComponentData<SimId>(landFactory).Value;
            var retools = f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match);
            retools.Add(new FactoryRetoolCommand
            {
                FactorySimId = landFactoryId,
                TargetModule = FactoryModuleKind.Land
            });
            retools.Add(new FactoryRetoolCommand
                { FactorySimId = landFactoryId, UpgradeBaseTier = TechTier.T2, NewOrderId = 2 });
            f.StepEconomy(180);
            var state = f.Manager.GetComponentData<UniversalFactoryState>(landFactory);
            Assert.That(state.BaseTier, Is.EqualTo(TechTier.T2));
            Assert.That(state.ActiveModule, Is.EqualTo(FactoryModuleKind.Land));

            // Attempt to build T3 unit (118) while BaseTier is T2 -> rejected.
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = landFactoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 118,
                NewOrderId = 10,
                ExitPosition = f.Pose(2).Position
            });
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<UniversalFactoryState>(landFactory).ActiveOrderId, Is.Zero);

            // Attempt to build Air unit (105) with mismatched TargetModule Land -> rejected.
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = landFactoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 105,
                NewOrderId = 11,
                ExitPosition = f.Pose(2).Position
            });
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<UniversalFactoryState>(landFactory).ActiveOrderId, Is.Zero);

            // Hot-swap Land -> Air -> Naval, confirming BaseTier stays T2 across every swap.
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = landFactoryId,
                TargetModule = FactoryModuleKind.Air
            });
            f.StepEconomy();
            state = f.Manager.GetComponentData<UniversalFactoryState>(landFactory);
            Assert.That(state.ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(state.BaseTier, Is.EqualTo(TechTier.T2));

            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = landFactoryId,
                TargetModule = FactoryModuleKind.Naval
            });
            f.StepEconomy();
            state = f.Manager.GetComponentData<UniversalFactoryState>(landFactory);
            Assert.That(state.ActiveModule, Is.EqualTo(FactoryModuleKind.Naval));
            Assert.That(state.BaseTier, Is.EqualTo(TechTier.T2));
        }

        [Test]
        public void RetoolMathMatchesAllPrdCases()
        {
            // Case 1: Same ratio over-invested (150 -> cost 100 => 100% + 50 loss)
            var over = UniversalFactoryMath.ComputeRetool(150f, 150f, 100f, 100f);
            Assert.That(over.Progress, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(over.RetainedMass, Is.EqualTo(100f).Within(1e-5f));
            Assert.That(over.RetainedEnergy, Is.EqualTo(100f).Within(1e-5f));
            Assert.That(over.LostMass, Is.EqualTo(50f).Within(1e-5f));
            Assert.That(over.LostEnergy, Is.EqualTo(50f).Within(1e-5f));

            // Case 2: Same ratio partial (60 -> cost 200 => 30%, 0 loss)
            var partial = UniversalFactoryMath.ComputeRetool(60f, 60f, 200f, 200f);
            Assert.That(partial.Progress, Is.EqualTo(.3f).Within(1e-6f));
            Assert.That(partial.RetainedMass, Is.EqualTo(60f).Within(1e-5f));
            Assert.That(partial.RetainedEnergy, Is.EqualTo(60f).Within(1e-5f));
            Assert.That(partial.LostMass, Is.Zero.Within(1e-5f));
            Assert.That(partial.LostEnergy, Is.Zero.Within(1e-5f));

            // Case 3: Different ratio bottleneck (60M / 80E -> 100M / 200E => 40%, lose 20M, retain 40M/80E)
            var bottleneck = UniversalFactoryMath.ComputeRetool(60f, 80f, 100f, 200f);
            Assert.That(bottleneck.Progress, Is.EqualTo(.4f).Within(1e-6f));
            Assert.That(bottleneck.RetainedMass, Is.EqualTo(40f).Within(1e-5f));
            Assert.That(bottleneck.RetainedEnergy, Is.EqualTo(80f).Within(1e-5f));
            Assert.That(bottleneck.LostMass, Is.EqualTo(20f).Within(1e-5f));
            Assert.That(bottleneck.LostEnergy, Is.Zero.Within(1e-5f));
        }

        [Test]
        public void EndToEndRetoolCoversOverInvestedImmediateSpawnAndPartialConversion()
        {
            var seat0 = StreamingEconomyTests.Seat(0, 108);
            seat0.StartingMass = 500;
            seat0.StartingEnergy = 500;
            seat0.MassStorageCap = 500;
            seat0.EnergyStorageCap = 500;
            using var f = new CombatTestWorld(new[] { seat0, StreamingEconomyTests.Seat(4) }, configure: a =>
            {
                StreamingEconomyTests.Quiet(a);
                if (a.UnitId == 111) { a.Combat.MassCost = 300; a.Combat.EnergyCost = 300; a.Combat.BuildTime = 2; }
                if (a.UnitId == 105) { a.Combat.MassCost = 100; a.Combat.EnergyCost = 100; a.Combat.BuildTime = 2; }
                if (a.UnitId == 112) { a.Combat.MassCost = 200; a.Combat.EnergyCost = 200; a.Combat.BuildTime = 2; }
            });

            var factory = f.Units[1];
            f.Place(f.Units[0], 6, 14);
            f.Place(factory, 14, 14);
            uint factoryId = f.Manager.GetComponentData<SimId>(factory).Value;
            var exit = new float2(18, 14);

            // Start building 111 (cost 300/300, BuildTime 2, BuildPower 2 => 1s = 30 ticks). Run 15 ticks => 50% = 150M / 150E invested.
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 111,
                NewOrderId = 1,
                ExitPosition = exit
            });
            f.StepEconomy(15);
            Assert.That(FindOrder(f, 1).InvestedMass, Is.EqualTo(150f).Within(.1f));
            Assert.That(FindOrder(f, 1).InvestedEnergy, Is.EqualTo(150f).Within(.1f));

            // Case 1: Retool 150M/150E -> 105 (cost 100M/100E, Air) => immediate same-tick spawn + 50M/50E loss, 0 extra charge.
            float massBeforeSwap = f.Economy[0].MassStored;
            float energyBeforeSwap = f.Economy[0].EnergyStored;
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Air,
                TargetUnitId = 105,
                NewOrderId = 2,
                ExitPosition = exit
            });
            f.StepEconomy(1);
            Assert.That(FindOrder(f, 1).Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(FindOrder(f, 2).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.Economy[0].TotalMassRetoolLoss, Is.EqualTo(50d).Within(.1d));
            Assert.That(f.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(50d).Within(.1d));
            Assert.That(f.Economy[0].MassStored, Is.EqualTo(massBeforeSwap).Within(1e-3f));
            Assert.That(f.Economy[0].EnergyStored, Is.EqualTo(energyBeforeSwap).Within(1e-3f));
            Assert.That(f.Manager.GetComponentData<UnitIdentity>(f.Find(f.State.NextSimId)).UnitId, Is.EqualTo(105));

            // Case 2: Stream 60M/60E into a fresh 111 (6 ticks @ 10/tick), swap to 112 (cost 200M/200E) => 30% progress, 0 additional loss.
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 111,
                NewOrderId = 3,
                ExitPosition = exit + new float2(4, 0)
            });
            f.StepEconomy(6);
            Assert.That(FindOrder(f, 3).InvestedMass, Is.EqualTo(60f).Within(.1f));

            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 112,
                NewOrderId = 4,
                ExitPosition = exit + new float2(4, 0)
            });
            // On the swap tick itself, 30% is converted + 1 tick (1/30 = 3.333%) is streamed immediately.
            f.StepEconomy(1);
            var order4 = FindOrder(f, 4);
            Assert.That(order4.Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(order4.Progress, Is.EqualTo(.3f + 1f / 30f).Within(1e-3f));
            Assert.That(f.Economy[0].TotalMassRetoolLoss, Is.EqualTo(50d).Within(.1d));
            Assert.That(f.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(50d).Within(.1d));
        }

        [Test]
        public void EndToEndRetoolCoversDifferentRatioBottleneckAndConsecutiveMultiRetools()
        {
            var seat0 = StreamingEconomyTests.Seat(0, 108);
            seat0.StartingMass = 500;
            seat0.StartingEnergy = 500;
            seat0.MassStorageCap = 500;
            seat0.EnergyStorageCap = 500;
            using var f = new CombatTestWorld(new[] { seat0, StreamingEconomyTests.Seat(4) }, configure: a =>
            {
                StreamingEconomyTests.Quiet(a);
                // Old unit 111: 120M / 160E -> at 50% (15 ticks) invested is exactly 60M / 80E.
                if (a.UnitId == 111) { a.Combat.MassCost = 120; a.Combat.EnergyCost = 160; a.Combat.BuildTime = 2; }
                // New unit 105: 100M / 200E -> 60/100=0.6 vs 80/200=0.4 => 40% progress, 20M lost, remaining 60M / 120E.
                if (a.UnitId == 105) { a.Combat.MassCost = 100; a.Combat.EnergyCost = 200; a.Combat.BuildTime = 2; }
                // Second retool target 112: 200M / 100E.
                if (a.UnitId == 112) { a.Combat.MassCost = 200; a.Combat.EnergyCost = 100; a.Combat.BuildTime = 2; }
            });

            var factory = f.Units[1];
            f.Place(f.Units[0], 6, 14);
            f.Place(factory, 14, 14);
            uint factoryId = f.Manager.GetComponentData<SimId>(factory).Value;
            var exit = new float2(18, 14);

            // Stream 60M / 80E into 111 (15 ticks).
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 111,
                NewOrderId = 1,
                ExitPosition = exit
            });
            f.StepEconomy(15);
            Assert.That(FindOrder(f, 1).InvestedMass, Is.EqualTo(60f).Within(.1f));
            Assert.That(FindOrder(f, 1).InvestedEnergy, Is.EqualTo(80f).Within(.1f));

            // Swap #1: 60M/80E -> 105 (100M/200E). Run 3 ticks: swap yields 40% (40M/80E retained, 20M lost),
            // then 3 ticks stream 3/30 = 10% => +10M / +20E, bringing current order to 50% (50M / 100E).
            float massBeforeFinish = f.Economy[0].MassStored;
            float energyBeforeFinish = f.Economy[0].EnergyStored;
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Air,
                TargetUnitId = 105,
                NewOrderId = 2,
                ExitPosition = exit
            });
            f.StepEconomy(3);
            var order2 = FindOrder(f, 2);
            Assert.That(f.Economy[0].TotalMassRetoolLoss, Is.EqualTo(20d).Within(.1d));
            Assert.That(f.Economy[0].TotalEnergyRetoolLoss, Is.Zero.Within(.1d));
            Assert.That(order2.Progress, Is.EqualTo(.5f).Within(1e-3f));
            Assert.That(order2.InvestedMass, Is.EqualTo(50f).Within(.1f));
            Assert.That(order2.InvestedEnergy, Is.EqualTo(100f).Within(.1f));
            Assert.That(massBeforeFinish - f.Economy[0].MassStored, Is.EqualTo(10f).Within(.1f));
            Assert.That(energyBeforeFinish - f.Economy[0].EnergyStored, Is.EqualTo(20f).Within(.1f));

            // Swap #2 (consecutive): only current order's 50M / 100E counts (prior 20M loss is NOT recovered).
            // Target 112 costs 200M / 100E -> min(50/200=0.25, 100/100=1.0) = 25% progress, retaining 50M / 25E, losing 75E.
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 112,
                NewOrderId = 3,
                ExitPosition = exit
            });
            float massBeforeFinal = f.Economy[0].MassStored;
            float energyBeforeFinal = f.Economy[0].EnergyStored;
            // Remaining to finish 112 from 25% is 75% => 150M / 75E over 23 ticks (ceil(0.75 * 30)).
            f.StepEconomy(25);
            Assert.That(FindOrder(f, 3).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.Economy[0].TotalMassRetoolLoss, Is.EqualTo(20d).Within(.1d));
            Assert.That(f.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(75d).Within(.1d));
            Assert.That(massBeforeFinal - f.Economy[0].MassStored, Is.EqualTo(150f).Within(.2f));
            Assert.That(energyBeforeFinal - f.Economy[0].EnergyStored, Is.EqualTo(75f).Within(.2f));
        }

        [Test]
        public void RetoolBottleneckRemainingCostMatchesExactPrdNumbersToCompletion()
        {
            var seat0 = StreamingEconomyTests.Seat(0, 108);
            seat0.StartingMass = 400;
            seat0.StartingEnergy = 400;
            seat0.MassStorageCap = 400;
            seat0.EnergyStorageCap = 400;
            using var f = new CombatTestWorld(new[] { seat0, StreamingEconomyTests.Seat(4) }, configure: a =>
            {
                StreamingEconomyTests.Quiet(a);
                if (a.UnitId == 111) { a.Combat.MassCost = 120; a.Combat.EnergyCost = 160; a.Combat.BuildTime = 2; }
                if (a.UnitId == 105) { a.Combat.MassCost = 100; a.Combat.EnergyCost = 200; a.Combat.BuildTime = 2; }
            });

            var factory = f.Units[1];
            f.Place(f.Units[0], 6, 14);
            f.Place(factory, 14, 14);
            uint factoryId = f.Manager.GetComponentData<SimId>(factory).Value;
            var exit = new float2(18, 14);

            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 111,
                NewOrderId = 1,
                ExitPosition = exit
            });
            f.StepEconomy(15); // 60M / 80E invested

            float massAtSwap = f.Economy[0].MassStored;
            float energyAtSwap = f.Economy[0].EnergyStored;
            f.Manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factoryId,
                TargetModule = FactoryModuleKind.Air,
                TargetUnitId = 105,
                NewOrderId = 2,
                ExitPosition = exit
            });
            f.StepEconomy(20); // 60% remaining = 18 ticks -> finishes
            Assert.That(FindOrder(f, 2).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.Economy[0].TotalMassRetoolLoss, Is.EqualTo(20d).Within(.1d));
            Assert.That(massAtSwap - f.Economy[0].MassStored, Is.EqualTo(60f).Within(.1f));
            Assert.That(energyAtSwap - f.Economy[0].EnergyStored, Is.EqualTo(120f).Within(.1f));
        }

        [Test]
        public void UniversalFactoryVisualsTrackGantryBadgeDigitsZoomFogCleanupAndZeroGc()
        {
            var shader = Shader.Find(SpectatorBootstrap.UnitShaderName);
            Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            using var library = new EconomyVisualMeshLibrary(material);
            var seat0 = StreamingEconomyTests.Seat(0, 108);
            seat0.StartingMass = 400;
            seat0.StartingEnergy = 800;
            seat0.MassStorageCap = 400;
            seat0.EnergyStorageCap = 800;
            using var f = new CombatTestWorld(new[] { seat0, StreamingEconomyTests.Seat(4) }, configure: a =>
            {
                StreamingEconomyTests.Quiet(a);
                if (a.UnitId == 105) { a.Combat.MassCost = 100; a.Combat.EnergyCost = 200; a.Combat.BuildTime = 2; }
            });
            try
            {
                var manager = f.Manager;
                var factory = f.Units[1];
                uint factoryId = manager.GetComponentData<SimId>(factory).Value;
                library.Attach(manager, factory, manager.GetComponentData<UnitIdentity>(factory));
                var links = manager.GetComponentData<UniversalFactoryVisualLinks>(factory);

                // Palette verification on gantry & badge meshes.
                var paletteColors = Enum.GetValues(typeof(PaletteToken)).Cast<PaletteToken>()
                    .Select(Palette.GetColor).ToHashSet();
                foreach (var entity in new[] { links.GantryLand, links.GantryAir, links.GantryNaval, links.ProgressRing, links.BadgeBg, links.LabelAir })
                    Assert.That(MeshOf(entity).colors32.All(paletteColors.Contains), Is.True);

                // Set close-up zoom (> 42% => DiegeticBadgesVisible == 1, World25DAlpha == 1).
                var zoomEntity = manager.CreateEntity(typeof(StrategicZoomSingleton));
                SetZoom(.80f);

                // The first upgrade has no gantry yet. The same ring and digits still show paid work.
                manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
                    { FactorySimId = factoryId, NewOrderId = 2, UpgradeBaseTier = TechTier.T2 });
                f.StepEconomy(90);
                f.UpdateVisuals();
                Assert.That(Opacity(links.ProgressRing), Is.Positive);
                Assert.That(Opacity(links.ProgressFill), Is.EqualTo(1f));
                Assert.That(Opacity(links.LabelAir), Is.Zero);
                Assert.That(manager.GetComponentData<MaterialMeshInfo>(links.DigitTens),
                    Is.EqualTo(MaterialMeshInfo.FromRenderMeshArrayIndices(0, EconomyVisualMeshLibrary.DigitStartIndex + 5)));
                f.StepEconomy(90);
                f.UpdateVisuals();
                Assert.That(Opacity(links.ProgressRing), Is.Zero);

                // Retool to Air module with 42% progress directly visible on state & badge.
                manager.GetBuffer<FactoryRetoolCommand>(f.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = factoryId,
                    TargetModule = FactoryModuleKind.Air,
                    TargetUnitId = 105,
                    NewOrderId = 1,
                    ExitPosition = f.Pose(1).Position + new float2(0, 4)
                });
                f.StepEconomy(1);
                var state = manager.GetComponentData<UniversalFactoryState>(factory);
                state.RetoolProgress = .42f;
                manager.SetComponentData(factory, state);
                f.UpdateVisuals();

                Assert.That(Opacity(links.GantryAir), Is.EqualTo(1f).Within(1e-5f));
                Assert.That(Opacity(links.GantryLand), Is.Zero);
                Assert.That(Opacity(links.GantryNaval), Is.Zero);
                Assert.That(Opacity(links.ProgressRing), Is.GreaterThan(0f));
                Assert.That(Opacity(links.BadgeBg), Is.EqualTo(1f));
                Assert.That(Opacity(links.LabelAir), Is.EqualTo(1f));
                Assert.That(Opacity(links.LabelLand), Is.Zero);
                Assert.That(Opacity(links.LabelNaval), Is.Zero);
                Assert.That(Opacity(links.ProgressFill), Is.EqualTo(1f));
                Assert.That(Opacity(links.DigitHundreds), Is.Zero);
                Assert.That(Opacity(links.DigitTens), Is.EqualTo(1f));
                Assert.That(Opacity(links.DigitOnes), Is.EqualTo(1f));
                Assert.That(Opacity(links.PercentGlyph), Is.EqualTo(1f));
                Assert.That(manager.GetComponentData<MaterialMeshInfo>(links.DigitTens),
                    Is.EqualTo(MaterialMeshInfo.FromRenderMeshArrayIndices(0, EconomyVisualMeshLibrary.DigitStartIndex + 4)));
                Assert.That(manager.GetComponentData<MaterialMeshInfo>(links.DigitOnes),
                    Is.EqualTo(MaterialMeshInfo.FromRenderMeshArrayIndices(0, EconomyVisualMeshLibrary.DigitStartIndex + 2)));

                // Zoom out to strategic tactical view (<= 42%): micro-badge auto-hides!
                SetZoom(.35f);
                f.UpdateVisuals();
                Assert.That(Opacity(links.BadgeBg), Is.Zero);
                Assert.That(Opacity(links.LabelAir), Is.Zero);
                Assert.That(Opacity(links.ProgressFill), Is.Zero);
                Assert.That(Opacity(links.DigitTens), Is.Zero);
                Assert.That(Opacity(links.DigitOnes), Is.Zero);
                Assert.That(Opacity(links.PercentGlyph), Is.Zero);

                // Restore close-up zoom, verify optical fog hides gantry and badge for opposing team observer.
                SetZoom(.80f);
                var observer = manager.CreateEntity(typeof(IntelObserverSingleton));
                manager.SetComponentData(observer, new IntelObserverSingleton { TeamIndex = 1 });
                manager.SetComponentData(factory, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Radar } });
                f.UpdateVisuals();
                Assert.That(Opacity(links.GantryAir), Is.Zero);
                Assert.That(Opacity(links.BadgeBg), Is.Zero);

                manager.SetComponentData(factory, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical } });
                f.UpdateVisuals();
                foreach (var layer in new[] { links.GantryAir, links.BadgeBg, links.ProgressRing, links.LabelAir,
                    links.ProgressFill, links.DigitTens, links.DigitOnes, links.PercentGlyph })
                    Assert.That(Opacity(layer), Is.Zero, "Optical contact must not reveal enemy production");

                manager.SetComponentData(observer, new IntelObserverSingleton { TeamIndex = 0 });
                f.UpdateVisuals();
                Assert.That(Opacity(links.GantryAir), Is.EqualTo(1f).Within(1e-5f));
                Assert.That(Opacity(links.BadgeBg), Is.EqualTo(1f));

                // Zero GC after warmup across EconomySystem + EconomyVisualSystem.
                f.StepEconomy(4);
                f.UpdateVisuals();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 16; i++)
                {
                    f.StepEconomy();
                    f.UpdateVisuals();
                }
                Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);

                // Death destroys all UniversalFactoryVisualLinks child layers cleanly.
                f.Kill(1);
                f.Step();
                Assert.That(manager.HasComponent<UniversalFactoryVisualLinks>(factory), Is.False);
                Assert.That(manager.HasComponent<UniversalFactoryState>(factory), Is.False);
                foreach (var child in new[]
                {
                    links.GantryLand, links.GantryAir, links.GantryNaval, links.ProgressRing, links.BadgeBg,
                    links.LabelLand, links.LabelAir, links.LabelNaval, links.ProgressFill,
                    links.DigitHundreds, links.DigitTens, links.DigitOnes, links.PercentGlyph
                })
                    Assert.That(manager.Exists(child), Is.False);

                void SetZoom(float z)
                {
                    var weights = StrategicZoomMath.ComputeWeights(z);
                    manager.SetComponentData(zoomEntity, new StrategicZoomSingleton
                    {
                        ZoomPercent = z,
                        World25DAlpha = weights.World25DAlpha,
                        TacticalIconAlpha = weights.TacticalIconAlpha,
                        DiegeticBadgesVisible = (byte)(weights.DiegeticBadgesVisible ? 1 : 0)
                    });
                }

                float Opacity(Entity layer) => manager.GetComponentData<UnitVisualParams>(layer).Value.x;
                Mesh MeshOf(Entity layer)
                {
                    var info = manager.GetComponentData<MaterialMeshInfo>(layer);
                    return manager.GetSharedComponent<RenderMeshArray>(layer).GetMesh(info);
                }
            }
            finally { Object.DestroyImmediate(material); }
        }

        private static WorkOrder FindOrder(CombatTestWorld f, uint id)
        {
            foreach (var order in f.Orders)
                if (order.Id == id) return order;
            Assert.Fail($"Order {id} not found.");
            return default;
        }
    }
}
