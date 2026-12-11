using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;

namespace RtsDemo.Tests
{
    public class LargeMatchProductionTests
    {
        [Test, Timeout(480000)]
        public void Seed42SustainsThreeThousandMobilesInCombatThenFinishes()
        {
            var config=MatchLaunchConfig.CreateDefault(4,MapPreset.TwinStraits,42);
            var spectator=new MatchEntryParityTests.Evidence();
            using var game=new SpectatorEntryFixture(config);
            using var metrics=new ClashMetricsSampler(game.Manager,game.Match);
            int ticks=0, maximum=0, projectilePeak=0;
            uint lastFire=0, lastAlphaDamage=0, lastBravoDamage=0;
            const int duration=60*MatchState.TickRate;
            while (!game.State.Finished && game.State.Tick<36000)
            {
                game.Step();
                if(game.State.Tick%30==0 || game.State.Finished)
                    spectator.Observe(game.Manager,game.Match,game.State.Tick);
                var s=metrics.Sample();
                maximum=System.Math.Max(maximum,s.LiveMobileUnits);
                if(ticks==duration) continue;
                if(s.ShotsFired>0) lastFire=s.Tick;
                if(s.DamageDealtByTeam.x>0) lastAlphaDamage=s.Tick;
                if(s.DamageDealtByTeam.y>0) lastBravoDamage=s.Tick;
                if(ticks==0 && (s.LiveMobileUnits<3000 || s.TickPeakInFlightProjectiles==0 ||
                    lastAlphaDamage==0 || lastBravoDamage==0 || s.Tick-lastAlphaDamage>=30 || s.Tick-lastBravoDamage>=30)) continue;

                Assert.That(s.LiveMobileUnits,Is.GreaterThanOrEqualTo(3000),$"Population dip at tick {s.Tick}");
                Assert.That(s.LiveSeats,Is.EqualTo(8));
                Assert.That(s.MobileFactionMask,Is.EqualTo(7));
                for(int i=0;i<8;i++) Assert.That(s.MobileUnitsBySeat[i],Is.Positive);
                // Allow reload cycles while requiring both teams to keep dealing damage.
                Assert.That(s.Tick-lastFire,Is.LessThan(5*MatchState.TickRate));
                Assert.That(s.Tick-lastAlphaDamage,Is.LessThan(5*MatchState.TickRate));
                Assert.That(s.Tick-lastBravoDamage,Is.LessThan(5*MatchState.TickRate));
                projectilePeak=System.Math.Max(projectilePeak,s.TickPeakInFlightProjectiles);
                ticks++;
            }
            Assert.That(ticks,Is.EqualTo(duration),$"Highest live mobile count was {maximum} at seed 42.");
            Assert.That(projectilePeak,Is.Positive);
            game.AssertAssassination();
            MatchEntryParityTests.AssertBatchParity(config,game,spectator);
        }
    }
}
