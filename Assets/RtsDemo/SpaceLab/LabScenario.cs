using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Object = UnityEngine.Object;

namespace RtsDemo.SpaceLab
{
    public enum LabCase { Ramp, Coast, Channel, Shoal, AirPair, DivePair }

    [Flags]
    public enum LabOptions { None = 0, Deep = 1, Closed = 2, Flat = 4, Tight = 8, Same = 16, Spawn = 32 }

    internal static class LabScenario
    {
        public static MapBlueprint Terrain(LabCase scenario, LabOptions options, float rise)
        {
            if (scenario == LabCase.Ramp) return Ramp(rise);
            if (scenario is LabCase.AirPair or LabCase.DivePair)
            {
                var strait = new MapCell[16 * 8];
                for (int i = 0; i < strait.Length; i++)
                    strait[i] = new MapCell((i % 16) is 0 or 15 ? ElevationTier.Plains : ElevationTier.Seabed);
                return new MapBlueprint(new int2(16, 8), 4, MapElevations.Default, MapSymmetry.MirrorX,
                    strait, Array.Empty<int2>());
            }
            if (scenario == LabCase.Channel) return WithBaseLand(DiveChannel.Create(!options.HasFlag(LabOptions.Closed)));
            if (scenario == LabCase.Shoal)
            {
                bool shoal = !options.HasFlag(LabOptions.Flat);
                var strip = new MapCell[7];
                for (int x = 0; x < strip.Length; x++)
                    strip[x] = x switch
                    {
                        0 or 6 => new MapCell(ElevationTier.Plains),
                        2 when shoal => new MapCell(ElevationTier.Seabed, RampDirection.PositiveX),
                        3 when shoal => new MapCell(ElevationTier.Shallows),
                        4 when shoal => new MapCell(ElevationTier.Seabed, RampDirection.NegativeX),
                        _ => new MapCell(ElevationTier.Seabed)
                    };
                return WithBaseLand(new MapBlueprint(new int2(7, 1), 4, MapElevations.Default, MapSymmetry.MirrorX,
                    strip, Array.Empty<int2>()));
            }
            var cells = new MapCell[16 * 3];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = (i % 16) switch
                {
                    < 2 => new MapCell(ElevationTier.Seabed),
                    2 => new MapCell(ElevationTier.Shallows),
                    6 => new MapCell(ElevationTier.Plains, RampDirection.PositiveX),
                    7 or 8 or 12 => new MapCell(ElevationTier.Plateau),
                    9 => new MapCell(ElevationTier.Plains, RampDirection.NegativeX),
                    _ => new MapCell(ElevationTier.Plains)
                };
            return new MapBlueprint(new int2(16, 3), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>());
        }

        // 单行浅滩和狭水道都放不下完整基地。在水道外补平地，不改变原水深和潜艇路线。
        static MapBlueprint WithBaseLand(MapBlueprint source)
        {
            var size = source.Size + new int2(0, 3);
            var cells = new MapCell[size.x * size.y];
            source.Cells.CopyTo(cells);
            for (int i = source.Cells.Length; i < cells.Length; i++)
                cells[i] = new MapCell(ElevationTier.Plains);
            return new MapBlueprint(size, source.CellSize, source.Elevations, source.Symmetry,
                cells, source.MassDeposits.ToArray());
        }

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

        // Copy only the loadout, then bake once. Never edit or retain source sub-assets.
        public static BlobAssetReference<UnitCatalogBlob> Bake(UnitCatalogAsset source, LabCase scenario, LabOptions options)
        {
            if (scenario == LabCase.Ramp) return UnitCatalogBlob.Create(source, Allocator.Persistent);
            var copy = Object.Instantiate(source);
            var clones = new System.Collections.Generic.List<UnitDefinitionAsset>();
            try
            {
                for (int i = 0; i < copy.Definitions.Length; i++)
                {
                    var id = copy.Definitions[i].UnitId;
                    if (id is not (175 or 104 or 105 or 120 or 121 or 201)) continue;
                    var unit = copy.Definitions[i] = Object.Instantiate(copy.Definitions[i]);
                    clones.Add(unit);
                    unit.Weapon = default;
                    if (scenario is LabCase.AirPair or LabCase.DivePair)
                    {
                        unit.Combat.MoveSpeed = id is 104 or 105 ? 120 : 0;
                        if (options.HasFlag(LabOptions.Tight) && id is 104 or 121)
                            unit.Space.ClearanceBelow = id == 104 ? .7f : 4;
                        continue;
                    }
                    unit.Combat.MoveSpeed = id is 175 or 201 ? 0 : id == 104 ? 30 : 7.5f;
                    if (id == 104)
                    {
                        unit.Chassis.ChassisRadius = .5f;
                        unit.Space = new UnitSpace
                        {
                            Band = options.HasFlag(LabOptions.Deep) ? HeightBand.Deep : HeightBand.Shallow,
                            BodyHeight = .5f, ClearanceAbove = .125f,
                            ClearanceBelow = scenario == LabCase.Shoal ? 0 : options.HasFlag(LabOptions.Tight) ? .26f : .25f
                        };
                    }
                    if (id == 105 && options.HasFlag(LabOptions.Tight)) unit.Space.ClearanceBelow = 1.1f;
                }
                return UnitCatalogBlob.Create(copy, Allocator.Persistent);
            }
            finally
            {
                foreach (var unit in clones) Release(unit);
                Release(copy);
            }
        }

        static void Release(Object value)
        {
            if (UnityEngine.Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
    }
}
