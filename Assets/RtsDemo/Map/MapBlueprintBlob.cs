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
        public MapElevations Elevations;
        public float WaterY => Elevations.WaterY;
        public MapSymmetry Symmetry;
        public BlobArray<MapCell> Cells;
        public BlobArray<int2> MassDeposits;

        public BlobArray<SpawnRegion> PossibleStarts;
        public TerrainHeightField HeightField;

        public static BlobAssetReference<MapBlueprintBlob> Create(MapBlueprint map, Allocator allocator)
        {
            if (!map.Elevations.Validate(out var error))
                throw new System.ArgumentException(error, nameof(map));
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<MapBlueprintBlob>();
            root.Size = map.Size;
            root.CellSize = map.CellSize;
            root.Elevations = map.Elevations;
            root.Symmetry = map.Symmetry;
            var cells = builder.Allocate(ref root.Cells, map.Cells.Length);
            var unique = map.UniqueMassDeposits();
            var deposits = builder.Allocate(ref root.MassDeposits, unique.Count);
            var regions = builder.Allocate(ref root.PossibleStarts, map.PossibleStarts.Length);
            for (int i = 0; i < regions.Length; i++)
                regions[i] = map.PossibleStarts[i];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = map.Cells[i];
            for (int i = 0; i < deposits.Length; i++)
                deposits[i] = unique[i];
            if (map.BakeHeightField)
                TerrainHeightField.Bake(map, ref root.HeightField, builder);
            return builder.CreateBlobAssetReference<MapBlueprintBlob>(allocator);
        }
    }
}
