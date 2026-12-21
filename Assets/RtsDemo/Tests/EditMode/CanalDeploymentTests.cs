using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class CanalDeploymentTests
    {
        [Test]
        public void FirstTickRecordsAllSixSeatsAndRealFire()
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"canal-first-tick-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                var config = AtlasOpeningFixture.Config(3, 73, AtlasOpeningVersion.Encounters);
                Assert.That(config.MapPreset, Is.EqualTo(MapPreset.CrossfireCanal));
                Assert.That(config.Scenario, Is.Null);
                var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
                Assert.That(catalog, Is.Not.Null);
                using var game = new SpectatorEntryFixture(config, catalog);
                CanalDeployment.Deploy(game.Manager, game.Match);
                CanalLoadReport report;
                using (var files = new AlliedReplayFiles(root))
                using (var replay = new AlliedReplay(game.Manager, game.Match, config, 1, files))
                using (var load = new CanalLoad(game.Manager, game.Match))
                {
                    Assert.That(game.State.Tick, Is.Zero);
                    replay.Sample(game.State);
                    load.Sample(game.State);
                    game.Step();
                    replay.Sample(game.State);
                    load.Sample(game.State);
                    replay.Finish(game.State);
                    report = load.Finish();
                }

                Assert.That(report.InitialMobile, Is.EqualTo(2250));
                Assert.That(report.InitialCombatMobile, Is.EqualTo(2244));
                Assert.That(report.Qualified, Is.False);
                Assert.That(game.State.Tick, Is.EqualTo(1));
                Assert.That(game.State.Finished, Is.False);
                // Windows 下先关闭写入文件的流，再用 ReadAllLines 读取落盘后的完整战报。
                var rows = File.ReadAllLines(Path.Combine(root, "candidate.csv"));
                var births = rows.Where(s => s.StartsWith("born,0,")).Select(s => s.Split(',')).ToArray();
                Assert.That(births.Select(b => b[3]).Distinct().Count(), Is.EqualTo(2250));
                foreach (var seat in new[] { 0, 1, 2, 4, 5, 6 })
                {
                    Assert.That(births.Count(b => b[2] == seat.ToString() && b[4] == "mobile"), Is.EqualTo(374));
                    Assert.That(rows.Any(s => s.StartsWith($"order,1,{seat},")), Is.True, $"席位 {seat} 未记录战术选择。");
                    Assert.That(rows.Any(s => s.StartsWith($"shot,1,{seat},") && s.Contains(",Launch,")), Is.True,
                        $"席位 {seat} 未记录发射。");
                }
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
