using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class MatchSpawner
    {
        public static Entity Start(EntityManager manager, MatchSetup setup)
        {
            using var mapQuery = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogQuery = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref mapQuery.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            ref var catalog = ref catalogQuery.GetSingleton<UnitCatalogSingleton>().Catalog.Value;
            var seats = (SeatSetup[])setup.Seats.Clone();
            Array.Sort(seats, (a,b) => a.SeatIndex.CompareTo(b.SeatIndex));
            var roster = new List<(UnitDefinitionBlob def, UnitPose pose, UnitSeatTeam owner)>();
            var states = new List<SeatState>();
            var counts = new int[2];
            float cellSize = map.CellSize;
            foreach (var seat in seats)
            {
                byte team = Palette.TeamForSeat(seat.SeatIndex);
                if (seat.OverrideTeam) team = seat.TeamIndex;
                if (team > 1 || states.Exists(s => s.SeatIndex == seat.SeatIndex))
                    throw new ArgumentException("Invalid team or duplicate seat.");
                counts[team]++;
                var state = new SeatState { SeatIndex = seat.SeatIndex, TeamIndex = team, Faction = seat.Faction };
                foreach (var entry in seat.Loadout)
                {
                    if (!catalog.TryGetById(entry.UnitId, out var def) || entry.Count < 1 ||
                        def.Identity.Faction != seat.Faction || def.Identity.IsSiphonCyst)
                        throw new ArgumentException("Invalid loadout.");
                    if (def.Identity.IsCommandCore) state.LiveCores += entry.Count;
                    for (int n = 0; n < entry.Count; n++)
                    {
                        float best = float.PositiveInfinity;
                        UnitPose pose = default;
                        var deployed = def;
                        for (int z = 0; z < map.Size.y; z++)
                        for (int x = 0; x < map.Size.x; x++)
                        {
                            int2 cell = new int2(x,z);
                            float distance = math.distancesq((float2)cell, seat.Anchor);
                            if (distance >= best) continue;
                            float2 center = ((float2)cell + .5f) * map.CellSize;
                            var site = UnitPlacement.At(ref map, def, center);
                            if (!site.Allowed) continue;
                            var placed = def;
                            if (def.Identity.Faction == Faction.Atlas && def.Identity.IsStructure)
                            {
                                var area = BuildingGrid.At(entry.UnitId, site.Center.xz, map.CellSize);
                                if (!BuildingGrid.FitsDeposit(ref map, entry.UnitId, area)) continue;
                                BuildingGrid.SetDomain(ref placed, site.Space.Band);
                            }
                            else if (AtlasBuilding.IsEngineer(entry.UnitId))
                                BuildingGrid.SetDomain(ref placed, site.Space.Band);
                            else if (def.Identity.WalksOnSeabed && site.Space.Band == HeightBand.Shallow)
                            {
                                placed.Identity.Domain = CombatDomain.Submerged;
                                placed.Space = site.Space;
                            }
                            var candidate = new UnitOccupancy(placed, site);
                            if (roster.Exists(r => candidate.Conflicts(new UnitOccupancy(r.def, r.pose), cellSize))) continue;
                            best = distance;
                            pose = candidate.Pose;
                            deployed = placed;
                        }
                        if (!math.isfinite(best)) throw new ArgumentException("Formation does not fit.");
                        roster.Add((deployed, pose,
                            new UnitSeatTeam { SeatIndex = seat.SeatIndex, TeamIndex = team }));
                    }
                }
                if (state.LiveCores < 1 || (seat.Faction == Faction.Lattice && state.LiveCores != 1))
                    throw new ArgumentException("Invalid command core count.");
                states.Add(state);
            }
            if (counts[0] != counts[1] || counts[0] < 1 || counts[0] > 4)
                throw new ArgumentException("Expected two equal teams of one to four seats.");
            if (setup is LargeMatchSetup && counts[0] != 4)
                throw new ArgumentException("Large-match production requires four seats per team.");
            var match = manager.CreateEntity(typeof(MatchState));
            TraversalProfile.Attach(manager, match, ref map, ref catalog);
            if (setup is LargeMatchSetup large)
                manager.AddComponentData(match, large.Macro);
            manager.SetComponentData(match, new MatchState { WinningTeam = -1, Seed = setup.Seed });
            var buffer = manager.AddBuffer<SeatState>(match);
            foreach (var state in states) buffer.Add(state);
            manager.AddBuffer<Projectile>(match);
            manager.AddBuffer<AtlasHandoverCommand>(match);
            manager.AddBuffer<AtlasTransportCommand>(match);
            manager.AddBuffer<AtlasCarrierCommand>(match);
            manager.AddBuffer<AtlasStrategicCommand>(match);
            manager.AddBuffer<AtlasCollateralLoss>(match);
            manager.AddBuffer<LatticeLink>(match);
            manager.AddBuffer<LaserLance>(match);
            manager.AddBuffer<DeploySubCoreCommand>(match);
            manager.AddBuffer<AmalgamFissionCommand>(match);
            manager.AddBuffer<SeatEconomy>(match);
            var ledger = manager.AddBuffer<SeatLedger>(match);
            var economies = manager.GetBuffer<SeatEconomy>(match);
            for (int i = 0; i < seats.Length; i++)
            {
                var seat = seats[i];
                ledger.Add(new SeatLedger { SeatIndex = seat.SeatIndex });
                bool energy = seat.Faction != Faction.Amalgam;
                bool atlas = seat.Faction == Faction.Atlas;
                float massCap = atlas ? 0 : seat.MassStorageCap;
                float energyCap = !atlas && energy ? seat.EnergyStorageCap : 0;
                if (atlas)
                {
                    foreach (var item in roster)
                    {
                        if (item.owner.SeatIndex != seat.SeatIndex) continue;
                        massCap += item.def.Economy.MassStorage;
                        energyCap += item.def.Economy.EnergyStorage;
                    }
                }
                economies.Add(new SeatEconomy
                {
                    SeatIndex = seat.SeatIndex, UsesEnergy = energy, MassThrottle = 1,
                    BaseMassCap = atlas ? 0 : massCap, BaseEnergyCap = atlas ? 0 : energyCap,
                    MassStorageCap = massCap, EnergyStorageCap = energyCap,
                    MassStored = seat.StartingMass, EnergyStored = energy ? seat.StartingEnergy : 0,
                    MotherMassStored = energy ? 0 : states[i].LiveCores * MotherMassRules.InitialMass
                });
            }
            manager.AddBuffer<WorkOrder>(match);
            manager.AddBuffer<FactoryRetoolCommand>(match);
            manager.AddBuffer<AtlasRelocationCommand>(match);
            using (var commands = new EntityCommandBuffer(Unity.Collections.Allocator.Temp))
            {
                uint id = 0;
                foreach (var item in roster)
                    SimulationUnitFactory.Create(commands,item.def,item.pose,item.owner,++id);
                commands.Playback(manager);
                manager.SetComponentData(match,new MatchState { WinningTeam = -1, NextSimId = id, Seed = setup.Seed });
            }
            var group = manager.World.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            if (group != null) group.Timestep = 1f / MatchState.TickRate;
            return match;
        }
    }
}
