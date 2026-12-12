using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class SpaceReplayTests
    {
        const string Archive = "docs/replays/50a3830/";

        // Pin only the #41 investigation. Future map / catalog changes may move this encounter.
        static void CheckFirstHealthChange(MatchLaunchConfig config, bool restore)
        {
            using var game = new SpectatorEntryFixture(config);
            while (game.State.Tick < 920) game.Step();
            var manager = game.Manager;
            using var query = manager.CreateEntityQuery(typeof(SimId));
            using var units = query.ToEntityArray(Allocator.Temp);
            var target = units.Single(e => manager.GetComponentData<SimId>(e).Value == 18);
            var actor = units.Single(e => manager.GetComponentData<SimId>(e).Value == 19);
            if (restore)
            {
                // Change only XZ after the encounter with SimId 8. Source: #29 Movement,19 at Tick 920.
                var pose = manager.GetComponentData<UnitPose>(actor);
                pose.Position = new float2(113.654808f, 41.0907249f);
                manager.SetComponentData(actor, pose);
            }

            while (game.State.Tick < 1530) game.Step();
            uint fired = 0;
            while (game.State.Tick < 1553 && manager.GetComponentData<Health>(target).Current == 65)
            {
                game.Step();
                foreach (var shot in manager.GetBuffer<Projectile>(game.Match, true))
                    if (shot.SourceId == 19 && shot.LaunchTick == game.State.Tick)
                    {
                        Assert.That(manager.GetComponentData<WeaponState>(actor).TargetId, Is.EqualTo(18));
                        fired = game.State.Tick;
                    }
            }
            TestContext.WriteLine($"Restore #29 XZ = {restore}, launch {fired}, HP change {game.State.Tick}");
            Assert.That(fired, Is.EqualTo(restore ? 1541 : 1540));
            Assert.That(game.State.Tick, Is.EqualTo(restore ? 1552 : 1551));
            Assert.That(manager.GetComponentData<Health>(target).Current, Is.EqualTo(40));
        }

        [Test]
        public void ArchivedInputsExposeTheOldShoalBlockAndMatchOutcome()
        {
            var controlled = File.ReadAllText(Archive + "controlled.csv");
            StringAssert.Contains("90,Passage,1,True", controlled);
            StringAssert.Contains("90,Passage,2,False", controlled);
            StringAssert.Contains("90,Passage,3,True", controlled);
            using var match = ReadMatch(Archive + "twin-straits.csv.gz");
            string last = null;
            while (match.ReadLine() is string row) last = row;
            Assert.That(last, Is.EqualTo("17016,Winner,0"));
        }

        [Test, Timeout(180000)]
        public void TwinStraitsRecordsCommittedEventsThroughAssassination()
        {
            const string path = "Logs/twin-straits.csv.gz";
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42);
            if (Environment.GetEnvironmentVariable("RTS_CHECK_B0_41") == "1")
            {
                CheckFirstHealthChange(config, false);
                CheckFirstHealthChange(config, true);
            }
            using var game = new SpectatorEntryFixture(config);
            using (var output = new StreamWriter(new GZipStream(File.Create(path), CompressionMode.Compress)))
            {
                var recorder = new SpaceReplay(output);
                recorder.Capture(game.Manager, game.Match);
                while (!game.State.Finished && game.State.Tick < 36000)
                {
                    game.Step();
                    recorder.Capture(game.Manager, game.Match);
                }
            }
            game.AssertAssassination();
            TestContext.WriteLine($"Tick {game.State.Tick}, winning team {game.State.WinningTeam}");
            using var replay = ReadMatch(path);
            using var reference = ReadMatch(Archive + "twin-straits.csv.gz");
            Compare(reference, replay);
        }

        static StreamReader ReadMatch(string path) =>
            new(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));

        static void Compare(TextReader reference, TextReader replay)
        {
            var difference = SpaceReplay.FirstDifference(reference, replay);
            TestContext.WriteLine(difference ?? "Identical to 50a3830");
            if (Environment.GetEnvironmentVariable("RTS_VERIFY_50A3830") == "1")
                Assert.That(difference, Is.Null);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void RampAndShoalPassageIsIndependentOfDisplayScale(float scale)
        {
            var baseline = new StringWriter();
            var replay = new StringWriter();
            SpaceReplay.Controlled(baseline);
            SpaceReplay.Controlled(replay, visualScale: scale);
            string trace = baseline.ToString();
            File.WriteAllText("Logs/controlled.csv", trace);
            using var reference = File.OpenText(Archive + "controlled.csv");
            Compare(reference, new StringReader(trace));
            StringAssert.Contains("90,Passage,1,True", trace);
            StringAssert.Contains("90,Passage,3,True", trace);
            Assert.That(SpaceReplay.FirstDifference(new StringReader(trace),
                new StringReader(replay.ToString())), Is.Null);
        }

        [Test]
        public void RedirectOnTickThreeLocatesFirstMovementChange()
        {
            var baseline = new StringWriter();
            var redirect = new StringWriter();
            SpaceReplay.Controlled(baseline);
            SpaceReplay.Controlled(redirect, redirect: true);
            var difference = SpaceReplay.FirstDifference(
                new StringReader(baseline.ToString()), new StringReader(redirect.ToString()));
            TestContext.WriteLine(difference);
            StringAssert.StartsWith("Tick 3 Movement", difference);
        }
    }
}
