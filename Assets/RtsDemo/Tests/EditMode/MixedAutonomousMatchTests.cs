using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class MixedAutonomousMatchTests
    {
        static (MatchState match,uint[] eliminations,AiDoctrineEvent[] events) Run(int count,int rotation,bool reverse)
        {
            var seats=new SeatSetup[2*count];
            var deposits=new int2[seats.Length];
            for(int team=0;team<2;team++)
            for(int slot=0;slot<count;slot++)
            {
                int i=team*count+slot, x=team==0?3:24, y=3+5*slot;
                seats[i]=CombatTestWorld.Funded((byte)(team*4+slot),x,y);
                var faction=(RtsDemo.Core.Faction)((slot+(count==2?2:1)*team+rotation)%3);
                seats[i].Faction=faction;
                seats[i].Loadout=new[]{new StartingUnit {UnitId=(ushort)(101+100*(int)faction),Count=1}};
                deposits[i]=new int2(x,y+1);
            }
            using var w=new CombatTestWorld(seats,28,6+5*count,deposits:deposits,reverseAllocation:reverse);
            w.EnableAi(42,seats.Select(s=>s.SeatIndex).ToArray());
            for(int i=0;i<36000 && !w.State.Finished;i++) w.StepAiFull();
            var state=w.State;
            if(!state.Finished)
            {
                var eventsAtTimeout=w.Events;
                var seatsAtTimeout=w.Manager.GetBuffer<SeatState>(w.Match).AsNativeArray().ToArray();
                var detail=seatsAtTimeout.Select(seat=>
                {
                    var last=eventsAtTimeout.LastOrDefault(e=>e.SeatIndex==seat.SeatIndex && e.EventKind==AiEventKind.ObjectiveAssigned);
                    var production=eventsAtTimeout.LastOrDefault(e=>e.SeatIndex==seat.SeatIndex && e.EventKind==AiEventKind.ProductionOrdered);
                    return $"seat {seat.SeatIndex} {seat.Faction}, cores {seat.LiveCores}, last goal {last.TargetCell} at {last.Tick}, last product {production.UnitId} at {production.Tick}";
                });
                Assert.Fail($"Match timed out at tick {state.Tick}. "+string.Join(" | ",detail));
            }
            Assert.That(state.WinningTeam,Is.InRange(0,1));
            var result=w.Manager.GetBuffer<SeatState>(w.Match).AsNativeArray().ToArray();
            Assert.That(result.Where(s=>s.TeamIndex!=state.WinningTeam).All(s=>s.LiveCores==0 && s.EliminationTick>0),Is.True);
            Assert.That(result.Any(s=>s.TeamIndex==state.WinningTeam && s.LiveCores>0),Is.True);
            var events=w.Events;
            for(int i=0;i<events.Length;i++)
            {
                Assert.That(events[i].Sequence,Is.EqualTo(i+1));
                Assert.That(events[i].MatchTimeSeconds,Is.EqualTo(events[i].Tick/(double)MatchState.TickRate));
                var seat=result.Single(s=>s.SeatIndex==events[i].SeatIndex);
                Assert.That(events[i].TeamIndex,Is.EqualTo(seat.TeamIndex));
                Assert.That(events[i].Faction,Is.EqualTo(seat.Faction));
                var required=events[i].EventKind switch {
                    AiEventKind.TierRequested=>AiEventFields.Actor|AiEventFields.Tier,
                    AiEventKind.MotherMassFission or AiEventKind.SubCoreDeployed=>AiEventFields.Actor|AiEventFields.Product|AiEventFields.Location,
                    AiEventKind.LatticeDisconnected or AiEventKind.MotherMassDegeneration=>AiEventFields.Actor|AiEventFields.Location,
                    _=>(AiEventFields)0 };
                Assert.That(events[i].ValidFields & required,Is.EqualTo(required));
                if(i>0) Assert.That(events[i].Tick,Is.GreaterThanOrEqualTo(events[i-1].Tick));
            }
            foreach(var seat in result)
                Assert.That(events.Any(e=>e.SeatIndex==seat.SeatIndex && e.EventKind!=AiEventKind.SeatEliminated),Is.True);
            foreach(var seat in result.Where(s=>s.LiveCores==0))
                Assert.That(events.Count(e=>e.EventKind==AiEventKind.SeatEliminated && e.SeatIndex==seat.SeatIndex && e.Tick==seat.EliminationTick),Is.EqualTo(1));
            return (state,result.Select(s=>s.EliminationTick).ToArray(),events);
        }
        [TestCase(1,0), TestCase(1,1), TestCase(1,2)]
        [TestCase(2,0)]
        [TestCase(3,0)]
        [TestCase(4,0)]
        public void AutonomousAssassinationReplaysAcrossAllocationOrders(int count,int rotation)
        {
            var first=Run(count,rotation,false);
            var replay=Run(count,rotation,true);
            Assert.That(replay.match.WinningTeam,Is.EqualTo(first.match.WinningTeam));
            Assert.That(replay.match.Tick,Is.EqualTo(first.match.Tick));
            CollectionAssert.AreEqual(first.eliminations,replay.eliminations);
            CollectionAssert.AreEqual(first.events,replay.events);
        }
    }
}
