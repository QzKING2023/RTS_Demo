using System;
using System.Collections.Generic;
using RtsDemo.Core;
using Unity.Mathematics;

namespace RtsDemo.Map
{
    public enum CompetitiveMapId : byte
    {
        CanisFjord1v1,
        IsisCaldera2v2,
        CrossfireCanal3v3,
        SetonsIsthmus4v4
    }

    public enum MassZoneKind : byte
    {
        Spawn,
        Expansion,
        Contested
    }

    public readonly struct CompetitiveSeatAnchor
    {
        public readonly byte SlotIndex;
        public readonly int2 AlphaCell;
        public readonly int2 BravoCell;
        public readonly string RoleDescription;

        public CompetitiveSeatAnchor(byte slotIndex, int2 alphaCell, int2 bravoCell, string roleDescription)
        {
            SlotIndex = slotIndex;
            AlphaCell = alphaCell;
            BravoCell = bravoCell;
            RoleDescription = roleDescription;
        }

        public int2 ForTeam(int teamIndex) => teamIndex == 0 ? AlphaCell : BravoCell;
    }

    public readonly struct CompetitiveDepositSpec
    {
        public readonly int2 Cell;
        public readonly MassZoneKind Zone;

        public CompetitiveDepositSpec(int2 cell, MassZoneKind zone)
        {
            Cell = cell;
            Zone = zone;
        }
    }

    public sealed class CompetitiveMapDefinition
    {
        private readonly string[] rowsNorthFirst;
        private readonly CompetitiveSeatAnchor[] seatAnchors;
        private readonly CompetitiveDepositSpec[] deposits;
        private readonly string[] supComReferences;

        public CompetitiveMapId Id { get; }
        public string DisplayName { get; }
        public string ChineseName { get; }
        public int SeatsPerTeam { get; }
        public int2 Size { get; }
        public MapSymmetry Symmetry { get; }
        public IReadOnlyList<string> SupComReferences => supComReferences;
        public IReadOnlyList<CompetitiveSeatAnchor> SeatAnchors => seatAnchors;
        public IReadOnlyList<CompetitiveDepositSpec> Deposits => deposits;

        internal CompetitiveMapDefinition(CompetitiveMapId id, string displayName, string chineseName,
            int seatsPerTeam, int2 size, MapSymmetry symmetry, string[] supComReferences,
            string[] rowsNorthFirst, CompetitiveSeatAnchor[] seatAnchors, CompetitiveDepositSpec[] deposits)
        {
            Id = id;
            DisplayName = displayName;
            ChineseName = chineseName;
            SeatsPerTeam = seatsPerTeam;
            Size = size;
            Symmetry = symmetry;
            this.supComReferences = supComReferences;
            this.rowsNorthFirst = rowsNorthFirst;
            this.seatAnchors = seatAnchors;
            this.deposits = deposits;
        }

        public MapBlueprint BuildBlueprint() => BuildBlueprint(MapElevations.Default);

        public MapBlueprint BuildBlueprint(MapElevations elevations)
        {
            var cells = CompetitiveMaps.ParseAsciiGrid(Size, rowsNorthFirst);
            var massCoords = new int2[deposits.Length];
            for (int i = 0; i < deposits.Length; i++)
                massCoords[i] = deposits[i].Cell;
            var map = new MapBlueprint(Size, 4f, elevations, Symmetry, cells, massCoords);
            var errors = MapValidator.Validate(map);
            if (errors.Count > 0)
                throw new InvalidOperationException($"{DisplayName} failed validation: {string.Join("; ", errors)}");
            return map;
        }
    }

    /// <summary>
    /// Handcrafted competitive 1v1, 2v2, 3v3, and 4v4 map blueprints modeled after unpacked
    /// Supreme Commander: Forged Alliance skirmish classics and calibrated to 02A/02B rules
    /// (Q321-Q322 land-only Mass Deposits, 8 deposits/seat = 3 Spawn + 3 Expansion + 2 Contested).
    /// ASCII key (rows ordered North z=Size.y-1 down to South z=0):
    ///   '=' Seabed, '~' Shallows, '.' Plains, '#' Plateau,
    ///   '>' '<' '^' 'v' Plains-to-Plateau ramps (+X, -X, +Z, -Z),
    ///   'E' 'W' 'N' 'S' Seabed-to-Shallows submerged ramps (+X, -X, +Z, -Z).
    /// </summary>
    public static class CompetitiveMaps
    {
        private static readonly CompetitiveMapDefinition[] Definitions =
        {
            CreateCanisFjord1v1(),
            CreateIsisCaldera2v2(),
            CreateCrossfireCanal3v3(),
            CreateSetonsIsthmus4v4()
        };

        public static IReadOnlyList<CompetitiveMapDefinition> All => Definitions;

        public static CompetitiveMapDefinition Get(CompetitiveMapId id) => Definitions[(int)id];

        public static CompetitiveMapDefinition ForSeatsPerTeam(int seatsPerTeam) => seatsPerTeam switch
        {
            1 => Definitions[0],
            2 => Definitions[1],
            3 => Definitions[2],
            4 => Definitions[3],
            _ => throw new ArgumentOutOfRangeException(nameof(seatsPerTeam))
        };

        internal static MapCell[] ParseAsciiGrid(int2 size, string[] rowsNorthFirst)
        {
            if (rowsNorthFirst == null || rowsNorthFirst.Length != size.y)
                throw new ArgumentException("Row count must match map height.");
            var cells = new MapCell[checked(size.x * size.y)];
            for (int rowIndex = 0; rowIndex < size.y; rowIndex++)
            {
                string row = rowsNorthFirst[rowIndex];
                if (row == null || row.Length != size.x)
                    throw new ArgumentException($"Row {rowIndex} length must match map width {size.x}.");
                int z = size.y - 1 - rowIndex;
                for (int x = 0; x < size.x; x++)
                    cells[z * size.x + x] = DecodeCell(row[x]);
            }
            return cells;
        }

        private static MapCell DecodeCell(char symbol) => symbol switch
        {
            '=' => new MapCell(ElevationTier.Seabed),
            '~' => new MapCell(ElevationTier.Shallows),
            '.' => new MapCell(ElevationTier.Plains),
            '#' => new MapCell(ElevationTier.Plateau),
            '>' => new MapCell(ElevationTier.Plains, RampDirection.PositiveX),
            '<' => new MapCell(ElevationTier.Plains, RampDirection.NegativeX),
            '^' => new MapCell(ElevationTier.Plains, RampDirection.PositiveZ),
            'v' => new MapCell(ElevationTier.Plains, RampDirection.NegativeZ),
            'E' => new MapCell(ElevationTier.Seabed, RampDirection.PositiveX),
            'W' => new MapCell(ElevationTier.Seabed, RampDirection.NegativeX),
            'N' => new MapCell(ElevationTier.Seabed, RampDirection.PositiveZ),
            'S' => new MapCell(ElevationTier.Seabed, RampDirection.NegativeZ),
            _ => throw new ArgumentException($"Unknown terrain symbol '{symbol}'.")
        };

        private static CompetitiveMapDefinition CreateCanisFjord1v1() => new(
            CompetitiveMapId.CanisFjord1v1,
            "Canis Fjord",
            "天狼星峡湾",
            1,
            new int2(44, 32),
            MapSymmetry.Rotational180,
            new[] { "SCMP_016 Canis River", "SCMP_019 Finn's Revenge", "SCMP_012 Theta Passage" },
            new[]
            {
                "............................................",
                "............................................",
                "............................####............",
                "...........................>####<...........",
                "............~~~~....#####...####............",
                "..........~~~==~~..>#####<..................",
                "........~~~=====~~..#####...................",
                "........~~W======~~.........................",
                "........~~W=======~~........................",
                "........~~~========~~.......................",
                "............~=======~.......................",
                "............~~======~~..................###.",
                ".............~~======~~.................###.",
                ".###..........~~======~~................###.",
                ".###...........~~======~~~.............>###.",
                ".###............~~=======~~............>###.",
                ".###<............~~=======~~............###.",
                ".###<.............~~~======~~...........###.",
                ".###................~~======~~..........###.",
                ".###.................~~======~~.............",
                ".###..................~~======~~............",
                ".......................~=======~............",
                ".......................~~========~~~........",
                "........................~~=======E~~........",
                ".........................~~======E~~........",
                "...................#####..~~=====~~~........",
                "..................>#####<..~~==~~~..........",
                "............####...#####....~~~~............",
                "...........>####<...........................",
                "............####............................",
                "............................................",
                "............................................",
            },
            new[]
            {
                new CompetitiveSeatAnchor(0, new int2(7, 14), new int2(36, 17), "西岸主基地 (Alpha 1)"),
            },
            new[]
            {
                new CompetitiveDepositSpec(new int2(6, 11), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(37, 20), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(6, 17), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(37, 14), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(10, 14), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(33, 17), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(6, 4), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(37, 27), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(7, 24), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(36, 7), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(13, 29), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(30, 2), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(22, 26), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(21, 5), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(15, 11), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(28, 20), MassZoneKind.Contested),
            });

        private static CompetitiveMapDefinition CreateIsisCaldera2v2() => new(
            CompetitiveMapId.IsisCaldera2v2,
            "Isis Caldera",
            "伊西斯火山口湾",
            2,
            new int2(54, 40),
            MapSymmetry.MirrorX,
            new[] { "SCMP_015 Fields of Isis", "X1MP_017 Eye of the Storm", "X1MP_014 Flooded Strip Mine" },
            new[]
            {
                "####..............................................####",
                "####..............................................####",
                "####<............................................>####",
                "####..............................................####",
                "####..........#####................#####..........####",
                ".............>#####<.....####.....>#####<.............",
                "..............#####......####......#####..............",
                "........................>####<........................",
                ".........................####.........................",
                ".........................####.........................",
                "........................>####<........................",
                ".........................####.........................",
                ".........................####.........................",
                "......................................................",
                "......................................................",
                "......................................................",
                ".####............................................####.",
                ".####............................................####.",
                ".####<..................~~~~~~..................>####.",
                ".####<..............~~~~~====~~~~~..............>####.",
                ".####.............~~~============~~~.............####.",
                ".####............~~================~~............####.",
                "................~~~================~~~................",
                "...............~~~~================~~~~...............",
                "..................~================~..................",
                "..................~================~..................",
                "..................~================~..................",
                "..................~================~..................",
                "..............~~~~~================~~~~~..............",
                ".............~~~~====================~~~~.............",
                ".............~~~~====================~~~~.............",
                ".............~~~W====================E~~~.............",
                ".............~~~W====================E~~~.............",
                ".............~~~~====================~~~~.............",
                ".............~~~~~~================~~~~~~.............",
                "..................~~~============~~~..................",
                ".####...............~============~...............####.",
                ".####<..............~============~..............>####.",
                ".####..............~~~~~~~~~~~~~~~~..............####.",
                ".####..............~~~~~~~~~~~~~~~~..............####.",
            },
            new[]
            {
                new CompetitiveSeatAnchor(0, new int2(7, 30), new int2(46, 30), "北翼陆战主锚点 (Alpha 1 · Isis Ridge)"),
                new CompetitiveSeatAnchor(1, new int2(7, 10), new int2(46, 10), "南翼海陆前锋位 (Alpha 2 · Caldera Bay)"),
            },
            new[]
            {
                new CompetitiveDepositSpec(new int2(5, 27), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(48, 27), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(5, 33), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(48, 33), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(10, 30), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(43, 30), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(5, 7), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(48, 7), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(5, 13), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(48, 13), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(10, 10), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(43, 10), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(6, 37), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(47, 37), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(16, 34), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(37, 34), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(14, 24), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(39, 24), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(9, 3), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(44, 3), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(14, 13), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(39, 13), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(16, 14), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(37, 14), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(23, 37), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(30, 37), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(25, 31), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(28, 31), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(24, 24), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(29, 24), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(19, 21), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(34, 21), MassZoneKind.Contested),
            });

        private static CompetitiveMapDefinition CreateCrossfireCanal3v3() => new(
            CompetitiveMapId.CrossfireCanal3v3,
            "Crossfire Canal",
            "交火运河",
            3,
            new int2(64, 46),
            MapSymmetry.Rotational180,
            new[] { "SCMP_024 Crossfire Canal", "SCMP_007 Open Palms", "SCMP_040 The Ditch" },
            new[]
            {
                "#####......................................................#####",
                "#####......................................................#####",
                "#####<....................................................>#####",
                "#####..................#####....................####.......#####",
                "......................>#####<..................>####<...........",
                ".......................#####~~..................####............",
                "..........................~~~~~~................................",
                ".........................~~====~~...............................",
                ".........................~======~...............................",
                ".........................~======~...............................",
                ".........................~======~~..............................",
                "........................~~=======~..............................",
                ".................~~~~~~~~========~~~~~~~~.~~~...................",
                ".####........~~~~~========================~~~...................",
                ".####........~~~==========================E~~...................",
                ".####........~~W==========================~~~...................",
                ".####<.......~~~========================~~~~~...................",
                ".####<.......~~~~~~~~~~~~~~~=======~~~~~~.......................",
                ".####............~~~.......~=======~............................",
                ".####......................~=======~............................",
                ".####......................~=======~....####....................",
                "....................####...~~======~....####<...................",
                "...................>####....~======~....####....................",
                "....................####....~======~....####<...................",
                "...................>####....~======~~...####....................",
                "....................####....~=======~......................####.",
                "............................~=======~......................####.",
                "............................~=======~.......~~~............####.",
                ".......................~~~~~~=======~~~~~~~~~~~~~~~.......>####.",
                "...................~~~~~========================~~~.......>####.",
                "...................~~~==========================E~~........####.",
                "...................~~W==========================~~~........####.",
                "...................~~~========================~~~~~........####.",
                "...................~~~.~~~~~~~~========~~~~~~~~.................",
                "..............................~=======~~........................",
                "..............................~~======~.........................",
                "...............................~======~.........................",
                "...............................~======~.........................",
                "...............................~~====~~.........................",
                "................................~~~~~~..........................",
                "............####..................~~#####.......................",
                "...........>####<..................>#####<......................",
                "#####.......####....................#####..................#####",
                "#####<....................................................>#####",
                "#####......................................................#####",
                "#####......................................................#####",
            },
            new[]
            {
                new CompetitiveSeatAnchor(0, new int2(8, 38), new int2(55, 7), "北路陆桥重装位 (Alpha 1 · North Causeway)"),
                new CompetitiveSeatAnchor(1, new int2(12, 21), new int2(51, 24), "中路运河前锋支点 (Alpha 2 · Canal Vanguard)"),
                new CompetitiveSeatAnchor(2, new int2(8, 8), new int2(55, 37), "南路港湾迂回位 (Alpha 3 · Harbor Wing)"),
            },
            new[]
            {
                new CompetitiveDepositSpec(new int2(6, 35), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(57, 10), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(6, 41), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(57, 4), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(11, 38), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(52, 7), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(9, 19), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(54, 26), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(9, 23), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(54, 22), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(15, 21), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(48, 24), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(6, 5), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(57, 40), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(6, 11), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(57, 34), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(11, 8), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(52, 37), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(16, 36), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(47, 9), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(18, 43), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(45, 2), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(6, 29), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(57, 16), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(5, 19), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(58, 26), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(21, 22), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(42, 23), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(18, 25), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(45, 20), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(17, 14), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(46, 31), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(13, 4), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(50, 41), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(22, 8), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(41, 37), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(25, 41), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(38, 4), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(31, 44), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(32, 1), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(23, 36), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(40, 9), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(25, 25), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(38, 20), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(28, 5), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(35, 40), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(33, 2), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(30, 43), MassZoneKind.Contested),
            });

        private static CompetitiveMapDefinition CreateSetonsIsthmus4v4() => new(
            CompetitiveMapId.SetonsIsthmus4v4,
            "Seton's Isthmus",
            "西顿地峡",
            4,
            new int2(76, 56),
            MapSymmetry.Rotational180,
            new[] { "SCMP_009 Seton's Clutch", "SCMP_001 Burial Mounds", "SCMP_002 Concord Lake" },
            new[]
            {
                "============================================================================",
                "============================================================================",
                "============================================================================",
                "=========================~~~~~~=============================================",
                "========================~~....~~============================================",
                "=======================~~......~~========================~~~~~~~~~==========",
                "=====================~~~........~=====================~~~~.......~~~========",
                "====================~~..........~=======~~~~~~~=====~~~............~~=======",
                "===================~~...........~======~~.....~~~~~~~...............~~======",
                "==================~~...........~~======~...........~.................~======",
                "================~~~...###.....~~======~~.............................~~=====",
                "=============~~~~....>###....~~=======~..........................###..~=====",
                "============~~..............~~========~~.........................###..~=====",
                "===========~~..............~~==========~........................>###..~=====",
                "==========~####...........~~===========~~........................###..~=====",
                "==========~####<...........~============~~~~.....................###..~=====",
                "=========~~####<..........~~~==============~~~~~......................~=====",
                "=========~.####...........~~W=================~.......................~=====",
                "=========~................~~~===================~~~...................~=====",
                "========~~..................~===================E~~...................~=====",
                "========~...................~===========~=======~~~...............###.~=====",
                "=======~~...................~~~~~~====~~~=======..................###.~=====",
                "=======~....................~....~~~==~...........................###.~=====",
                "======~~...........................~~~~..........................>###.~=====",
                "====~~~...........................................................###.~=====",
                "====E~~....................>####.................................>###.~=====",
                "====~~~....................>####..................................###.~=====",
                "=====~.###........................................................###.~=====",
                "=====~.###........................................................###.~=====",
                "=====~.###..................................####<....................~~~====",
                "=====~.###<.................................####<....................~~W====",
                "=====~.###...........................................................~~~====",
                "=====~.###<..........................~~~~...........................~~======",
                "=====~.###...........................~==~~~....~....................~=======",
                "=====~.###..................=======~~~====~~~~~~...................~~=======",
                "=====~.###...............~~~=======~===========~...................~========",
                "=====~...................~~W===================~..................~~========",
                "=====~...................~~~===================~~~................~=========",
                "=====~.......................~=================E~~...........####.~=========",
                "=====~......................~~~~~==============~~~..........>####~~=========",
                "=====~..###.....................~~~~============~...........>####~==========",
                "=====~..###........................~~===========~~...........####~==========",
                "=====~..###<........................~==========~~..............~~===========",
                "=====~..###.........................~~========~~..............~~============",
                "=====~..###..........................~=======~~....###<....~~~~=============",
                "=====~~.............................~~======~~.....###...~~~================",
                "======~.................~...........~======~~...........~~==================",
                "======~~...............~~~~~~~.....~~======~...........~~===================",
                "=======~~............~~~=====~~~~~~~=======~..........~~====================",
                "========~~~.......~~~~=====================~........~~~=====================",
                "==========~~~~~~~~~========================~~......~~=======================",
                "============================================~~....~~========================",
                "=============================================~~~~~~=========================",
                "============================================================================",
                "============================================================================",
                "============================================================================",
            },
            new[]
            {
                new CompetitiveSeatAnchor(0, new int2(19, 36), new int2(56, 19), "北海舰队司令位 (Alpha 1 · North Navy)"),
                new CompetitiveSeatAnchor(1, new int2(24, 26), new int2(51, 29), "巨岩地峡前锋位 (Alpha 2 · Rock Front)"),
                new CompetitiveSeatAnchor(2, new int2(13, 24), new int2(62, 31), "腹地空军与巨兽后勤位 (Alpha 3 · Air / Eco)"),
                new CompetitiveSeatAnchor(3, new int2(15, 12), new int2(60, 43), "南海潜袭与两栖位 (Alpha 4 · South Sea)"),
            },
            new[]
            {
                new CompetitiveDepositSpec(new int2(16, 37), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(59, 18), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(19, 39), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(56, 16), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(22, 36), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(53, 19), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(22, 24), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(53, 31), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(22, 28), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(53, 27), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(27, 26), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(48, 29), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(12, 21), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(63, 34), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(12, 27), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(63, 28), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(16, 24), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(59, 31), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(12, 12), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(63, 43), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(15, 9), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(60, 46), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(18, 12), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(57, 43), MassZoneKind.Spawn),
                new CompetitiveDepositSpec(new int2(8, 24), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(67, 31), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(9, 17), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(66, 38), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(10, 31), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(65, 24), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(13, 40), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(62, 15), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(19, 43), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(56, 12), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(23, 44), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(52, 11), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(26, 47), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(49, 8), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(28, 49), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(47, 6), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(9, 13), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(66, 42), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(19, 17), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(56, 38), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(24, 13), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(51, 42), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(28, 12), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(47, 43), MassZoneKind.Expansion),
                new CompetitiveDepositSpec(new int2(29, 30), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(46, 25), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(33, 25), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(42, 30), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(35, 26), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(40, 29), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(36, 28), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(39, 27), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(31, 11), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(44, 44), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(33, 11), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(42, 44), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(26, 33), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(49, 22), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(25, 49), MassZoneKind.Contested),
                new CompetitiveDepositSpec(new int2(50, 6), MassZoneKind.Contested),
            });
    }
}
