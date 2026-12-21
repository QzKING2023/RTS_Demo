using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasReplayParityTests
    {
        static Dictionary<string, string[]> Record(bool reference, Action<CombatTestWorld, AlliedReplay> sample, int limit)
        {
            var root = Directory.CreateDirectory(Path.Combine("Temp", $"replay-parity-{Guid.NewGuid():N}"));
            try
            {
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 3, 101, 108, 106, 108, 111),
                    CombatTestWorld.Funded(1, 3, 12, 101),
                    CombatTestWorld.Funded(4, 37, 3, 101),
                    CombatTestWorld.Funded(5, 37, 12, 101)
                }, 42, 18, configure: u => u.Combat.MoveSpeed = 0, deposits: new[] { new int2(1, 5) });
                game.EnableAi(73, 0, 1);
                game.Place(game.Units[0], 6, 14);
                game.Place(game.Units[1], 14, 14);
                game.Place(game.Units[2], 18, 14);
                game.Place(game.Units[3], 14, 34);
                game.Place(game.Units[4], 30, 34);
                var config = AtlasOpeningFixture.Config(2, 73, AtlasOpeningVersion.Encounters);
                using (var files = new AlliedReplayFiles(root.FullName))
                using (var replay = new AlliedReplay(game.Manager, game.Match, config, limit, files, reference))
                {
                    replay.Sample(game.State);
                    sample(game, replay);
                    replay.Finish(game.State);
                }
                var tables = root.GetFiles("*.csv").ToDictionary(f => f.Name, f => File.ReadAllLines(f.FullName));
                // 只剔除观察用的实时时钟，保留表头和所有行的原始顺序。
                var watch = tables["watch.csv"];
                for (int i = 1; i < watch.Length; i++) watch[i] = watch[i].Substring(0, watch[i].LastIndexOf(','));
                return tables;
            }
            finally { root.Delete(true); }
        }

        static void Compare(Dictionary<string, string[]> expected, Dictionary<string, string[]> actual)
        {
            CollectionAssert.AreEquivalent(expected.Keys, actual.Keys);
            foreach (var table in expected) CollectionAssert.AreEqual(table.Value, actual[table.Key], table.Key);
        }

        [Test]
        public void ReplayKeepsEveryPaymentAndIdleLineWhenAPaidOrderChangesExit()
        {
            static void Sample(CombatTestWorld game, AlliedReplay replay)
            {
                // 工厂生产和核心建造采矿机并行。完工刻只登记采矿机，下一刻才有实际收入。
                StreamingEconomyTests.AddOrder(game, 19, WorkKind.Construction, 107, new float2(6, 22));
                StreamingEconomyTests.Assign(game, 0, 19);
                for (uint tick = 1; tick <= 96; tick++)
                {
                    if (tick == 2)
                    {
                        // 各席都已首次受伤后，仍会有核心被毁和新单位交付。
                        foreach (var i in new[] { 0, 5, 6, 7 })
                        {
                            var hp = game.Manager.GetComponentData<Health>(game.Units[i]);
                            hp.Current--;
                            game.Manager.SetComponentData(game.Units[i], hp);
                        }
                    }
                    if (tick == 3) game.Kill(6);
                    if (tick == 1 || tick == 96)
                        game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
                        {
                            FactorySimId = 2, NewOrderId = tick, TargetUnitId = 111,
                            ExitPosition = new float2(tick == 1 ? 18 : 22, 14)
                        });
                    game.StepEconomy();
                    replay.Sample(game.State);
                }
            }

            var expected = Record(true, Sample, 96);
            var actual = Record(false, Sample, 96);
            Assert.That(actual["payments.csv"], Has.Length.EqualTo(91));
            Assert.That(actual["income.csv"][1], Does.Contain(",1,5,19,1,90,91,96,"));
            Assert.That(actual["delivered.csv"], Has.Length.EqualTo(2));
            Assert.That(actual["egress.csv"][1], Does.Contain(",96,2,111,96,"));
            Assert.That(actual["candidate.csv"], Does.Contain("eliminated,3,4,0"));
            Assert.That(actual["summary.csv"], Has.Length.EqualTo(5));
            Assert.That(actual["summary.csv"].Skip(1).All(s => s.EndsWith(",2")), Is.True);
            var idle = actual["idle.csv"].Skip(1).Select(s => s.Split(',')).Where(c => c[2] == "4").ToArray();
            Assert.That(idle, Has.Length.EqualTo(96));
            Assert.That(float.Parse(idle[0][6], System.Globalization.CultureInfo.InvariantCulture), Is.Positive);
            Assert.That(idle.Last()[6], Is.EqualTo("0"));
            Compare(expected, actual);
        }

        [Test]
        public void ADeliveryForAnotherSeatCannotUseTheSameOrderNumber()
        {
            static void Sample(CombatTestWorld game, AlliedReplay replay)
            {
                game.StepEconomy();
                // 核心生产没有母厂受理回执，也要按这次交付的实际席位核对。
                game.Orders.Add(new WorkOrder
                {
                    Id = 19, Kind = WorkKind.Production, Status = WorkStatus.Complete,
                    ProducerId = 6, SeatIndex = 1, UnitId = 111
                });
                game.Manager.GetBuffer<ProductionDelivery>(game.Match).Add(new ProductionDelivery
                {
                    OrderId = 19, SimId = 5, Unit = game.Units[4]
                });
                replay.Sample(game.State);
            }

            foreach (bool reference in new[] { true, false })
            {
                var error = Assert.Throws<InvalidDataException>(() => Record(reference, Sample, 1));
                Assert.That(error.Message, Does.Contain("订单 19 的交付实体与订单不符"));
            }
        }

        [Test]
        public void RewritingACanceledOrderIsRejectedEvenWhenNoNewOrdersAppear()
        {
            static void Sample(CombatTestWorld game, AlliedReplay replay)
            {
                for (uint tick = 1; tick <= 2; tick++)
                {
                    game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
                    {
                        FactorySimId = 2, NewOrderId = tick, TargetUnitId = 111,
                        ExitPosition = new float2(tick == 1 ? 18 : 22, 14)
                    });
                    game.StepEconomy();
                    replay.Sample(game.State);
                }
                game.StepEconomy();
                var orders = game.Orders;
                Assert.That(orders.Length, Is.EqualTo(2));
                Assert.That(orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
                orders.ElementAt(0).InvestedMass++;
                replay.Sample(game.State);
            }

            foreach (bool reference in new[] { true, false })
            {
                var error = Assert.Throws<InvalidOperationException>(() => Record(reference, Sample, 3));
                Assert.That(error.Message, Does.Contain("final order 1 changed"));
            }
        }

        [Test]
        public void ASecondReceiptAtTheSameTickCanMoveTheExit()
        {
            static void Sample(CombatTestWorld game, AlliedReplay replay)
            {
                var commands = game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match);
                for (uint order = 1; order <= 2; order++)
                    commands.Add(new FactoryRetoolCommand
                    {
                        FactorySimId = 2, NewOrderId = order, TargetUnitId = 111,
                        ExitPosition = new float2(order == 1 ? 18 : 22, 14)
                    });
                game.StepEconomy();
                replay.Sample(game.State);
            }

            var expected = Record(true, Sample, 1);
            var actual = Record(false, Sample, 1);
            var work = actual["work.csv"];
            Assert.That(work[1], Does.StartWith("0,1,2,111,Production,Canceled,1,"));
            Assert.That(work[2], Does.EndWith(",True,False,0"));
            Compare(expected, actual);
        }

        [Test]
        public void TacticalRecordsKeepTheObservedTargetAndBothEndsOfTheShot()
        {
            static void Sample(CombatTestWorld game, AlliedReplay replay, bool alter)
            {
                game.StepEconomy();
                var manager = game.Manager;
                var observed = new AtlasTacticalObservation
                {
                    Tick = 1, Mask = IntelMask.Optical, UnitId = 101, Position = game.Pose(6).Position,
                    Velocity = new float2(-.125f, 1f / 3), Elevation = 2.25f, Health = 500
                };
                var choice = new AtlasTacticalOption
                {
                    Tick = 1, Actor = 5, Task = AtlasTacticalTask.ScoutRoute, Reason = AtlasTacticalReason.Search,
                    Ordinal = 37, Observation = observed, Eligible = true, Goal = new int2(23, 4), TravelSeconds = 1f / 30
                };
                manager.GetBuffer<AtlasTacticalObservation>(game.Match).Add(observed);
                manager.GetBuffer<AtlasTacticalOption>(game.Match).Add(choice);
                // 候选序号和成员均相同。只改所选候选里记录的目视高度。
                if (alter) choice.Observation.Elevation++;
                var command = new LandOrder { HasGoal = true, GoalCell = choice.Goal };
                manager.SetComponentData(game.Units[4], command);
                manager.GetBuffer<AtlasTacticalDecision>(game.Match).Add(new AtlasTacticalDecision
                {
                    Tick = 1, Actor = 5, Position = game.Pose(4).Position, Choice = choice, Written = true, Command = command
                });
                manager.GetBuffer<AiDoctrineEvent>(game.Match).Add(new AiDoctrineEvent
                {
                    Tick = 1, EventKind = AiEventKind.ObjectiveAssigned, ActorSimId = 5, UnitId = 111,
                    Position = new float2(94, 18), Task = choice.Task, Reason = choice.Reason, TargetCell = choice.Goal
                });
                var shots = manager.GetBuffer<ProjectileEvidence>(game.Match);
                var shot = new ProjectileEvidence
                {
                    Tick = 1, Shot = 900001, Source = 5, Target = 7, Origin = game.Pose(4).Position,
                    Position = observed.Position, Contact = observed.Mask, Kind = ProjectileEvent.Launch,
                    // 人工构造的发射记录没有实际命中点。这里专门核对特殊浮点值的原始文本。
                    Point = new float3(math.asfloat(0x80000000u), float.NaN, float.NegativeInfinity)
                };
                shots.Add(shot);
                shot.Kind = ProjectileEvent.Hit;
                shot.Impact = ProjectileImpact.Body;
                shot.Damage = 3.5f;
                shot.Point = new float3(1f / 7, .000003f, -4.5f);
                shots.Add(shot);
                replay.Sample(game.State);
            }

            var expected = Record(true, (game, replay) => Sample(game, replay, false), 1);
            var actual = Record(false, (game, replay) => Sample(game, replay, false), 1);
            Assert.That(actual["shots.csv"][1], Does.StartWith("1,0,Launch,900001,5,7,"));
            Assert.That(actual["shots.csv"][2], Does.StartWith("1,0,Hit,900001,5,7,"));
            Assert.That(actual["routes.csv"][1], Does.StartWith("1,0,5,0,ScoutRoute,Search,"));
            Assert.That(actual["intel.csv"][1], Does.Contain(",-0.125,"));
            Assert.That(actual["actions.csv"][1], Is.EqualTo("1,0,0,ObjectiveAssigned,5,111,0,94,18,ScoutRoute,Search,0,0,23,4"));
            Compare(expected, actual);
            foreach (bool reference in new[] { true, false })
                Assert.Throws<InvalidDataException>(() => Record(reference, (game, replay) => Sample(game, replay, true), 1));
        }
    }
}
