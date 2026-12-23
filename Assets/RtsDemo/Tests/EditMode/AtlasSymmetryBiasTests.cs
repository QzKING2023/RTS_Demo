using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AtlasSymmetryBiasTests
    {
        [Test]
        public void CanisTerrainAndDepositsRotate()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            Assert.That(config.MapPreset, Is.EqualTo(MapPreset.CanisFjord));
            var map = config.BuildMap();
            Assert.That(map.Size, Is.EqualTo(new int2(84, 60)));
            Assert.That(map.Symmetry, Is.EqualTo(MapSymmetry.Rotational180));
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var grid = ref blob.Value;
            int2 Rotate(int2 p) => map.Size - 1 - p;
            var local = new float2(.25f, .75f);
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var p = new int2(x, z);
                var q = Rotate(p);
                var a = map[p];
                var b = map[q];
                float ha = MapQuery.SurfaceHeight(a, local, map.Elevations);
                float hb = MapQuery.SurfaceHeight(b, 1f - local, map.Elevations);
                if (a.Tier != b.Tier || MapSymmetryTransform.Apply(map.Symmetry, a.Ramp) != b.Ramp ||
                    ha != hb || (ha < map.WaterY) != (hb < map.WaterY))
                    Assert.Fail($"地形不对称 {p} {a.Tier}/{a.Ramp}/{ha} 与 {q} {b.Tier}/{b.Ramp}/{hb}");
                for (int d = 0; d < 4; d++)
                {
                    var step = TraversalCell.Direction(d);
                    if (MapQuery.CanTraverse(ref grid, p, p + step) != MapQuery.CanTraverse(ref grid, q, q - step))
                        Assert.Fail($"通行性不同 {p} → {p + step} 与 {q} → {q - step}");
                }
            }
            var deposits = map.UniqueMassDeposits();
            Assert.That(deposits.Count, Is.EqualTo(16));
            Assert.That(map.MassDeposits.Length, Is.EqualTo(deposits.Count));
            foreach (var p in deposits)
                Assert.That(deposits, Does.Contain(Rotate(p)), $"矿点 {p} 缺少旋转对应点");
            Assert.That(map.PossibleStarts.Length, Is.EqualTo(2));
            Assert.That(map.PossibleStarts[1].Min, Is.EqualTo(Rotate(map.PossibleStarts[0].Max)));
            Assert.That(map.PossibleStarts[1].Max, Is.EqualTo(Rotate(map.PossibleStarts[0].Min)));
        }

        [Test]
        public void CanisCoresRotateButEngineersBothStartSouth()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            var map = config.BuildMap();
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            using var game = new SpectatorEntryFixture(config, catalog);
            var manager = game.Manager;
            using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose));
            using var units = query.ToEntityArray(Allocator.Temp);
            var poses = new Dictionary<(int, int), UnitPose>();
            foreach (var entity in units)
                poses.Add((manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex,
                    manager.GetComponentData<UnitIdentity>(entity).UnitId), manager.GetComponentData<UnitPose>(entity));
            Assert.That(poses.Count, Is.EqualTo(4), "双方各有核心基地和两栖工程兵，尚无通用母厂");
            var extent = (float2)map.Size * map.CellSize;
            Assert.That(poses[(0, 175)].Position, Is.EqualTo(new float2(54, 110)));
            Assert.That(poses[(4, 175)].Position, Is.EqualTo(extent - poses[(0, 175)].Position));
            // 记录现行规则的反例。若以后修正了同距选格，需要同步修改这里的预期。
            foreach (int seat in new[] { 0, 4 })
            {
                var engineer = poses[(seat, 106)];
                var core = poses[(seat, 175)];
                Assert.That(engineer.Position - core.Position, Is.EqualTo(new float2(0, -4)), $"席位 {seat}");
                Assert.That(engineer.HeadingRadians, Is.Zero);
                Assert.That(core.HeadingRadians, Is.Zero);
            }
            var expected = extent - poses[(0, 106)].Position;
            Assert.That(poses[(4, 106)].Position - expected, Is.EqualTo(new float2(0, -8)));
            TestContext.WriteLine($"乙队工程兵实际在 {poses[(4, 106)].Position}，旋转对应点为 {expected}");
        }

        [Test]
        public void SeededSwapReachesBothBudgetsBeforeFirstOrders()
        {
            using var game = new SpectatorEntryFixture(MatchLaunchConfig.CreateAtlasDuel(17));
            var applied = new Dictionary<byte, AtlasSeatProfile>();
            AtlasDiversitySweepTests.SwapProfiles(game.Manager, game.Match, applied);
            game.Step();
            Assert.That(applied.Count, Is.EqualTo(2));
            Assert.That(applied[0], Is.EqualTo(AtlasSeatProfile.Resolve(17, 4)));
            Assert.That(applied[4], Is.EqualTo(AtlasSeatProfile.Resolve(17, 0)));
            Assert.That(applied[0], Is.Not.EqualTo(applied[4]));
        }

        [Test]
        public void FixedProfilesIgnoreSeatAndSeed()
        {
            foreach (var mode in new[] { AtlasProfileMode.Standard, AtlasProfileMode.Aggro, AtlasProfileMode.Tech })
            {
                var config = MatchLaunchConfig.CreateAtlasDuel(17);
                config.SetSeatProfileMode(0, mode);
                config.SetSeatProfileMode(4, mode);
                var policy = new AtlasProfilePolicy { SeatModeOverrides = config.SeatProfileOverrides };
                var expected = AtlasSeatProfile.Resolve(17, 0, mode);
                foreach (byte seat in new byte[] { 0, 4 })
                foreach (uint seed in new uint[] { 17, 19, 23, 29, 31, 37 })
                    Assert.That(AtlasSeatProfile.Resolve(seed, seat, policy.GetMode(seat)),
                        Is.EqualTo(expected), $"{mode}，席位 {seat}，种子 {seed}");
            }
        }
    }
}
