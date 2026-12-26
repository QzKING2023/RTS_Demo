using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasBaseDecisionTests
    {
        static CombatTestWorld Coast()
        {
            var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 18, 3)
            }, 22, 9, (x, z) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains));
            w.Place(w.Units[0], 18, 10);
            w.Place(w.Units[1], 18, 22);
            w.EnableAi(17, 0);
            return w;
        }

        static AtlasBuilding Building(CombatTestWorld w, int index) =>
            w.Manager.GetComponentData<AtlasBuilding>(w.Units[index]);

        static AtlasBaseResult Latest(CombatTestWorld w, uint id) =>
            w.Ai.LastBaseDecisions(0).Last(r => r.View.BuildingId == id);

        [Test]
        public void SpecializationTracksChoiceAndRejectsSecondForm()
        {
            // 先暂停一笔真实专精，让核心在首次扣款前起飞。落地后由同一工单完成。
            using (var flight = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            }))
            {
                flight.EnableAi(17, 0);
                var choice = new AtlasBaseChoice(AtlasBaseAction.Radar);
                flight.Ai.SetBaseDecision(0, view => choice);
                flight.Ai.Update();
                var radar = Latest(flight, 1);
                Assert.That(radar.OrderId, Is.Positive);
                flight.Orders.ElementAt(0).Status = WorkStatus.Paused;
                flight.StepEconomy(15);
                Assert.That(flight.Orders[0].HasInvestment, Is.False);
                flight.Orders.ElementAt(0).Status = WorkStatus.Active;
                choice = new AtlasBaseChoice(AtlasBaseAction.TakeOff);
                flight.Ai.Update();
                var launch = Latest(flight, 1);
                Assert.That(launch.Status, Is.EqualTo(AtlasBaseStatus.Submitted));
                Assert.That(launch.View.Order.Id, Is.EqualTo(radar.OrderId));
                Assert.That(radar.Status, Is.EqualTo(AtlasBaseStatus.Executing));
                flight.StepEconomy(300);
                Assert.That(flight.Ai.LastBaseDecisions(0), Does.Contain(radar));
                Assert.That(launch.Status, Is.EqualTo(AtlasBaseStatus.Completed));
                Assert.That(flight.Orders[0].HasInvestment, Is.False);
                Assert.That(radar.Failure, Is.EqualTo(AtlasBaseFailure.None));
                choice = new AtlasBaseChoice(AtlasBaseAction.Land, new float2(10, 14));
                flight.Ai.Update();
                Assert.That(radar.Status, Is.EqualTo(AtlasBaseStatus.Executing));
                flight.StepEconomy(915);
                Assert.That(Latest(flight, 1).Status, Is.EqualTo(AtlasBaseStatus.Completed));
                Assert.That(flight.Orders[0].Id, Is.EqualTo(radar.OrderId));
                Assert.That(flight.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(radar.Status, Is.EqualTo(AtlasBaseStatus.Completed));
                Assert.That(Building(flight, 0).CoreForm, Is.EqualTo(AtlasCoreForm.Radar));
            }

            using var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            });
            w.EnableAi(17, 0);
            var action = AtlasBaseAction.Radar;
            AtlasBaseDecision decide = view => new AtlasBaseChoice(action);
            w.Ai.SetBaseDecision(0, decide);
            w.Ai.Update();
            var first = Latest(w, 1);
            Assert.That(first.Decider, Is.SameAs(decide));
            Assert.That(first.View.Specialization, Is.EqualTo(AtlasBaseFailure.None));
            Assert.That(first.Status, Is.EqualTo(AtlasBaseStatus.Submitted));
            Assert.That(first.OrderId, Is.EqualTo(w.Orders[0].Id));
            Assert.That(w.Orders[0].Specialization, Is.EqualTo(AtlasCoreForm.Radar));
            w.Ai.Update();
            Assert.That(Latest(w, 1), Is.SameAs(first));
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            w.StepEconomy(15);
            Assert.That(Latest(w, 1).Status, Is.EqualTo(AtlasBaseStatus.Executing));
            w.StepEconomy(600);
            Assert.That(Latest(w, 1).Status, Is.EqualTo(AtlasBaseStatus.Completed));
            Assert.That(Building(w, 0).CoreForm, Is.EqualTo(AtlasCoreForm.Radar));

            action = AtlasBaseAction.Fortress;
            w.Ai.Update();
            Assert.That(Latest(w, 1).Failure, Is.EqualTo(AtlasBaseFailure.NotOrdinaryCore));
            Assert.That(Latest(w, 1).Submitted, Is.False);
            w.StepEconomy();
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(Building(w, 0).CoreForm, Is.EqualTo(AtlasCoreForm.Radar));
        }

        [Test]
        public void PaidWorkBlocksTakeoffWithoutLosingInvestment()
        {
            using var w = Coast();
            w.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 2, UnitId = 108, Kind = WorkKind.FactoryUpgrade,
                UpgradeTier = TechTier.T2, Status = WorkStatus.Paused, Progress = .125f,
                CompletedWork = 10, InvestedMass = 100, InvestedEnergy = 360
            });
            w.Manager.SetComponentData(w.Units[1], new WorkAssignment { OrderId = 1 });
            w.Ai.SetEconomyDecision(0, view => 0);
            w.Ai.SetBaseDecision(0, view => view.UnitId == 108 ? new AtlasBaseChoice(AtlasBaseAction.TakeOff) : default);
            w.Ai.Update();
            var rejected = Latest(w, 2);
            Assert.That(rejected.View.Takeoff, Is.EqualTo(AtlasBaseFailure.InvestedChange));
            Assert.That(rejected.Status, Is.EqualTo(AtlasBaseStatus.Rejected));
            Assert.That(rejected.Submitted, Is.False);
            Assert.That(w.Manager.GetBuffer<AtlasRelocationCommand>(w.Match).Length, Is.Zero);
            w.StepEconomy();
            Assert.That(Building(w, 1).IsDeployed, Is.True);
            Assert.That(w.Manager.GetComponentData<WorkAssignment>(w.Units[1]).OrderId, Is.EqualTo(1));
            Assert.That(w.Orders[0].Id, Is.EqualTo(1));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(100));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(360));
            Assert.That(w.Orders[0].CompletedWork, Is.EqualTo(10));
        }

        [Test]
        public void SelectedFlightAndLandingReachExactDestination()
        {
            using var w = Coast();
            var action = AtlasBaseAction.TakeOff;
            w.Ai.SetBaseDecision(0, view => new AtlasBaseChoice(action, new float2(30, view.Position.y)));
            w.Ai.Update();
            Assert.That(w.Ai.LastBaseDecisions(0).Count, Is.EqualTo(2));
            w.StepEconomy(300);
            Assert.That(w.Ai.LastBaseDecisions(0).All(r => r.Status == AtlasBaseStatus.Completed), Is.True);
            action = AtlasBaseAction.Move;
            w.Ai.Update();
            w.StepEconomy(375);
            for (int i = 0; i < 2; i++)
            {
                Assert.That(Building(w, i).IsAirborne, Is.True);
                Assert.That(w.Pose(i).Position, Is.EqualTo(new float2(30, 10 + 12 * i)));
                Assert.That(Latest(w, (uint)i + 1).Status, Is.EqualTo(AtlasBaseStatus.Completed));
            }
            action = AtlasBaseAction.Land;
            w.Ai.Update();
            w.StepEconomy(15);
            var core = Latest(w, 1);
            var factory = Latest(w, 2);
            Assert.That(core.Phase, Is.EqualTo(AtlasFlightPhase.Landing));
            Assert.That(core.Status, Is.EqualTo(AtlasBaseStatus.Executing));
            action = AtlasBaseAction.Hold;
            w.Ai.Update();
            w.StepEconomy(300);
            Assert.That(w.Ai.LastBaseDecisions(0), Does.Contain(core));
            Assert.That(core.Status, Is.EqualTo(AtlasBaseStatus.Completed));
            Assert.That(factory.Status, Is.EqualTo(AtlasBaseStatus.Completed));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(Building(w, i).IsDeployed, Is.True);
                Assert.That(w.Pose(i).Position, Is.EqualTo(new float2(30, 10 + 12 * i)));
            }
        }

        [Test]
        public void InvalidLandingNeverSubstitutesNearbyShore()
        {
            using var w = Coast();
            var choice = new AtlasBaseChoice(AtlasBaseAction.TakeOff);
            w.Ai.SetBaseDecision(0, view => view.UnitId == 175 ? choice : default);
            w.Ai.Update();
            w.StepEconomy(300);
            choice = new AtlasBaseChoice(AtlasBaseAction.Land, new float2(24.5f, 10));
            w.Ai.Update();
            Assert.That(Latest(w, 1).Failure, Is.EqualTo(AtlasBaseFailure.OffGrid));
            Assert.That(w.Manager.GetBuffer<AtlasRelocationCommand>(w.Match).Length, Is.Zero);
            w.StepEconomy(15);

            // 对齐建筑格但横跨海岸。仿真在抵达后拒绝部署，旁边的深水区不能替代此点。
            var coast = BuildingGrid.At(175, choice.Destination, w.Map.CellSize).Center(w.Map.CellSize);
            choice = new AtlasBaseChoice(AtlasBaseAction.Land, coast);
            w.Ai.Update();
            Assert.That(w.Manager.GetBuffer<AtlasRelocationCommand>(w.Match)[0].Target, Is.EqualTo(coast));
            w.StepEconomy(225);
            var failed = Latest(w, 1);
            Assert.That(failed.Submitted, Is.True);
            Assert.That(failed.Status, Is.EqualTo(AtlasBaseStatus.Failed));
            Assert.That(failed.Failure, Is.EqualTo(AtlasBaseFailure.LandingDenied));
            choice = default;
            w.StepAiFull();
            Assert.That(Building(w, 0).IsAirborne, Is.True);
            Assert.That(Building(w, 0).LandingBlocked, Is.True);
            Assert.That(Building(w, 0).Destination, Is.EqualTo(coast));
            Assert.That(w.Pose(0).Position, Is.EqualTo(coast));
        }

        [Test]
        public void HoldAndUnbindPreserveDecisionOwnership()
        {
            // 只绑定基地策略。首次缺电及随后两次应急响应都不能消耗下一轮选择。
            using (var stall = Coast())
            {
                int decisions = 0;
                stall.Ai.SetBaseDecision(0, view =>
                {
                    decisions++;
                    return view.UnitId == 108 && view.Tick == 1 ? new AtlasBaseChoice(AtlasBaseAction.TakeOff) : default;
                });
                stall.StepAiFull();
                var held = Latest(stall, 1);
                var launch = Latest(stall, 2);
                Assert.That(held.Status, Is.EqualTo(AtlasBaseStatus.Held));
                Assert.That(Building(stall, 1).FlightPhase, Is.EqualTo(AtlasFlightPhase.TakingOff));
                stall.Economy.ElementAt(0).EnergyStalled = true;
                foreach (uint tick in new uint[] { 1, 5, 10 })
                {
                    stall.Step((int)(tick - stall.State.Tick));
                    stall.Ai.Update();
                    Assert.That(decisions, Is.EqualTo(2));
                    Assert.That(stall.Ai.LastBaseDecisions(0).Count, Is.EqualTo(2));
                    Assert.That(Latest(stall, 1), Is.SameAs(held));
                    Assert.That(Latest(stall, 2), Is.SameAs(launch));
                    Assert.That(stall.Manager.GetBuffer<AtlasRelocationCommand>(stall.Match).Length, Is.Zero);
                    Assert.That(stall.Manager.GetBuffer<FactoryRetoolCommand>(stall.Match).Length, Is.Zero);
                }
                stall.Step(5);
                stall.Ai.Update();
                Assert.That(decisions, Is.EqualTo(4));
                Assert.That(Latest(stall, 1).View.Tick, Is.EqualTo(16));
                Assert.That(Latest(stall, 2).View.Tick, Is.EqualTo(16));
                Assert.That(stall.Ai.LastBaseDecisions(0), Does.Contain(launch));
            }

            using var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 5, 175, 106, 106, 107, 108, 109, 109),
                CombatTestWorld.Funded(4, 26, 5, 175, 111)
            }, 32, 14, deposits: new[] { new int2(3, 3) });
            w.Place(w.Units[1], 22, 14);
            w.Place(w.Units[2], 22, 30);
            w.Place(w.Units[3], 14, 14);
            w.Place(w.Units[4], 34, 22);
            w.Place(w.Units[5], 34, 34);
            w.Place(w.Units[6], 46, 34);
            w.StepEconomy(15);
            w.EnableAi(17, 0);
            void Threat() => w.Manager.SetComponentData(w.Units[8], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = w.Pose(0).Position + new float2(12, 0) }
            });
            int calls = 0;
            w.Ai.SetBaseDecision(0, view => { calls++; return default; });
            Threat();
            w.StepAiFull();
            Assert.That(calls, Is.EqualTo(2));
            Assert.That(Latest(w, 1).Status, Is.EqualTo(AtlasBaseStatus.Held));
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.Kind == WorkKind.CoreSpecialization), Is.False);
            w.Ai.SetBaseDecision(0, null);
            Assert.That(w.Ai.LastBaseDecisions(0), Is.Empty);
            w.StepEconomy(14);
            Threat();
            w.StepAiFull();
            Assert.That(calls, Is.EqualTo(2));
            var rule = w.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.CoreSpecialization);
            Assert.That(rule.Specialization, Is.EqualTo(AtlasCoreForm.Fortress));
            Assert.That(rule.InvestedMass, Is.Positive);
        }
    }
}
