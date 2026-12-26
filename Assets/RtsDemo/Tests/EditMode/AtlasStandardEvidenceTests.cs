using NUnit.Framework;

namespace RtsDemo.Tests
{
    public class AtlasStandardEvidenceTests
    {
        [Test]
        public void AcceptsVerifiedEvidence() =>
            Assert.That(DemoPython.Run("verified"), Is.EqualTo("verified"));

        [Test]
        public void RejectsMissingOrStaleEvidence() =>
            Assert.That(DemoPython.Run("missing"), Is.EqualTo("missing"));

        [Test]
        public void RejectsWrongGitTrees() =>
            Assert.That(DemoPython.Run("trees"), Is.EqualTo("trees"));

        [Test]
        public void RejectsTruncatedOrMixedSeries() =>
            Assert.That(DemoPython.Run("mixed"), Is.EqualTo("mixed"));

        [Test]
        public void ReplaysTeacherAndRejectsLeakage() =>
            Assert.That(DemoPython.Run("replay"), Is.EqualTo("replay"));
    }
}
