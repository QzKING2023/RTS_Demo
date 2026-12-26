using NUnit.Framework;

namespace RtsDemo.Tests
{
    public class AtlasProductionDemoGuardTests
    {
        [Test]
        public void MissingOrMismatchedEvidenceStopsBeforeLaunch() =>
            Assert.That(DemoPython.Run("evidence"), Is.EqualTo("evidence"));

        [Test]
        public void RejectsLeakageAndInvalidSplits() =>
            Assert.That(DemoPython.Run("splits"), Is.EqualTo("splits"));

        [Test]
        public void ReadbackRejectsMissingRowsAndWrongVersions() =>
            Assert.That(DemoPython.Run("records"), Is.EqualTo("records"));
    }
}
