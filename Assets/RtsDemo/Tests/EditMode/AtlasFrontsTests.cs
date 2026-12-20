using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFrontsTests
    {
        static CombatTestWorld Battle()
        {
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 101, 111, 111),
                CombatTestWorld.Funded(1, 18, 6, 101, 107),
                CombatTestWorld.Funded(2, 29, 6, 101),
                CombatTestWorld.Funded(4, 47, 6, 101, 111, 111),
                CombatTestWorld.Funded(5, 47, 12, 101),
                CombatTestWorld.Funded(6, 47, 18, 101)
            }, 52, 24);
            g.EnableAi(73, 0, 1, 2);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            g.Place(g.Units[1], 18, 26);
            g.Place(g.Units[2], 30, 26);
            g.Place(g.Units[4], 74, 66);
            return g;
        }

        static void See(CombatTestWorld g, int slot, float x, float y)
        {
            g.Manager.SetComponentData(g.Units[slot], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(x, y) }
            });
        }

        static T[] Rows<T>(CombatTestWorld g) where T : unmanaged, IBufferElementData =>
            g.Manager.GetBuffer<T>(g.Match, true).AsNativeArray().ToArray();

        [Test]
        public void OneSpareTankDefendsTheCoreEvenWhenTheMineCalledFirst()
        {
            using var g = Battle();
            See(g, 7, 82, 66);
            See(g, 8, 126, 26);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            var calls = rows.Where(x => x.Phase == AtlasSupportPhase.Requested).ToArray();
            Assert.That(calls.Select(x => x.Kind), Is.EqualTo(new[] { AtlasSupportKind.Mine, AtlasSupportKind.Core }));
            var reply = rows.Single(x => x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(reply.Kind, Is.EqualTo(AtlasSupportKind.Core), "两处都已在敌军射程内，先保住指挥核心。");
            Assert.That((reply.Seat, reply.Available, reply.Retained), Is.EqualTo(((byte)0, 1, 1)));
            Assert.That(rows.Single(x => x.Seat == 0 && x.Phase == AtlasSupportPhase.Declined).Reason,
                Is.EqualTo(AtlasTacticalReason.OtherFront));
            var options = Rows<AtlasTacticalOption>(g).Where(x =>
                x.Actor == reply.Actor && x.Task == AtlasTacticalTask.Support && x.Eligible).ToArray();
            Assert.That(options.Select(x => x.Wave), Is.EquivalentTo(calls.Select(x => x.RequestId)));
            var decisions = Rows<AtlasTacticalDecision>(g);
            Assert.That(decisions.Select(x => x.Actor), Is.Unique);
            Assert.That(decisions.Single(x => x.Actor == reply.Actor).Choice.Wave, Is.EqualTo(reply.RequestId));
            Assert.That(decisions.Single(x => x.Actor == 2).Reason, Is.EqualTo(AtlasTacticalReason.HomeGuard));
        }
    }
}
