using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Map
{
    public struct MapBlueprintSingleton : IComponentData
    {
        public BlobAssetReference<MapBlueprintBlob> Blueprint;
    }

    public struct MapBlueprintBlob
    {
        public int2 Size;
        public float CellSize;
        public float TierHeight;
        public float WaterY;
        public MapSymmetry Symmetry;
        public BlobArray<MapCell> Cells;
        public BlobArray<int2> MassDeposits;

        public static BlobAssetReference<MapBlueprintBlob> Create(MapBlueprint map, Allocator allocator)
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<MapBlueprintBlob>();
            root.Size = map.Size;
            root.CellSize = map.CellSize;
            root.TierHeight = map.TierHeight;
            root.WaterY = map.WaterY;
            root.Symmetry = map.Symmetry;
            var cells = builder.Allocate(ref root.Cells, map.Cells.Length);
            var deposits = builder.Allocate(ref root.MassDeposits, map.MassDeposits.Length);
            for (int i = 0; i < cells.Length; i++)
                cells[i] = map.Cells[i];
            for (int i = 0; i < deposits.Length; i++)
                deposits[i] = map.MassDeposits[i];
            return builder.CreateBlobAssetReference<MapBlueprintBlob>(allocator);
        }
    }
}
