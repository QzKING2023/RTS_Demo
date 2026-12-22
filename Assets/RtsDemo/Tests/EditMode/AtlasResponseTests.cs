using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasResponseTests
    {
        static CombatTestWorld Start(ushort enemy)
        {
            var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 5, 175, 106, 106, 107, 108, 109, 109),
                CombatTestWorld.Funded(4, 26, 5, 175, enemy)
            }, 32, 14, deposits: new[] { new int2(3, 3) });
            w.Place(w.Units[1], 22, 14);
            w.Place(w.Units[2], 22, 30);
            w.Place(w.Units[3], 14, 14);
            w.Place(w.Units[4], 34, 22);
            w.Place(w.Units[5], 34, 34);
            w.Place(w.Units[6], 46, 34);
            w.StepEconomy(15);
            w.EnableAi(17, 0);
            return w;
        }

        static void Observe(CombatTestWorld w, IntelMask mask, float2 position)
        {
            w.Manager.SetComponentData(w.Units[8], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = mask, Position = position }
            });
            w.StepAiFull();
        }

        [Test]
        public void OnlyIdentifiedAircraftDivertPaidTankWorkToFighters()
        {
            using var w = Start(128);
            Observe(w, IntelMask.Radar, new float2(70, 22));
            w.StepEconomy(14);
            Assert.That(w.Orders[0].UnitId, Is.EqualTo(111));
            Assert.That(w.Orders[0].InvestedMass, Is.Positive);
            Observe(w, IntelMask.Optical, new float2(70, 22));
            Assert.That(w.Manager.GetComponentData<UniversalFactoryState>(w.Units[4]).Retooling, Is.True);
            w.StepEconomy(90);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            var fighter = w.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 105);
            Assert.That(fighter.InvestedMass, Is.Positive);
            Assert.That(fighter.InvestedEnergy, Is.Positive);
        }

        [Test]
        public void NearbyGroundAttackStartsFortressAndOnlyOneGunSite()
        {
            using var w = Start(111);
            Observe(w, IntelMask.Optical, w.Pose(0).Position + new float2(12, 0));
            var orders = w.Orders.AsNativeArray().ToArray();
            var fortress = orders.Single(o => o.Kind == WorkKind.CoreSpecialization);
            Assert.That(fortress.Specialization, Is.EqualTo(AtlasCoreForm.Fortress));
            Assert.That(fortress.InvestedMass, Is.Positive);
            var gun = orders.Single(o => o.Kind == WorkKind.Construction);
            Assert.That(gun.UnitId, Is.EqualTo(145));
            Assert.That(gun.SiteId, Is.Positive);
        }

        [Test]
        public void DistantSightingsBuildRadarAndLeaveSingleMineCoreOrdinary()
        {
            using var w = Start(111);
            Observe(w, IntelMask.Optical, new float2(90, 22));
            var orders = w.Orders.AsNativeArray().ToArray();
            Assert.That(orders.Any(o => o.Kind == WorkKind.CoreSpecialization), Is.False);
            var radar = orders.Single(o => o.Kind == WorkKind.Construction);
            Assert.That(radar.UnitId, Is.EqualTo(154));
            Assert.That(radar.SiteId, Is.Positive);
            Assert.That(radar.InvestedEnergy, Is.Positive);
        }
    }
}
