using NUnit.Framework;
using RtsDemo.SpaceLab;
using RtsDemo.Units;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class SpaceLabTests
    {
        static UnitCatalogAsset Catalog => AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(
            "Assets/RtsDemo/Units/DefaultUnitCatalog.asset");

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
