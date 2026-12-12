using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.SpaceLab;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class SpaceLabTests
    {
        static UnitCatalogAsset Catalog => AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(
            "Assets/RtsDemo/Units/DefaultUnitCatalog.asset");

        [Test]
        public void CoastTracksBothCommittedCentersAndTerrainMinimum()
        {
            using var run = new SpaceTrial(Catalog, LabCase.Coast);
            Assert.That(run.Pose.Center, Is.EqualTo(new float3(6, 4.5f, 6)));
            for (int i = 1; i <= 208; i++)
            {
                run.Step();
                Assert.That(run.Partner.Center, Is.EqualTo(new float3(6 + i * .25f, 9, 6)));
                Assert.That(run.Pose.Position, Is.EqualTo(run.Partner.Position));
                if (i == 100) Assert.That(run.Pose.Elevation, Is.EqualTo(7.5f));
            }
            Assert.That(run.AtGoal);
            Assert.That(run.Minimum.Gap, Is.EqualTo(.7f).Within(.0001f));
            Assert.That(run.PartnerMinimum.Gap, Is.EqualTo(2.5f).Within(.0001f));
        }

        [TestCase(LabCase.Channel, LabOptions.None, 1)]
        [TestCase(LabCase.Channel, LabOptions.Deep, 4)]
        [TestCase(LabCase.Channel, LabOptions.Deep | LabOptions.Closed, -1)]
        [TestCase(LabCase.Channel, LabOptions.Tight | LabOptions.Closed, -1)]
        [TestCase(LabCase.Shoal, LabOptions.Deep, -1)]
        [TestCase(LabCase.Shoal, LabOptions.Deep | LabOptions.Flat, 0)]
        public void DirectProbeIsIndependentOfTheCommittedRoute(LabCase scenario, LabOptions options, int row)
        {
            using var run = new SpaceTrial(Catalog, scenario, options);
            int crossed = -1;
            for (int i = 0; i < 72 && !run.AtGoal; i++)
            {
                run.Step();
                var p = run.Pose.Position;
                if ((int)(p.x / 4) == (scenario == LabCase.Channel ? 4 : 3)) crossed = (int)(p.y / 4);
            }
            Assert.That(crossed, Is.EqualTo(row));
            Assert.That(run.AtGoal, Is.EqualTo(row != -1));
            if (scenario == LabCase.Shoal && row == -1)
            {
                Assert.That(run.DirectBlock.Reason, Is.EqualTo(PlacementBlock.DiveDepth));
                Assert.That(run.DirectBlock.BlockedAt, Is.EqualTo(new float2(9, 2)));
                Assert.That(run.RejectedStep, Is.EqualTo(4));
                Assert.That(run.DirectMinimum.Gap, Is.EqualTo(-1));
                Assert.That(run.DirectMinimum.Position.x, Is.EqualTo(12));
            }
            if (scenario == LabCase.Channel && row != 1)
            {
                Assert.That(run.DirectBlock.Reason, Is.EqualTo(options.HasFlag(LabOptions.Tight)
                    ? PlacementBlock.DiveBed : PlacementBlock.DiveDepth));
                Assert.That(run.Passable(new int2(4, 1)), Is.False);
                if (row == -1) Assert.That(run.FirstHold?.Position, Is.EqualTo(new float2(6)));
            }
            TestContext.WriteLine($"End {run.Tick} {run.Pose.Position} minimum {run.Minimum.Gap} T{run.Minimum.Tick} {run.Minimum.Position} direct {run.DirectMinimum.Gap} step {run.DirectMinimum.Tick} {run.DirectMinimum.Position} reject {run.RejectedStep} {run.DirectBlock.BlockedAt}");
        }

        [TestCase(LabCase.AirPair)]
        [TestCase(LabCase.DivePair)]
        public void SpawnAndMovementShareOnlyWhenBothMarginsFit(LabCase scenario)
        {
            foreach (var option in new[] { LabOptions.None, LabOptions.Same, LabOptions.Tight })
            {
                bool share = option == LabOptions.None;
                using var spawn = new SpaceTrial(Catalog, scenario, option | LabOptions.Spawn);
                Assert.That(spawn.Pose.Position, Is.EqualTo(new float2(26, 14)));
                Assert.That(spawn.Partner.Position, Is.EqualTo(new float2(26, share ? 14 : 10)));
                using var run = new SpaceTrial(Catalog, scenario, option);
                Assert.That(run.Conflict.HasValue, Is.EqualTo(!share));
                run.Step();
                if (option == LabOptions.Same) Assert.That(run.PairMargin, Is.GreaterThanOrEqualTo(0));
                else Assert.That(run.Partner.Position, Is.EqualTo(new float2(24, 14)));
                if (share) Assert.That(run.Pose.Position, Is.EqualTo(new float2(26, 14)));
                else Assert.That(run.Pose.Position.x, Is.LessThan(24));
                TestContext.WriteLine($"{option} T1 {run.Pose.Center} peer {run.Partner.Center} first {run.Conflict} margin {run.PairMargin}");
            }
        }

        [Test]
        public void IncreasingOnlyLowerClearanceBlocksTheCoastalOrder()
        {
            using var run = new SpaceTrial(Catalog, LabCase.Coast, LabOptions.Tight);
            for (int i = 0; i < 208; i++) run.Step();
            Assert.That(run.AtGoal, Is.False);
            Assert.That(run.DirectBlock.Reason, Is.EqualTo(PlacementBlock.FlightClearance));
            Assert.That(run.HoldTick, Is.EqualTo(22));
            Assert.That(run.FirstHold?.Position, Is.EqualTo(new float2(11.25f, 6)));
            TestContext.WriteLine($"Hold {run.HoldTick} {run.Pose.Center} reject {run.RejectedStep} {run.DirectBlock.BlockedAt}");
        }

        [Test]
        public void LocalTrialDoesNotChangeTheBatchOrSourceCatalog()
        {
            var source = Catalog;
            var diver = System.Array.Find(source.Definitions, asset => asset.UnitId == 104);
            string before = EditorJsonUtility.ToJson(diver);
            List<TickDigest> Opening(SpaceTrial lab)
            {
                var trace = new List<TickDigest>();
                var request = new BatchMatchRequest(MatchLaunchConfig.CreateDefault(1), 1);
                using var runner = BatchMatchRunner.Start(request, $"Temp/{System.Guid.NewGuid()}.json", source);
                runner.TickCompleted += (manager, match) => trace.Add(TickDigest.Capture(manager, match));
                for (int i = 0; i < 12; i++)
                {
                    lab?.Step();
                    runner.Advance(1);
                }
                Assert.That(runner.Error, Is.Null);
                Assert.That(trace.Count, Is.EqualTo(12));
                return trace;
            }

            var baseline = Opening(null);
            using (var lab = new SpaceTrial(source, LabCase.Channel, LabOptions.Deep))
            {
                Assert.That(lab.Site.Space.Band, Is.EqualTo(HeightBand.Deep));
                Assert.That(TickDigest.FirstDifference(baseline, Opening(lab)), Is.Null);
            }
            Assert.That(EditorJsonUtility.ToJson(diver), Is.EqualTo(before));
        }

        [TestCase(2, 5f)]
        [TestCase(4, 6f)]
        public void SameRampOrderSamplesTheCommittedSiteAfterChangingRise(float rise, float ground)
        {
            using var run = new SpaceTrial(Catalog, rise) { Running = true };
            run.Advance(5);
            Assert.That(run.Tick, Is.EqualTo(150));
            for (int i = 0; i < 10; i++) run.Step();
            Assert.That(run.Tick, Is.EqualTo(160));
            Assert.That(run.Pose.Position.x, Is.EqualTo(34).Within(.001));
            Assert.That(run.Pose.Position.y, Is.EqualTo(18));
            Assert.That(run.Site.Center, Is.EqualTo(run.Pose.Center));
            Assert.That(run.Site.TerrainY, Is.EqualTo(ground).Within(.001));
            Assert.That(run.Site.BottomY, Is.EqualTo(ground).Within(.001));
            Assert.That(run.Site.TopY, Is.EqualTo(ground + 2.6f).Within(.001));
            Assert.That(run.Site.Radius, Is.EqualTo(1.3f));
            run.Running = true;
            run.Advance(6);
            Assert.That(run.Pose.Position, Is.EqualTo(new float2(42, 18)));
            Assert.That(run.Site.BottomY, Is.EqualTo(4 + rise).Within(.001));
        }

        [Test]
        public void PausedLabCommitsOneTickOnlyOnStep()
        {
            using var run = new SpaceTrial(Catalog);
            run.Advance(1);
            Assert.That(run.Tick, Is.Zero);
            Assert.That(run.Pose.Center, Is.EqualTo(new float3(26, 5.3f, 18)));
            run.Step();
            run.Advance(1);
            Assert.That(run.Tick, Is.EqualTo(1));
            Assert.That(run.Pose.Position.x, Is.EqualTo(26.05f).Within(1e-4));
        }
    }
}
