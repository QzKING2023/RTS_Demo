using System;
using System.Collections.Generic;
using System.Reflection;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal static class CanalDeployment
    {
        const int ReinforcementsPerSeat = 374;
        const ushort LightTank = 111, Raider = 112, Scout = 113, Tank = 102, Artillery = 115, Mech = 118, Osprey = 121;

        // 与 SpectatorEntryFixture 一样，在编辑器测试中绑定现有入口。沿用开局与生产交付的组件和初始值。
        delegate Entity Spawn(EntityCommandBuffer commands, UnitDefinitionBlob definition, UnitPose pose,
            UnitSeatTeam owner, uint id, float splitMass, SiphonCystState cyst);

        static Spawn BindFactory() => (Spawn)typeof(MatchSpawner).Assembly
            .GetType("RtsDemo.Simulation.SimulationUnitFactory", true)
            .GetMethod("Create", BindingFlags.Static | BindingFlags.Public).CreateDelegate(typeof(Spawn));

        internal static void Deploy(EntityManager manager, Entity match)
        {
            var state = manager.GetComponentData<MatchState>(match);
            if (state.Tick != 0 || state.NextSimId != 6 || manager.HasComponent<LargeMatchMacroConfig>(match) ||
                manager.GetComponentData<StrategicAiSeed>(match).Value != 73 ||
                manager.GetComponentData<AtlasOpeningPolicy>(match).Version != AtlasOpeningVersion.Encounters)
                throw new DeploymentException("只能在种子 73 的普通六席开局第零刻布置一次。");

            using var maps = manager.CreateEntityQuery(ComponentType.ReadOnly<MapBlueprintSingleton>());
            using var catalogs = manager.CreateEntityQuery(ComponentType.ReadOnly<UnitCatalogSingleton>());
            var blueprint = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            var canal = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3);
            CheckOpening(manager, match, ref blueprint.Value, canal);
            float size = blueprint.Value.CellSize;
            float2 extent = (float2)blueprint.Value.Size * size;
            var occupied = new List<UnitOccupancy>[blueprint.Value.Cells.Length];
            var counts = new int[8];
            using var initial = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose));
            using var entities = initial.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                var type = manager.GetComponentData<UnitIdentity>(entity);
                Reserve(new UnitOccupancy(catalog.Value.GetByIndex(type.CatalogIndex),
                    manager.GetComponentData<UnitPose>(entity)));
            }

            var createUnit = BindFactory();
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            // 甲队的北路、运河西岸和南路在三段平原接敌。旋转半圈后交换攻守方，保留原图的高地与水道。
            var fronts = new[] { new int2(39, 68), new int2(48, 35), new int2(48, 3) };
            for (int side = 0; side < 2; side++)
            {
                float2 Point(float2 p) => side == 0 ? p : extent - p;
                for (int lane = 0; lane < fronts.Length; lane++)
                {
                    int forward = 4 * side + lane;
                    int opposite = 4 * (1 - side) + 2 - lane;
                    // 每席以地面侦察车为主，六架战略侦察机守在各段的两端。飞机从格心起飞。
                    // 对面每三台前排机甲配一台后援，距正面射手分别为 13 和 15.5。各组间留出通道。
                    for (int i = 0; i < 27; i++)
                    {
                        bool air = i % 9 is 0 or 8;
                        float row = (i / 3) * 8 + (i % 3 + 1) * 2;
                        var scout = (float2)fronts[lane] * size + new float2(size / 2, row);
                        var armour = scout + new float2(13, 0);
                        Add(forward, air ? Osprey : Scout, Point(scout), i);
                        Add(opposite, Mech, Point(armour), i);
                        if (i % 3 == 1) Add(opposite, Mech, Point(armour + new float2(2.5f, 0)), i + 1);
                    }
                }
                // 南北桥头的坦克和机甲在彼此目视内直接交锋。
                for (int i = 0; i < 6; i++)
                {
                    ushort kind = i % 2 == 0 ? Tank : Mech;
                    Add(4 * side, kind, Point(new float2(61.5f, 82.5f + i) * size), i);
                    Add(4 * (1 - side) + 2, kind, Point(new float2(63.5f, 82.5f + i) * size), i);
                }
            }

            var reserves = new[] { LightTank, Raider, Tank, LightTank, Mech, LightTank, Artillery, Tank };
            var deposits = new HashSet<int2>();
            foreach (var deposit in canal.Deposits) deposits.Add(deposit.Cell);
            foreach (var seat in manager.GetBuffer<SeatState>(match, true))
            {
                int slot = seat.SeatIndex % 4;
                var home = canal.SeatAnchors[slot].AlphaCell;
                int first = slot == 0 ? 66 : slot == 1 ? 25 : 1;
                int last = slot == 0 ? 88 : slot == 1 ? 64 : 23;
                var posts = new List<int2>();
                // 预备部队每格一辆。每五格留出横纵通道，避开矿点、基地施工区和坡道。
                for (int y = first; y <= last; y++)
                for (int x = 1; x <= 35; x++)
                {
                    var cell = new int2(x, y);
                    if (x % 5 == 0 || y % 5 == 0 || math.cmax(math.abs(cell - home)) <= 4) continue;
                    if (seat.TeamIndex == 1) cell = MapSymmetryTransform.Apply(canal.Symmetry, canal.Size, cell);
                    var tile = blueprint.Value.Cells[cell.y * canal.Size.x + cell.x];
                    if (tile.Tier == ElevationTier.Plains && tile.Ramp == RampDirection.None && !deposits.Contains(cell))
                        posts.Add(cell);
                }
                int needed = ReinforcementsPerSeat - counts[seat.SeatIndex];
                if (posts.Count < needed) throw new DeploymentException($"席位 {seat.SeatIndex} 的预备阵地不足。");
                for (int i = 0; i < needed; i++)
                {
                    int2 cell = posts[i * posts.Count / needed];
                    Add(seat.SeatIndex, reserves[i % reserves.Length], ((float2)cell + .5f) * size, i);
                }
            }
            commands.Playback(manager);
            manager.SetComponentData(match, state);

            void Add(int seat, ushort kind, float2 position, int index)
            {
                if (!catalog.Value.TryGetById(kind, out var def))
                    throw new DeploymentException($"单位目录缺少交火运河所需的兵种（{kind}）。");
                var site = UnitPlacement.At(ref blueprint.Value, def, position);
                if (!site.Allowed) throw new DeploymentException($"席位 {seat} 的部署位置 {position} 无法通行。");
                var body = new UnitOccupancy(def, site);
                Reserve(body);
                var owner = new UnitSeatTeam { SeatIndex = (byte)seat, TeamIndex = (byte)(seat / 4) };
                var pose = body.Pose;
                pose.HeadingRadians = owner.TeamIndex == 0 ? math.PI / 2 : -math.PI / 2;
                var unit = createUnit(commands, def, pose, owner, ++state.NextSimId, 0, default);
                // 只调整开局朝向。正对前方的成员可先射击，其他成员按原有转速完成瞄准。
                float offset = (index % 8) * .2f * (index % 2 == 0 ? 1 : -1);
                commands.SetComponent(unit, new UnitTurretYaw { WorldYawRadians = pose.HeadingRadians + offset });
                counts[seat]++;
            }

            void Reserve(UnitOccupancy body)
            {
                var cell = (int2)math.floor(body.Pose.Position / size);
                if (body.Radius * 2 > size) throw new DeploymentException("交火运河这套阵形仅容纳底盘直径不超过一格的单位。");
                // 同格及相邻八格以外的底盘不会相交。
                for (int y = math.max(0, cell.y - 1); y <= math.min(canal.Size.y - 1, cell.y + 1); y++)
                for (int x = math.max(0, cell.x - 1); x <= math.min(canal.Size.x - 1, cell.x + 1); x++)
                {
                    var nearby = occupied[y * canal.Size.x + x];
                    if (nearby == null) continue;
                    foreach (var other in nearby)
                        if (body.Conflicts(other))
                            throw new DeploymentException($"位置 {body.Pose.Position} 与 {other.Pose.Position} 的底盘相交。");
                }
                (occupied[cell.y * canal.Size.x + cell.x] ??= new List<UnitOccupancy>()).Add(body);
            }
        }

        static void CheckOpening(EntityManager manager, Entity match, ref MapBlueprintBlob map,
            CompetitiveMapDefinition canal)
        {
            var seats = manager.GetBuffer<SeatState>(match, true);
            var controlled = manager.GetBuffer<AiControlledSeat>(match, true);
            if (seats.Length != 6 || controlled.Length != 6)
                throw new DeploymentException("交火运河需要六席普通 Atlas AI。");
            for (int i = 0; i < seats.Length; i++)
            {
                int expected = i < 3 ? i : i + 1;
                if (seats[i].SeatIndex != expected || seats[i].TeamIndex != expected / 4 ||
                    seats[i].Faction != Faction.Atlas || seats[i].LiveCores != 1 || controlled[i].SeatIndex != expected)
                    throw new DeploymentException("交火运河的席位、队伍或指挥核心与普通开局不符。");
            }
            var original = canal.BuildBlueprint();
            if (math.any(map.Size != original.Size) || map.CellSize != original.CellSize ||
                map.Symmetry != original.Symmetry || !map.Elevations.Equals(original.Elevations) ||
                map.Cells.Length != original.Cells.Length || map.MassDeposits.Length != original.MassDeposits.Length)
                throw new DeploymentException("需要交火运河 3v3 原图。");
            for (int i = 0; i < map.Cells.Length; i++)
                if (map.Cells[i].Tier != original.Cells[i].Tier || map.Cells[i].Ramp != original.Cells[i].Ramp)
                    throw new DeploymentException($"交火运河第 {i} 格地形与原图不符。");
            for (int i = 0; i < map.MassDeposits.Length; i++)
                if (math.any(map.MassDeposits[i] != original.MassDeposits[i]))
                    throw new DeploymentException($"交火运河第 {i} 处矿点与原图不符。");
        }
    }
}
