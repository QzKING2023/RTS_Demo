using System;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal sealed class CombatTestWorld : IDisposable
    {
        readonly World world = new World("Land combat EditMode");
        readonly SystemHandle system;
        readonly BlobAssetReference<MapBlueprintBlob> map;
        readonly BlobAssetReference<UnitCatalogBlob> catalog;
        public EntityManager Manager => world.EntityManager;
        public Entity Match { get; }
        public MatchState State => Manager.GetComponentData<MatchState>(Match);
        public Entity[] Units { get; }
        public CombatTestWorld(SeatSetup[] seats, int width = 16, int height = 8,
            Func<int,int,MapCell> terrain = null, Action<UnitDefinitionAsset> configure = null, int padding = 0)
        {
            var cells = new MapCell[width*height];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = terrain?.Invoke(i%width,i/width) ?? new MapCell(ElevationTier.Plains);
            map = MapBlueprintBlob.Create(new MapBlueprint(new int2(width,height),4,2,3,MapSymmetry.MirrorX,
                cells,Array.Empty<int2>()),Allocator.Persistent);
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            foreach (var definition in asset.Definitions) configure?.Invoke(definition);
            catalog = UnitCatalogBlob.Create(asset,Allocator.Persistent);
            UnitVisualTestWorld.DestroyCatalog(asset);
            for (int i = 0; i < padding; i++) Manager.CreateEntity();
            Manager.AddComponentData(Manager.CreateEntity(),new MapBlueprintSingleton { Blueprint = map });
            Manager.AddComponentData(Manager.CreateEntity(),new UnitCatalogSingleton { Catalog = catalog });
            Match = MatchSpawner.Start(Manager,new MatchSetup { Seats = seats });
            using var query = Manager.CreateEntityQuery(typeof(SimId));
            using var roots = query.ToEntityArray(Allocator.Temp);
            Units = roots.ToArray().OrderBy(e => Manager.GetComponentData<SimId>(e).Value).ToArray();
            system = world.CreateSystem(typeof(LandCombatSystem));
        }
        public static SeatSetup Seat(byte index,int x,int z,ushort core = 101,int cores = 1,int troops = 1)
        {
            var loadout = new[] { new StartingUnit { UnitId = core, Count = cores },
                new StartingUnit { UnitId = (ushort)(core+1), Count = troops } };
            return new SeatSetup { SeatIndex = index, Faction = (Faction)(core/100-1), Anchor = new int2(x,z),
                Loadout = troops == 0 ? new[]{loadout[0]} : loadout };
        }
        public void Step(int count = 1)
        {
            for (int i = 0; i < count; i++) system.Update(world.Unmanaged);
        }
        public UnitPose Pose(int i) => Manager.GetComponentData<UnitPose>(Units[i]);
        public void Kill(int i) => Manager.SetComponentData(Units[i],new Health());
        public void Dispose()
        {
            world.Dispose();
            map.Dispose();
            catalog.Dispose();
        }
    }
}
