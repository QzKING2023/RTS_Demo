using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasBlindImpactTests
    {
        static CombatTestWorld Patrol()
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 13, 27, 175, 111, 111, 124, 113, 106, 108, 109),
                    CombatTestWorld.Funded(4, 70, 32, 175, 111)
                }
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            // A detached tank is the only observer of a damaged enemy on the original fjord.
            game.Place(game.Units[1], 102, 86);
            game.Place(game.Units[9], 110, 86);
            game.Manager.SetComponentData(game.Units[9], new Health { Current = 12 });
            ParkEnemy(game, 8);
            ParkEnemy(game, 9);
            return game;
        }

        static void ParkEnemy(CombatTestWorld game, int index)
        {
            var p = game.Pose(index).Position;
            game.Manager.SetComponentData(game.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(p / game.Map.CellSize), HasDestination = true, Destination = p
            });
            game.Manager.SetComponentData(game.Units[index], new WeaponState { NextFireTick = uint.MaxValue });
        }

        static T[] Read<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        [TestCase(AtlasOpeningVersion.Encounters, 0)]
        [TestCase(AtlasOpeningVersion.Encounters, 1)]
        [TestCase(AtlasOpeningVersion.Encounters, 2)]
        [TestCase(AtlasOpeningVersion.Reinforcements, 0)]
        public void EqualRangeSignalsUseOnlyLegalTiesAndKeepOpticalAndLegacyRules(AtlasOpeningVersion version, int optical)
        {
            if (!version.IsSupported())
            {
                var retired = AtlasOpeningFixture.Config(1, 42, version);
                Assert.That(retired.Validate(out _), Is.False);
                return;
            }
            var left = new float2(88, 104);
            var right = new float2(92, 104);
            using var first = Start(false, true);
            using var swapped = Start(true, true);
            using var plain = Start(true, false);
            foreach (var g in new[] { first, swapped, plain }) g.StepAiFull();
            var initial = Fired(first);
            var reverse = Fired(swapped);
            var withoutTrace = Fired(plain);
            Assert.That(reverse, Is.EqualTo(withoutTrace));
            Assert.That(TickDigest.FirstDifference(new[] { TickDigest.Capture(swapped.Manager, swapped.Match) },
                new[] { TickDigest.Capture(plain.Manager, plain.Match) }), Is.Null);
            var a = Read<ProjectileEvidence>(first).Single(s => s.Source == 2);
            var b = Read<ProjectileEvidence>(swapped).Single(s => s.Source == 2);
            Assert.That(a.Kind, Is.EqualTo(ProjectileEvent.Launch));
            Assert.That(b.Kind, Is.EqualTo(ProjectileEvent.Launch));
            TestContext.WriteLine($"互换敌军编号，目视目标 {optical} 个，实际射向 {a.Position} 与 {b.Position}。");
            if (optical == 2)
            {
                Assert.That((a.Position, b.Position), Is.EqualTo((left, right)));
                return;
            }
            var expected = optical == 1 ? right : left;
            Assert.That((a.Position, b.Position), Is.EqualTo((expected, expected)));
            Assert.That(initial.AnonymousAim, Is.EqualTo(optical == 0));
            Assert.That(initial.AimPosition, Is.EqualTo(optical == 0 ? expected : default));
            Assert.That(initial.Velocity, Is.EqualTo(reverse.Velocity));
            Assert.That(initial.LaunchTick, Is.EqualTo(reverse.LaunchTick));

            CombatTestWorld Start(bool swap, bool trace)
            {
                var config = AtlasOpeningFixture.Config(1, 42, version);
                var g = new CombatTestWorld(config.BuildMap(), new MatchSetup
                {
                    Seats = new[]
                    {
                        CombatTestWorld.Funded(0, 13, 27, 175, 111, 113),
                        CombatTestWorld.Funded(4, 70, 32, 175, 111, 111)
                    }
                });
                g.EnableAi(42, 0);
                g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = version });
                if (trace) AtlasEncounterExport.Attach(g.Manager, g.Match);
                g.Place(g.Units[1], 90, 90);
                g.Place(g.Units[2], optical == 1 ? 105 : 90, optical == 0 ? 80 : 94);
                g.Place(g.Units[swap ? 5 : 4], left.x, left.y);
                g.Place(g.Units[swap ? 4 : 5], right.x, right.y);
                foreach (int i in new[] { 3, 4, 5 }) ParkEnemy(g, i);
                return g;
            }

            Projectile Fired(CombatTestWorld g)
            {
                var seen = g.Units.Skip(4).Select(e => g.Manager.GetComponentData<TeamIntel>(e).Team0).ToArray();
                Assert.That(seen.All(s => s.Mask.HasFlag(IntelMask.Radar)), Is.True);
                Assert.That(seen.Count(s => s.Mask.HasFlag(IntelMask.Optical)), Is.EqualTo(optical));
                var shot = Read<Projectile>(g).Single(p => p.SourceId == 2);
                Assert.That(math.distancesq(shot.Origin.xz, left), Is.EqualTo(math.distancesq(shot.Origin.xz, right)));
                return shot;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TwoAnonymousSignalsKeepTheirOrderWhenTheHiddenTankChanges(bool swapEmitters)
        {
            // Both contacts are beyond the prototype's optical range. Only the
            // physical gun should care about the height of the nearer vehicle.
            using var first = Signals(111, false);
            using var other = Signals(swapEmitters ? (ushort)111 : (ushort)102, swapEmitters);
            var sightings = Read<AtlasTacticalObservation>(first);
            Assert.That(sightings.Length, Is.EqualTo(2));
            Assert.That(sightings.All(x => !x.History && x.Mask == IntelMask.Radar &&
                x.Elevation == 0 && x.UnitId == 0 && x.Health == 0), Is.True);
            var options = Read<AtlasTacticalOption>(first);
            // 新版保留全部合法回波，只为每辆车记录最终选择。
            var checks = options.Where(o => o.Reason == AtlasTacticalReason.AnonymousSignal && o.Eligible).ToArray();
            Assert.That(sightings.Select(a => a.Position).Distinct().Count(), Is.EqualTo(2));
            var actors = checks.Select(o => o.Actor).ToArray();
            CollectionAssert.Contains(actors, 2u);
            CollectionAssert.Contains(actors, 3u);
            Assert.That(checks.All(o => sightings.Contains(o.Observation)), Is.True);
            CollectionAssert.AreEqual(sightings, Read<AtlasTacticalObservation>(other));
            CollectionAssert.AreEqual(options, Read<AtlasTacticalOption>(other));
            CollectionAssert.AreEqual(Read<AtlasTacticalDecision>(first), Read<AtlasTacticalDecision>(other));
            CollectionAssert.AreEqual(first.Events, other.Events);
            var left = Fire(first);
            var right = Fire(other);
            Assert.That(left.AimPosition, Is.EqualTo(new float2(72, 106)));
            Assert.That(left.AimPosition, Is.EqualTo(right.AimPosition));
            Assert.That(left.LaunchTick, Is.EqualTo(right.LaunchTick));
            if (swapEmitters) Assert.That(left.Velocity, Is.EqualTo(right.Velocity));
            if (!swapEmitters) Assert.That(left.Velocity.y, Is.Not.EqualTo(right.Velocity.y));
            TestContext.WriteLine($"twoEchoes,{swapEmitters},{checks.Length},{left.LaunchTick},{right.LaunchTick},{left.Velocity.y:R},{right.Velocity.y:R}");

            static CombatTestWorld Signals(ushort firstTank, bool swap)
            {
                var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
                var g = new CombatTestWorld(config.BuildMap(), new MatchSetup
                {
                    Seats = new[]
                    {
                        CombatTestWorld.Funded(0, 13, 27, 175, 111, 111, 113),
                        CombatTestWorld.Funded(4, 70, 32, 175, firstTank, 111)
                    }
                });
                g.EnableAi(42, 0);
                g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
                AtlasEncounterExport.Attach(g.Manager, g.Match);
                g.Place(g.Units[1], 60, 106);
                g.Place(g.Units[2], 60, 114);
                g.Place(g.Units[3], 46, 110);
                foreach (int i in new[] { 4, 5, 6 }) ParkEnemy(g, i);
                for (int i = 0; i < 14; i++) g.StepAiFull();
                g.Place(g.Units[swap ? 6 : 5], 72, 106);
                g.Place(g.Units[swap ? 5 : 6], 74, 114);
                ParkEnemy(g, 5);
                ParkEnemy(g, 6);
                g.StepAiFull();
                g.StepAiFull();
                return g;
            }

            static Projectile Fire(CombatTestWorld g)
            {
                while (g.State.Tick < 29)
                {
                    foreach (var shot in Read<Projectile>(g))
                        if (shot.SourceId == 2 && shot.AnonymousAim) return shot;
                    g.StepAiFull();
                }
                Assert.Fail("No anonymous launch from the first tank.");
                return default;
            }
        }

        [Test]
        public void ActualKillAndMissBeyondLastSightDoNotAffectDecisionsOrProduction()
        {
            using var hit = Patrol();
            using var miss = Patrol();
            var left = new AtlasSettlementObserver();
            var right = new AtlasSettlementObserver();
            left.Attach(hit.Manager, hit.Match);
            right.Attach(miss.Manager, miss.Match);
            using var hitLog = new AtlasEncounterExport("103-dark-hit");
            using var missLog = new AtlasEncounterExport("103-dark-miss");
            hitLog.Sample(hit.Manager, hit.Match);
            missLog.Sample(miss.Manager, miss.Match);
            uint launch = 0, shot = 0, impact = 0;
            int decisions = 0, options = 0, searches = 0;
            for (int t = 1; t <= 180; t++)
            {
                hit.StepAiFull();
                miss.StepAiFull();
                left.Observe(hit.Manager, hit.Match);
                right.Observe(miss.Manager, miss.Match);
                hitLog.Sample(hit.Manager, hit.Match);
                missLog.Sample(miss.Manager, miss.Match);
                string label = $"tick={t}";
                var seen = Read<AtlasTacticalObservation>(hit);
                var candidates = Read<AtlasTacticalOption>(hit);
                var assignments = Read<AtlasTacticalDecision>(hit);
                CollectionAssert.AreEqual(seen, Read<AtlasTacticalObservation>(miss), label);
                CollectionAssert.AreEqual(candidates, Read<AtlasTacticalOption>(miss), label);
                CollectionAssert.AreEqual(assignments, Read<AtlasTacticalDecision>(miss), label);
                CollectionAssert.AreEqual(hit.Events, miss.Events, label);
                Assert.That(Read<SeatLedger>(hit)[0].ObservedByTeam(), Is.EqualTo(Read<SeatLedger>(miss)[0].ObservedByTeam()), label);
                foreach (int i in new[] { 0, 2, 3, 4, 5, 6, 7 })
                {
                    Assert.That(hit.Pose(i), Is.EqualTo(miss.Pose(i)), label);
                    Assert.That(hit.Manager.GetComponentData<LandOrder>(hit.Units[i]),
                        Is.EqualTo(miss.Manager.GetComponentData<LandOrder>(miss.Units[i])), label);
                }
                var events = Read<ProjectileEvidence>(hit);
                if (launch == 0)
                {
                    CollectionAssert.AreEqual(events, Read<ProjectileEvidence>(miss), label);
                    var fired = events.FirstOrDefault(e => e.Source == 2 && e.Kind == ProjectileEvent.Launch);
                    if (fired.Shot == 0) continue;
                    Assert.That(fired.Contact & IntelMask.Optical, Is.EqualTo(IntelMask.Optical));
                    shot = fired.Shot;
                    launch = fired.Tick;
                    // Same casualty and same last observation on both sides of the comparison.
                    hit.Kill(1);
                    miss.Kill(1);
                    miss.Place(miss.Units[9], 110, 98);
                    ParkEnemy(miss, 9);
                    continue;
                }
                Assert.That(miss.Manager.GetComponentData<TeamIntel>(miss.Units[9]).Team0.Mask, Is.EqualTo(IntelMask.None), label);
                Assert.That(Read<ProjectileEvidence>(miss).Any(e => e.Shot == shot), Is.False, label);
                if (events.Any(e => e.Shot == shot && e.Kind == ProjectileEvent.Hit && e.Destroyed && e.Contact == IntelMask.None))
                    impact = (uint)t;
                if (impact == 0 || t <= impact) continue;
                decisions += assignments.Length;
                options += candidates.Length;
                // 普通坦克失联后没有核心旧址可供追踪，不能借命中结果补写观测。
                Assert.That(seen.Any(a => a.History), Is.False, label);
                searches += assignments.Count(a => a.Task == AtlasTacticalTask.Scout);
            }
            Assert.That(launch, Is.Positive);
            Assert.That(impact, Is.GreaterThan(launch));
            Assert.That(searches, Is.Positive);
            Assert.That(decisions, Is.GreaterThan(5));
            Assert.That(options, Is.GreaterThanOrEqualTo(decisions));
            Assert.That(Read<SeatLedger>(hit)[0].Killed, Is.EqualTo(1));
            Assert.That(Read<SeatLedger>(miss)[0].Killed, Is.Zero);
            Assert.That(Read<SeatLedger>(hit)[0].ConfirmedKilled, Is.Zero);
            Assert.That(left.Seats[0].Decisions.Count, Is.Positive);
            Assert.That(left.Seats[0].FirstDamage, Is.EqualTo(impact));
            Assert.That(right.Seats[0].FirstDamage, Is.Zero);
            AtlasReinforcementParityTests.CheckDecisions(left.Seats[0], right.Seats[0]);
            CollectionAssert.AreEqual(left.Seats[0].Ticks, right.Seats[0].Ticks);
            CollectionAssert.AreEqual(left.Seats[0].Orders.Select(o => (o.Order, o.UnitSimId, o.DeliveryTick)),
                right.Seats[0].Orders.Select(o => (o.Order, o.UnitSimId, o.DeliveryTick)));
            TestContext.WriteLine($"launch={launch} shot={shot} darkImpact={impact} through=180 identicalOrders={decisions} " +
                $"identicalCandidates={options} searches={searches} factoryDecisions={left.Seats[0].Decisions.Count}");
        }
    }
}
