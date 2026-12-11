using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using RtsDemo.Core;
using RtsDemo.Map;

namespace RtsDemo.Tests
{
    public class MapQueryTests
    {
        [Test]
        public void RampConnectsOnlyItsAlignedEnds()
        {
            var blueprint = new MapBlueprint(new int2(3, 2), 1, 1, 1.5f, MapSymmetry.MirrorX,
                new[] { new MapCell(ElevationTier.Plains), new MapCell(ElevationTier.Plains, RampDirection.PositiveX),
                    new MapCell(ElevationTier.Plateau), new MapCell(ElevationTier.Seabed),
                    new MapCell(ElevationTier.Plateau), new MapCell(ElevationTier.Shallows) },
                System.Array.Empty<int2>());
            using var blob = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            ref var map = ref blob.Value;
            var ramp = new int2(1, 0);
            Assert.That(MapQuery.CanTraverse(ref map, ramp, new int2(2, 0)), Is.True);
            Assert.That(MapQuery.CanTraverse(ref map, new int2(2, 0), ramp), Is.True);
            Assert.That(MapQuery.CanTraverse(ref map, ramp, new int2(0, 0)), Is.True);
            Assert.That(MapQuery.CanTraverse(ref map, ramp, new int2(1, 1)), Is.False);
            Assert.That(MapQuery.CanTraverse(ref map, ramp, new int2(2, 1)), Is.False);
            Assert.That(MapQuery.TryGetSurfaceHeight(ref map, new float2(1.5f, .5f), out var height), Is.True);
            Assert.That(height, Is.EqualTo(2.5f));
            Assert.That(MapQuery.TryGetElevationTier(ref map, new int2(-1, 0), out _), Is.False);
            foreach (var (cell, tier) in new[] { (new int2(0, 1), 0), (new int2(2, 1), 1), (ramp, 2), (new int2(2, 0), 3) })
            {
                Assert.That(MapQuery.TryGetElevationTier(ref map, cell, out var actual), Is.True);
                Assert.That((int)actual, Is.EqualTo(tier));
            }
        }

        [TestCase(2.8f, true)]
        [TestCase(3f, true)]
        [TestCase(3.3f, false)]
        public void BallisticPathComparedAgainstCliffLip(float lipHeight, bool blocked)
        {
            var blueprint = new MapBlueprint(new int2(3, 1), 1, 1, 1.5f, MapSymmetry.MirrorX,
                new[] { new MapCell(ElevationTier.Plains), new MapCell(ElevationTier.Plateau),
                    new MapCell(ElevationTier.Plains) }, System.Array.Empty<int2>());
            using var blob = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            ref var map = ref blob.Value;
            Assert.That(MapQuery.CanTraverse(ref map, new int2(0, 0), new int2(1, 0)), Is.False);
            Assert.That(MapQuery.IsBallisticPathBlocked(ref map,
                new float3(.5f, lipHeight - .375f, .5f), new float3(1, 1, 0), 1, 1.5f), Is.EqualTo(blocked));
        }
    }
}
