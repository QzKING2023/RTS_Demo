using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public interface IFactionDoctrine
    {
        Faction Faction { get; }
        void Apply(in StrategicPlan plan, DoctrineContext context);
    }
    public sealed class FactionDoctrineRegistry
    {
        readonly Dictionary<Faction,IFactionDoctrine> doctrines = new();
        public void Register(IFactionDoctrine doctrine) => doctrines.Add(doctrine.Faction,doctrine);
        public bool TryGet(Faction faction,out IFactionDoctrine doctrine) => doctrines.TryGetValue(faction,out doctrine);
    }
    public struct FriendlyUnit
    {
        internal Entity Entity;
        public uint Id;
        public UnitDefinitionBlob Definition;
        public UnitPose Pose;
        public float Health;
        public byte Seat;
    }
    public sealed class DoctrineContext
    {
        internal EntityManager Manager;
        internal Entity Match;
        public BlobAssetReference<UnitCatalogBlob> Catalog;
        public BlobAssetReference<MapBlueprintBlob> Map;
        public SeatState Seat;
        public uint Tick, Seed;
        public StrategicObservation Observation;
        public readonly List<FriendlyUnit> Allies = new();
        public readonly List<(uint id,int2 cell)> Wrecks = new();
        public DoctrineCommands Commands { get; internal set; }
        public int2 Cell(float2 pos) => (int2)math.floor(pos / Map.Value.CellSize);
        public float2 Center(int2 cell) => ((float2)cell + .5f) * Map.Value.CellSize;
        public UniversalFactoryState Factory(FriendlyUnit u) => Manager.GetComponentData<UniversalFactoryState>(u.Entity);
        public WorkAssignment Assignment(FriendlyUnit u) => Manager.GetComponentData<WorkAssignment>(u.Entity);
        internal bool Free(UnitDefinitionBlob def,float2 pos,uint ignoreOrder=0)
        {
            if (!DomainMovement.CanPlace(ref Map.Value,pos,def.ChassisRadius,def.Identity,out _)) return false;
            foreach (var u in Allies)
                if (DomainMovement.SharesMovementPlane(def.Identity.Domain,u.Definition.Identity.Domain) &&
                    math.distance(pos,u.Pose.Position)<def.ChassisRadius+u.Definition.ChassisRadius) return false;
            foreach (var o in Manager.GetBuffer<WorkOrder>(Match))
            {
                if (o.Id==ignoreOrder || o.Kind==WorkKind.Repair || o.Status>WorkStatus.Paused) continue;
                bool allied = Allies.Exists(a=>a.Seat==o.SeatIndex);
                if (allied && Catalog.Value.TryGetById(o.UnitId,out var other) &&
                    DomainMovement.SharesMovementPlane(def.Identity.Domain,other.Identity.Domain) &&
                    math.distance(pos,o.Position)<def.ChassisRadius+other.ChassisRadius) return false;
            }
            foreach (var contact in Observation.Contacts)
                if ((contact.Echo.Mask & IntelMask.Optical)!=0 &&
                    DomainMovement.SharesMovementPlane(def.Identity.Domain,contact.Domain) &&
                    math.distance(pos,contact.Echo.Position)<def.ChassisRadius+0.6f) return false;
            return true;
        }
    }
}
