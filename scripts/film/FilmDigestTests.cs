// 仅复制到两份临时工程的 EditMode 测试程序集。沿用普通观战开局，不安装记录系统。
using System;
using System.IO;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public sealed class FilmDigestTests
    {
        [Serializable]
        sealed class Source
        {
            public string revision, map, kind, opening, scenario, exporterSha256;
            public uint seed, tick, shots;
            public int seats, winner, tickRate;
            public bool finished;
        }

        [Test, Timeout(2700000)]
        public void CaptureBoth()
        {
            Assert.That(Environment.GetEnvironmentVariable("RTS_SPEC_ID"), Is.EqualTo("local-phase2-film-digest-capture"));
            Assert.That(Environment.GetEnvironmentVariable("RTS_SPEC_RUN"), Is.Not.Null.And.Not.Empty);
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Capture(catalog, 1, "CanisFjord", 16317);
            Capture(catalog, 2, "IsisCaldera", 26566);
        }

        static void Capture(UnitCatalogAsset catalog, int size, string map, uint last)
        {
            string name = $"{size}v{size}";
            string folder = Path.Combine(Environment.GetEnvironmentVariable("RTS_FILM_OUT"), name);
            Assert.That(Directory.Exists(folder), Is.False);
            Directory.CreateDirectory(folder);
            var config = SpectatorBootstrap.ParseAtlasDuel("-atlasDuel", "73", "-atlasSeatsPerTeam", size.ToString());
            using var game = new SpectatorEntryFixture(config, catalog);
            var start = new DuelMatchRecord(game.Manager, game.Match, game.CurrentConfig);
            Assert.That(start.Map, Is.EqualTo(map));
            Assert.That(start.Seed, Is.EqualTo(73u));
            Assert.That(start.SeatsPerTeam, Is.EqualTo(size));
            Assert.That(start.Opening, Is.EqualTo("Encounters"));
            Assert.That(start.Scenario, Is.EqualTo("Ordinary"));
            Assert.That(start.TickRate, Is.EqualTo(30));
            File.WriteAllText(Path.Combine(folder, "opening.json"), JsonUtility.ToJson(start, true));

            string reference = Environment.GetEnvironmentVariable("RTS_FILM_REFERENCE");
            using var expected = string.IsNullOrEmpty(reference) ? null :
                File.OpenText(Path.Combine(reference, name, "ordinary.csv"));
            using var rows = new StreamWriter(File.Open(Path.Combine(folder, "ordinary.csv"), FileMode.CreateNew));
            rows.WriteLine(TickDigest.CsvHeader);
            if (expected != null) Assert.That(expected.ReadLine(), Is.EqualTo(TickDigest.CsvHeader));
            var history = new TickDigest.BattleHistory();
            while (true)
            {
                var state = game.State;
                string row = TickDigest.CaptureBattle(game.Manager, game.Match, history).CsvRow();
                rows.WriteLine(row);
                if (expected != null && expected.ReadLine() != row)
                    Assert.Fail($"{map} 第 {state.Tick} 刻与基准摘要不符。");
                if (state.Tick % 300 == 0) rows.Flush();
                if (state.Finished || state.Tick >= last) break;
                game.Step();
            }
            var end = game.State;
            game.AssertAssassination();
            Assert.That(end.Tick, Is.EqualTo(last));
            if (expected != null) Assert.That(expected.ReadLine(), Is.Null);
            rows.Flush();
            var source = new Source {
                revision = Environment.GetEnvironmentVariable("RTS_FILM_REVISION"),
                exporterSha256 = Environment.GetEnvironmentVariable("RTS_FILM_EXPORTER"),
                kind = "CaptureBattle", map = start.Map, seed = start.Seed, seats = start.SeatsPerTeam,
                opening = start.Opening, scenario = start.Scenario, tickRate = start.TickRate,
                tick = end.Tick, finished = end.Finished, winner = end.WinningTeam, shots = end.NextShotId
            };
            string receipt = JsonUtility.ToJson(source);
            File.WriteAllText(Path.Combine(folder, "source.json"), receipt);
            TestContext.WriteLine(receipt);
        }
    }
}
