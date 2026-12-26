using System;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasSegmentTests
    {
        [Serializable]
        sealed class Frame
        {
            public int scale, seconds, winner;
            public uint seed, ticks, tick;
            public bool finished;
            public string stop, digest;
        }

        static string Stop(bool finished, uint tick, uint limit, long now, long until)
        {
            if (finished) return "finished";
            if (tick >= limit) return "tick_limit";
            return now >= until ? "time_limit" : null;
        }

        [Test, Timeout(86400000)]
        public void CaptureOne()
        {
            string Read(string field) => Environment.GetEnvironmentVariable("RTS_ATLAS_SEGMENT_" + field);
            var check = Read("CHECK");
            var root = Read("OUT");
            if (check == null && root == null)
            {
                // 常规回归只检查边界，不启动对局。
                Assert.That(Stop(false, 9, 10, 19, 20), Is.Null);
                Assert.That(Stop(false, 9, 10, 20, 20), Is.EqualTo("time_limit"));
                Assert.That(Stop(false, 10, 10, 20, 20), Is.EqualTo("tick_limit"));
                Assert.That(Stop(true, 10, 10, 20, 20), Is.EqualTo("finished"));
                return;
            }

            Assert.That(check, Is.EqualTo("1"));
            Assert.That(root, Is.Not.Null.And.Not.Empty);
            Assert.That(Path.IsPathFullyQualified(root) && Directory.Exists(root), Is.True);
            Assert.That(Directory.GetFileSystemEntries(root), Is.Empty);
            var until = long.Parse(Read("UNTIL"));
            var frame = new Frame
            {
                scale = int.Parse(Read("SCALE")), seed = uint.Parse(Read("SEED")),
                ticks = uint.Parse(Read("TICKS")), seconds = int.Parse(Read("SECONDS"))
            };
            var config = AtlasOpeningFixture.Config(frame.scale, frame.seed, AtlasOpeningVersion.Encounters);
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            using var game = new SpectatorEntryFixture(config, catalog);
            while (true)
            {
                var state = game.State;
                frame.stop = Stop(state.Finished, state.Tick, frame.ticks,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), until);
                if (frame.stop != null)
                {
                    frame.tick = state.Tick;
                    frame.finished = state.Finished;
                    frame.winner = state.WinningTeam;
                    frame.digest = TickDigest.Capture(game.Manager, game.Match).CsvRow();
                    var path = Path.Combine(root, "final.json");
                    File.WriteAllText(path + ".tmp", JsonUtility.ToJson(frame));
                    File.Move(path + ".tmp", path);
                    Assert.That(state.Tick, Is.LessThanOrEqualTo(frame.ticks));
                    if (state.Finished) game.AssertAssassination();
                    return;
                }
                game.Step();
            }
        }
    }
}
