using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.SpaceLab
{
    public readonly struct GapSample
    {
        public readonly float Gap;
        public readonly uint Tick;
        public readonly float2 Position;
        public GapSample(float gap, uint tick, float2 position) => (Gap, Tick, Position) = (gap, tick, position);
    }

    public sealed class SpaceTrial : IDisposable
    {
        readonly World world = new("Space lab");
        readonly SystemHandle movement;
        readonly Entity match, subject, partner;
        BlobAssetReference<MapBlueprintBlob> map;
        BlobAssetReference<UnitCatalogBlob> catalog;
        readonly UnitDefinitionBlob definition, other;
        double ticks;

        public LabCase Scenario { get; }
        public LabOptions Options { get; }
        public bool Encounter => Scenario is LabCase.AirPair or LabCase.DivePair;
        public bool Spawn => Encounter && Options.HasFlag(LabOptions.Spawn);
        public string Name => definition.DisplayName.ToString();
        public ushort UnitId => definition.Identity.UnitId;
        public ushort PartnerId => other.Identity.UnitId;
        public float2? Conflict { get; }
        public float PairMargin
        {
            get
            {
                var a = Site;
                var b = PartnerSite;
                if (a.Space.Band == b.Space.Band) return math.distance(a.Center.xz, b.Center.xz) - a.Radius - b.Radius;
                if (a.Space.Band == HeightBand.Shallow) (a, b) = (b, a);
                return (b.BottomY - b.Space.ClearanceBelow) - (a.TopY + a.Space.ClearanceAbove);
            }
        }
        public MapBlueprint Terrain { get; }
        public int2 Start { get; }
        public int2 Goal { get; }
        public float2 Center(int2 cell) => ((float2)cell + .5f) * Terrain.CellSize;
        public UnitSite Site => UnitPlacement.At(ref map.Value, definition, Pose.Position);
        public UnitSite PartnerSite => UnitPlacement.At(ref map.Value, other, Partner.Position);
        public uint Tick => world.EntityManager.GetComponentData<MatchState>(match).Tick;
        public UnitPose Pose => world.EntityManager.GetComponentData<UnitPose>(subject);
        public UnitPose Partner => world.EntityManager.GetComponentData<UnitPose>(partner);
        public bool HasPartner => partner != Entity.Null;
        public bool AtGoal => math.all(Pose.Position == Center(Goal));
        public bool Finished => AtGoal || FirstHold != null || Encounter && Tick >= 1;
        public bool Running { get; set; }
        public GapSample Minimum { get; private set; }
        public GapSample PartnerMinimum { get; private set; }
        public GapSample DirectMinimum { get; private set; }
        public UnitSite DirectBlock { get; private set; }
        public uint RejectedStep { get; private set; }
        public UnitPose? FirstHold { get; private set; }
        public uint HoldTick { get; private set; }

        public bool Passable(int2 cell) => UnitPlacement.At(ref map.Value, definition, Center(cell)).Allowed;

        public readonly List<float3> Route = new();
        public readonly List<float3> PartnerRoute = new();

        public SpaceTrial(UnitCatalogAsset source, float rise = 2) : this(source, LabCase.Ramp, LabOptions.None, rise) { }

        public SpaceTrial(UnitCatalogAsset source, LabCase scenario, LabOptions options = LabOptions.None, float rise = 2)
        {
            try
            {
                Scenario = scenario;
                Options = options;
                Terrain = LabScenario.Terrain(scenario, options, rise);
                bool ramp = scenario == LabCase.Ramp;
                bool coast = scenario == LabCase.Coast;
                Start = ramp ? new int2(6, 4) : scenario == LabCase.Shoal ? new int2(1, 0) : DiveChannel.Start;
                Goal = ramp ? new int2(10, 4) : coast ? new int2(14, 1) :
                    scenario == LabCase.Shoal ? new int2(5, 0) : DiveChannel.Goal;
                // 实验目标先入场，保证起点不被新基地挤走。坡道由能实际移动的两栖工程兵通过。
                ushort[] roster = ramp ? new ushort[] { 106, 175 } : coast ? new ushort[] { 105, 121, 175 } : new ushort[] { 104, 175 };
                if (Encounter)
                {
                    bool air = scenario == LabCase.AirPair;
                    ushort first = (ushort)(air ? 105 : 104);
                    ushort second = options.HasFlag(LabOptions.Same) ? first : (ushort)(air ? 121 : 120);
                    roster = new ushort[] { first, second, 108, 175 };
                    Goal = new int2(6, 3);
                    Start = Spawn ? Goal : new int2(5, 3);
                }
                map = MapBlueprintBlob.Create(Terrain, Allocator.Persistent);
                catalog = LabScenario.Bake(source, scenario, options);
                var manager = world.EntityManager;
                manager.AddComponentData(manager.CreateEntity(), new MapBlueprintSingleton { Blueprint = map });
                manager.AddComponentData(manager.CreateEntity(), new UnitCatalogSingleton { Catalog = catalog });
                match = MatchSpawner.Start(manager, new MatchSetup
                {
                    Seats = new[] { Seat(0, Faction.Atlas, Encounter ? Goal : Start, roster),
                                    Seat(4, Faction.Lattice, new int2(Terrain.Size.x - 1, ramp ? 0 : Start.y), 201) }
                });
                using var query = manager.CreateEntityQuery(typeof(SimId));
                using var units = query.ToEntityArray(Allocator.Temp);
                foreach (var unit in units)
                {
                    uint id = manager.GetComponentData<SimId>(unit).Value;
                    if (id == 1) subject = unit;
                    if ((coast || Encounter) && id == 2) partner = unit;
                }
                definition = Definition(subject);
                if (HasPartner) other = Definition(partner);
                if (Encounter && !Spawn)
                {
                    // Same pre-order positions as LayeredOccupancyTests.MovementCrossesOnlyWithVerticalSpace.
                    Place(subject, definition, Center(Start));
                    Place(partner, other, new float2(24, 14));
                    var mover = new UnitOccupancy(definition, Pose);
                    if (mover.Sweep(ref map.Value, Center(Goal), new UnitOccupancy(other, Partner), out var point))
                        Conflict = point;
                }
                if (!Spawn) Order(subject);
                if (coast) Order(partner);
                movement = world.CreateSystem(typeof(LandCombatSystem));
                Record();
                if (!ramp && !Encounter) ProbeDirect();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        UnitDefinitionBlob Definition(Entity unit) =>
            catalog.Value.GetByIndex(world.EntityManager.GetComponentData<UnitIdentity>(unit).CatalogIndex);

        void Place(Entity unit, UnitDefinitionBlob def, float2 position)
        {
            var pose = world.EntityManager.GetComponentData<UnitPose>(unit);
            pose.Position = position;
            pose.Elevation = UnitPlacement.At(ref map.Value, def, position).Center.y;
            world.EntityManager.SetComponentData(unit, pose);
        }

        void Order(Entity unit) =>
            world.EntityManager.SetComponentData(unit, new LandOrder
            {
                HasGoal = true, GoalCell = Goal, HasDestination = !Encounter, Destination = Center(Goal)
            });

        static SeatSetup Seat(byte index, Faction faction, int2 cell, params ushort[] ids) => new()
        {
            SeatIndex = index, Faction = faction, Anchor = cell,
            Loadout = Array.ConvertAll(ids, id => new StartingUnit { UnitId = id, Count = 1 })
        };

        void Record()
        {
            uint tick = Tick;
            GapSample Track(List<float3> trail, UnitSite site, GapSample min)
            {
                trail.Add(site.Center);
                float remaining = site.AvailableBelow - site.Space.ClearanceBelow;
                return tick == 0 || remaining < min.Gap ? new GapSample(remaining, tick, site.Center.xz) : min;
            }
            Minimum = Track(Route, Site, Minimum);
            if (HasPartner) PartnerMinimum = Track(PartnerRoute, PartnerSite, PartnerMinimum);
        }

        // Counterfactual straight order, even if the planner never leaves spawn.
        // Keep sampling after rejection so the narrowest point is not lost.
        void ProbeDirect()
        {
            float2 start = Center(Start);
            float stride = definition.Combat.MoveSpeed / MatchState.TickRate;
            float distance = Center(Goal).x - start.x;
            DirectMinimum = Minimum;
            for (uint step = 1; step * stride <= distance; step++)
            {
                float2 point = start + new float2(step * stride, 0);
                var site = UnitPlacement.Sweep(ref map.Value, definition, point - new float2(stride, 0), point);
                if (!site.Allowed && RejectedStep == 0)
                {
                    DirectBlock = site;
                    RejectedStep = step;
                }
                var sample = UnitPlacement.At(ref map.Value, definition, point);
                float gap = sample.AvailableBelow - sample.Space.ClearanceBelow;
                if (gap < DirectMinimum.Gap) DirectMinimum = new GapSample(gap, step, point);
            }
        }

        void Commit()
        {
            var before = Pose;
            movement.Update(world.Unmanaged);
            if (FirstHold == null && !AtGoal && math.all(Pose.Position == before.Position))
            {
                FirstHold = Pose;
                HoldTick = Tick;
            }
            Record();
        }

        public void Step()
        {
            Running = false;
            ticks = 0;
            Commit();
        }

        public void Advance(double seconds)
        {
            if (!Running) return;
            ticks += seconds * MatchState.TickRate;
            while (ticks >= 1 && !Finished)
            {
                Commit();
                ticks--;
            }
        }

        public void Dispose()
        {
            world.Dispose();
            if (map.IsCreated) map.Dispose();
            if (catalog.IsCreated) catalog.Dispose();
        }
    }
}
