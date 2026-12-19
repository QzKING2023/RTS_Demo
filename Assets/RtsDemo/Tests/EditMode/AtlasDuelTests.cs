using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Collections;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AtlasDuelTests
    {
        static UnitCatalogAsset Catalog =>
            AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");

        [Test]
        public void OrdinaryDuelUsesTheOriginalFjordDeployment()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(73);
            Assert.That(config.Validate(out var error), Is.True, error);
            Assert.That(config.Seed, Is.EqualTo(73u));
            Assert.That(config.MapPreset, Is.EqualTo(MapPreset.CanisFjord));
            Assert.That(config.AtlasOpening, Is.EqualTo(AtlasOpeningVersion.Encounters));
            Assert.That(MatchLaunchConfig.AtlasDuelRevision, Is.Not.Empty);
            Assert.That(config.Scenario, Is.Null);
            Assert.That(config.TestMapOverride, Is.Null);
            CollectionAssert.AreEqual(new byte[] { 0, 4 }, config.GetAiControlledSeatIndices());

            using var catalog = UnitCatalogBlob.Create(Catalog, Allocator.Persistent);
            var setup = config.BuildMatchSetup(config.BuildMap(), catalog);
            MapPresetSpec.TryGetCompetitiveDefinition(MapPreset.CanisFjord, out var map);
            foreach (var seat in setup.Seats)
            {
                Assert.That(seat.TeamIndex, Is.EqualTo(seat.SeatIndex / 4));
                Assert.That(seat.Faction, Is.EqualTo(Faction.Atlas));
                Assert.That(seat.Anchor, Is.EqualTo(map.SeatAnchors[0].ForTeam(seat.TeamIndex)));
                Assert.That(seat.StartingMass, Is.EqualTo(210));
                Assert.That(seat.StartingEnergy, Is.EqualTo(720));
                Assert.That(seat.Loadout, Has.Length.EqualTo(1));
                Assert.That(seat.Loadout[0].UnitId, Is.EqualTo(101));
                Assert.That(seat.Loadout[0].Count, Is.EqualTo(1));
            }
        }
    }
}
