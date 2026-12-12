using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.SpaceLab
{
    public sealed class SpaceTrial : IDisposable
    {
        readonly World world = new("Space lab");
        readonly SystemHandle movement;
        readonly Entity match, subject;
        BlobAssetReference<MapBlueprintBlob> map;
        BlobAssetReference<UnitCatalogBlob> catalog;
        readonly UnitDefinitionBlob definition;
        double ticks;

        public MapBlueprint Terrain { get; }
        public int2 Start => new(6, 4);
        public int2 Goal => new(10, 4);
        public float2 Center(int2 cell) => ((float2)cell + .5f) * Terrain.CellSize;
        public UnitSite Site => UnitPlacement.At(ref map.Value, definition, Pose.Position);

        public uint Tick => world.EntityManager.GetComponentData<MatchState>(match).Tick;
        public UnitPose Pose => world.EntityManager.GetComponentData<UnitPose>(subject);
        public bool AtGoal => math.all(Pose.Position == Center(Goal));
        public bool Running { get; set; }

        public SpaceTrial(UnitCatalogAsset source, float rise = 2)
        {
            try
            {
                Terrain = Ramp(rise);
                map = MapBlueprintBlob.Create(Terrain, Allocator.Persistent);
                catalog = UnitCatalogBlob.Create(source, Allocator.Persistent);
                if (!catalog.Value.TryGetById(101, out definition)) throw new ArgumentException("Missing unit 101");
                var manager = world.EntityManager;
                manager.AddComponentData(manager.CreateEntity(), new MapBlueprintSingleton { Blueprint = map });
                manager.AddComponentData(manager.CreateEntity(), new UnitCatalogSingleton { Catalog = catalog });
                match = MatchSpawner.Start(manager, new MatchSetup
                {
                    Seats = new[] { Seat(0, Faction.Atlas, 101, Start),
                                    Seat(4, Faction.Lattice, 201, new int2(12, 0)) }
                });
                using var query = manager.CreateEntityQuery(typeof(SimId));
                using var units = query.ToEntityArray(Allocator.Temp);
                foreach (var unit in units)
                    if (manager.GetComponentData<UnitIdentity>(unit).UnitId == definition.Identity.UnitId) subject = unit;
                manager.SetComponentData(subject, new LandOrder
                {
                    HasGoal = true, GoalCell = Goal, HasDestination = true, Destination = Center(Goal)
                });
                movement = world.CreateSystem(typeof(LandCombatSystem));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static SeatSetup Seat(byte index, Faction faction, ushort id, int2 cell) => new()
        {
            SeatIndex = index, Faction = faction, Anchor = cell,
            Loadout = new[] { new StartingUnit { UnitId = id, Count = 1 } }
        };

        static MapBlueprint Ramp(float rise)
        {
            var size = new int2(13, 8);
            var cells = new MapCell[size.x * size.y];
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                var tier = x < 4 ? ElevationTier.Seabed : x < 5 ? ElevationTier.Shallows :
                    x < 9 ? ElevationTier.Plains : ElevationTier.Plateau;
                var ramp = x == 3 || x == 8 && z == 4 ? RampDirection.PositiveX : RampDirection.None;
                cells[z * size.x + x] = new MapCell(tier, ramp);
            }
            var heights = new MapElevations(0, 2, 3, 4, 4 + rise);
            return new MapBlueprint(size, 4, heights, MapSymmetry.MirrorX, cells, Array.Empty<int2>());
        }

        public void Step()
        {
            Running = false;
            ticks = 0;
            movement.Update(world.Unmanaged);
        }

        public void Advance(double seconds)
        {
            if (!Running) return;
            ticks += seconds * MatchState.TickRate;
            while (ticks >= 1)
            {
                movement.Update(world.Unmanaged);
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
