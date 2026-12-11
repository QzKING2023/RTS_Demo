using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasAutonomousMatchTests
    {
        static (MatchState match,uint[] eliminations,AiDoctrineEvent[] events) Run(int count,bool reverse)
        {
            var seats=new SeatSetup[2*count];
            var deposits=new int2[seats.Length];
            for(int team=0;team<2;team++)
            for(int slot=0;slot<count;slot++)
            {
                int i=team*count+slot, x=team==0?3:24, y=3+5*slot;
                seats[i]=CombatTestWorld.Funded((byte)(team*4+slot),x,y);
                deposits[i]=new int2(x,y+1);
            }
            using var w=new CombatTestWorld(seats,28,6+5*count,deposits:deposits,reverseAllocation:reverse);
            w.EnableAi(42,seats.Select(s=>s.SeatIndex).ToArray());
            for(int i=0;i<36000 && !w.State.Finished;i++) w.StepAiFull();
            var state=w.State;
            Assert.That(state.Finished,Is.True,"Match timed out at tick "+state.Tick);
            Assert.That(state.WinningTeam,Is.InRange(0,1));
            var result=w.Manager.GetBuffer<SeatState>(w.Match).AsNativeArray().ToArray();
            Assert.That(result.Where(s=>s.TeamIndex!=state.WinningTeam).All(s=>s.LiveCores==0 && s.EliminationTick>0),Is.True);
            Assert.That(result.Any(s=>s.TeamIndex==state.WinningTeam && s.LiveCores>0),Is.True);
            return (state,result.Select(s=>s.EliminationTick).ToArray(),w.Events);
        }
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void AutonomousAssassinationReplaysAcrossAllocationOrders(int count)
        {
            var first=Run(count,false);
            var replay=Run(count,true);
            Assert.That(replay.match.WinningTeam,Is.EqualTo(first.match.WinningTeam));
            Assert.That(replay.match.Tick,Is.EqualTo(first.match.Tick));
            CollectionAssert.AreEqual(first.eliminations,replay.eliminations);
            CollectionAssert.AreEqual(first.events,replay.events);
        }
    }
}
