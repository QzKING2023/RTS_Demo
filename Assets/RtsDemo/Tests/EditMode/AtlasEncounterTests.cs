using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;

namespace RtsDemo.Tests
{
    public class AtlasEncounterTests
    {
        [Test]
        public void OrdinaryMatchesUseEncountersWithoutChangingDedicatedScenarios()
        {
            var launch = MatchLaunchConfig.CreateDefault(1, MapPreset.CanisFjord);
            Assert.That(launch.AtlasOpening, Is.EqualTo(AtlasOpeningVersion.Encounters));
            Assert.That(launch.Validate(out var error), Is.True, error);
            Assert.That(launch.Clone().AtlasOpening, Is.EqualTo(launch.AtlasOpening));
            Assert.That(MatchLaunchConfig.CreateScale4v4().AtlasOpening, Is.EqualTo(AtlasOpeningVersion.Spectator));
        }
    }
}
