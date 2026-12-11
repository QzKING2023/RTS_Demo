using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class MapGenerationTests
    {
        [TestCase(MapSymmetry.MirrorX, 32, 25)]
        [TestCase(MapSymmetry.MirrorZ, 33, 24)]
        [TestCase(MapSymmetry.Rotational180, 33, 25)]
        public void SeededBattlefieldHasSymmetricTiersRampsAndDeposits(MapSymmetry symmetry, int width, int depth)
        {
            var size = new int2(width, depth);
            var map = SymmetricMapGenerator.Generate(size, 42, symmetry);
            var repeat = SymmetricMapGenerator.Generate(size, 42, symmetry);
            Assert.That(MapValidator.Validate(map), Is.Empty);
            Assert.That(repeat.Cells.ToArray(), Is.EqualTo(map.Cells.ToArray()));
            Assert.That(repeat.MassDeposits.ToArray(), Is.EqualTo(map.MassDeposits.ToArray()));
            Assert.That(map.Cells.ToArray().Select(cell => cell.Tier).Distinct().Count(), Is.EqualTo(4));
            Assert.That(map.Cells.ToArray().Any(cell => cell.Ramp != RampDirection.None), Is.True);
            for (int z = 0; z < depth; z++)
            for (int x = 0; x < width; x++)
            {
                var p = new int2(x, z);
                var counterpart = map[Partner(symmetry, size, p)];
                Assert.That(counterpart.Tier, Is.EqualTo(map[p].Tier));
                string direction = map[p].Ramp.ToString();
                if (symmetry != MapSymmetry.MirrorZ && direction.EndsWith("X") ||
                    symmetry != MapSymmetry.MirrorX && direction.EndsWith("Z"))
                    direction = (direction.StartsWith("Positive") ? "Negative" : "Positive") + direction[^1];
                Assert.That(counterpart.Ramp.ToString(), Is.EqualTo(direction));
            }
            var deposits = map.MassDeposits.ToArray();
            Assert.That(deposits.Distinct().Count(), Is.EqualTo(deposits.Length));
            Assert.That(deposits.Any(p => map[p].Tier == ElevationTier.Seabed), Is.True);
            Assert.That(deposits.Any(p => map[p].Tier == ElevationTier.Plains), Is.True);
            foreach (var p in deposits)
                Assert.That(deposits, Does.Contain(Partner(symmetry, size, p)));
        }

        [TestCase("222/202/222", true)]
        [TestCase("212/222/212", false)]
        [TestCase("102/212/220", false)]
        [TestCase("222/222/222", false)]
        [TestCase("212/010/212", false)]
        [TestCase("112/112/112", true)]
        public void ValidatorRejectsDisconnectedDomainsAndAcceptsInlandChannel(string rows, bool valid)
        {
            var cells = rows.Where(char.IsDigit).Select(c => new MapCell((ElevationTier)(c - '0'))).ToArray();
            var map = new MapBlueprint(new int2(3, 3), 1, 1, 1.5f, MapSymmetry.MirrorZ,
                cells, System.Array.Empty<int2>());
            Assert.That(MapValidator.Validate(map).Count == 0, Is.EqualTo(valid));
        }

        private static int2 Partner(MapSymmetry symmetry, int2 size, int2 p) => new(
            symmetry == MapSymmetry.MirrorZ ? p.x : size.x - 1 - p.x,
            symmetry == MapSymmetry.MirrorX ? p.y : size.y - 1 - p.y);
    }
}

