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
        readonly SystemHandle system, economy, topology;
        readonly BlobAssetReference<MapBlueprintBlob> map;
        readonly BlobAssetReference<UnitCatalogBlob> catalog;
        public MapBlueprint Definition { get; }
        public ref MapBlueprintBlob Map => ref map.Value;
        public ref UnitCatalogBlob Catalog => ref catalog.Value;
        public EntityManager Manager => world.EntityManager;
        public Entity Match { get; }
        public MatchState State => Manager.GetComponentData<MatchState>(Match);
        public Entity[] Units { get; }
        public RtsDemo.AI.StrategicAiSystem Ai => world.GetOrCreateSystemManaged<RtsDemo.AI.StrategicAiSystem>();
        public void EnableAi(uint seed, params byte[] seats) =>
            RtsDemo.AI.StrategicAi.Attach(Manager,Match,seed,seats);
        public void StepAiFull()
        {
            topology.Update(world.Unmanaged);
            Ai.Update();
            StepEconomy();
            world.GetOrCreateSystemManaged<RtsDemo.AI.DoctrineOutcomeSystem>().Update();
        }
        public RtsDemo.AI.AiDoctrineEvent[] Events =>
            Manager.GetBuffer<RtsDemo.AI.AiDoctrineEvent>(Match).AsNativeArray().ToArray();
        public static void SetDomain(UnitDefinitionAsset unit, CombatDomain domain)
        {
            unit.Domain = domain;
            unit.Space.Band = domain switch
            {
                CombatDomain.Land => HeightBand.Ground,
                CombatDomain.SeaSurface => HeightBand.SeaSurface,
                CombatDomain.Submerged => HeightBand.Shallow,
                CombatDomain.Air => HeightBand.LowAir,
                _ => throw new ArgumentOutOfRangeException(nameof(domain))
            };
            if (domain == CombatDomain.Submerged) unit.Space.BodyHeight = .5f;
        }

        public static SeatSetup Funded(byte seat,int x,int y,params ushort[] roster)
        {
            var setup=Seat(seat,x,y,troops:0);
            setup.StartingMass=setup.MassStorageCap=210;
            setup.StartingEnergy=setup.EnergyStorageCap=720;
            if(roster.Length>0) setup.Loadout=roster.Select(id=>new StartingUnit {UnitId=id,Count=1}).ToArray();
            return setup;
        }
        public CombatTestWorld(SeatSetup[] seats, int width = 16, int height = 8,
            Func<int,int,MapCell> terrain = null, Action<UnitDefinitionAsset> configure = null, int padding = 0, int2[] deposits = null, bool reverseAllocation = false,
            FlightProfile? flight = null)
            : this(Blueprint(width, height, terrain, deposits), new MatchSetup { Seats = seats },
                configure, padding, reverseAllocation, flight) { }

        internal static MapBlueprint Blueprint(int width, int height, Func<int,int,MapCell> terrain, int2[] deposits)
        {
            var cells = new MapCell[width*height];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = terrain?.Invoke(i%width,i/width) ?? new MapCell(ElevationTier.Plains);
            return new MapBlueprint(new int2(width,height),4,2,3,MapSymmetry.MirrorX,
                cells,deposits ?? Array.Empty<int2>());
        }

        public CombatTestWorld(MapBlueprint blueprint, MatchSetup setup, Action<UnitDefinitionAsset> configure = null,
            int padding = 0, bool reverseAllocation = false, FlightProfile? flight = null)
        {
            Definition = blueprint;
            map = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            foreach (var definition in asset.Definitions) configure?.Invoke(definition);
            catalog = UnitCatalogBlob.Create(asset,Allocator.Persistent,flight);
            UnitVisualTestWorld.DestroyCatalog(asset);
            for (int i = 0; i < padding; i++) Manager.CreateEntity();
            Manager.AddComponentData(Manager.CreateEntity(),new MapBlueprintSingleton { Blueprint = map });
            Manager.AddComponentData(Manager.CreateEntity(),new UnitCatalogSingleton { Catalog = catalog });
            Match = MatchSpawner.Start(Manager, setup);
            using var query = Manager.CreateEntityQuery(typeof(SimId));
            using var roots = query.ToEntityArray(Allocator.Temp);
            Units = roots.ToArray().OrderBy(e => Manager.GetComponentData<SimId>(e).Value).ToArray();
            if (reverseAllocation)
            {
                for (int i = Units.Length - 1; i >= 0; i--)
                {
                    var original = Units[i];
                    Units[i] = Manager.Instantiate(original);
                    Manager.DestroyEntity(original);
                }
            }
            system = world.CreateSystem(typeof(LandCombatSystem));
            topology = world.CreateSystem(typeof(LatticeTopologySystem));
            economy = world.CreateSystem(typeof(EconomySystem));
        }
        public static SeatSetup Seat(byte index,int x,int z,ushort core = 175,int cores = 1,int troops = 1)
        {
            var loadout = new[] { new StartingUnit { UnitId = core, Count = cores },
                new StartingUnit { UnitId = core == 175 ? (ushort)102 : (ushort)(core+1), Count = troops } };
            return new SeatSetup { SeatIndex = index, Faction = (Faction)(core/100-1), Anchor = new int2(x,z),
                Loadout = troops == 0 ? new[]{loadout[0]} : loadout };
        }
        public void Step(int count = 1)
        {
            for (int i = 0; i < count; i++) system.Update(world.Unmanaged);
        }
        public DynamicBuffer<SeatEconomy> Economy => Manager.GetBuffer<SeatEconomy>(Match);
        public DynamicBuffer<WorkOrder> Orders => Manager.GetBuffer<WorkOrder>(Match);

        public void StepEconomy(int count = 1)
        {
            for (int i = 0; i < count; i++)
            {
                economy.Update(world.Unmanaged);
                Step();
            }
        }

        public void StepFull(int count = 1)
        {
            for (int i = 0; i < count; i++)
            {
                topology.Update(world.Unmanaged);
                StepEconomy();
            }
        }

        public void UpdateVisuals()
        {
            var handle = world.GetOrCreateSystem(typeof(RtsDemo.Presentation.EconomyVisualSystem));
            handle.Update(world.Unmanaged);
        }

        public void Place(Entity unit, float x, float z)
        {
            var pose = Manager.GetComponentData<UnitPose>(unit);
            pose.Position = new float2(x, z);
            if (Manager.HasComponent<UnitIdentity>(unit))
            {
                var def = catalog.Value.GetByIndex(Manager.GetComponentData<UnitIdentity>(unit).CatalogIndex);
                // Test teleports may intentionally overlap blocked ground or other entities.
                pose.Elevation = UnitPlacement.At(ref map.Value, def, pose.Position).Center.y;
            }
            Manager.SetComponentData(unit, pose);
        }

        public Entity Find(uint id)
        {
            using var query = Manager.CreateEntityQuery(typeof(SimId));
            using var entities = query.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
                if (Manager.GetComponentData<SimId>(entity).Value == id) return entity;
            return Entity.Null;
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
