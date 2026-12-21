using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSpectatorProductionTests
    {
        static void Enable(CombatTestWorld game)
        {
            game.EnableAi(17, 0);
            game.Manager.AddBuffer<AtlasFactoryDecision>(game.Match);
            game.Manager.AddBuffer<AtlasFactoryOption>(game.Match);
            game.Manager.AddBuffer<FactoryRetoolReceipt>(game.Match);
        }

        static AtlasFactoryDecision Decision(CombatTestWorld game) =>
            game.Manager.GetBuffer<AtlasFactoryDecision>(game.Match)[0];

        static FactoryRetoolReceipt Accepted(CombatTestWorld game)
        {
            var receipts = game.Manager.GetBuffer<FactoryRetoolReceipt>(game.Match);
            Assert.That(receipts.Length, Is.EqualTo(1));
            Assert.That(receipts[0].Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            return receipts[0];
        }

        static CombatTestWorld SecuredFactory()
        {
            // 三座提取器、四座电厂，满仓仍付不起全部费用。按四十秒的真实收入可以完成升级。
            var seat = CombatTestWorld.Funded(0, 3, 8, 175, 108, 106, 111, 113, 107, 107, 107, 109, 109, 109, 109);
            seat.StartingMass = 510;
            seat.StartingEnergy = 1200;
            var game = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 8) },
                width: 32, height: 16, deposits: new[] { new int2(6, 2), new int2(8, 2), new int2(10, 2) });
            game.Place(game.Units[1], 46, 34);
            game.StepEconomy(15);
            Enable(game);
            return game;
        }

        [Test]
        public void SecuredFactoryFundsFortySecondUpgradeButRelocatesWhenPaidDeliveryStaysBlocked()
        {
            using var game = SecuredFactory();
            Assert.That(game.Economy[0].MassGeneration, Is.EqualTo(13));
            Assert.That(game.Economy[0].EnergyGeneration, Is.EqualTo(52));
            game.StepAiFull();

            var decision = Decision(game);
            Assert.That(decision.Choice.Action, Is.EqualTo(AtlasFactoryAction.Upgrade));
            Assert.That(decision.Choice.Cost, Is.EqualTo(new float2(800, 2880)));
            Assert.That(decision.Choice.Seconds, Is.EqualTo(40));
            Assert.That(decision.Choice.Risk, Is.EqualTo(AtlasFactoryRisk.None));
            var options = game.Manager.GetBuffer<AtlasFactoryOption>(game.Match);
            for (int i = 0; i < decision.CandidateCount; i++)
                if (options[i].Action == AtlasFactoryAction.Produce)
                    Assert.That(options[i].Tier, Is.EqualTo(TechTier.T1));
            var accepted = Accepted(game);
            Assert.That(accepted.Command.UpgradeBaseTier, Is.EqualTo(TechTier.T2));
            Assert.That(accepted.Order.Id, Is.EqualTo(decision.Command.NewOrderId));
            Assert.That(game.Orders[0].Progress, Is.EqualTo(1d / (40 * MatchState.TickRate)).Within(.000001));

            game.StepEconomy(14);
            game.StepAiFull();
            Assert.That(Decision(game).Task, Is.EqualTo(AtlasFactoryTask.Occupied));
            Assert.That(Decision(game).Tier, Is.EqualTo(TechTier.T1));
            Assert.That(game.Manager.GetBuffer<FactoryRetoolReceipt>(game.Match).Length, Is.Zero);

            // 同一厂址有合法落点，成品刚受阻时先等待，不能用改派订单绕过占线。
            using var blocked = SecuredFactory();
            blocked.Orders.Add(new WorkOrder { Id = 1, ProducerId = 2, Kind = WorkKind.Production, UnitId = 111,
                Position = new float2(50, 34), Progress = 1, CompletedWork = 20, InvestedMass = 120,
                InvestedEnergy = 400, ExitBlocked = true, PaidTick = 1 });
            var factory = blocked.Units[1];
            blocked.Manager.SetComponentData(factory, new WorkAssignment { OrderId = 1 });
            var deployed = blocked.Manager.GetComponentData<AtlasBuilding>(factory);
            var identity = blocked.Manager.GetComponentData<UnitIdentity>(factory);
            ExpectWait(AtlasFactoryRisk.TooLate);

            var state = blocked.State;
            state.Tick = 30 * MatchState.TickRate;
            blocked.Manager.SetComponentData(blocked.Match, state);
            blocked.StepAiFull();
            Assert.That(Decision(blocked).Choice.Action, Is.EqualTo(AtlasFactoryAction.Relocate));
            Assert.That(blocked.Manager.GetBuffer<FactoryRetoolReceipt>(blocked.Match).Length, Is.Zero);
            Assert.That(blocked.Manager.GetComponentData<AtlasBuilding>(factory).FlightPhase,
                Is.EqualTo(AtlasFlightPhase.TakingOff));
            blocked.StepEconomy(6 * MatchState.TickRate - 1);
            blocked.StepAiFull();
            var flight = blocked.Manager.GetComponentData<AtlasBuilding>(factory);
            Assert.That(flight.LandingRequested, Is.True);
            Assert.That(flight.Destination, Is.Not.EqualTo(flight.FlightOrigin));
            Assert.That(blocked.Orders[0].Status, Is.EqualTo(WorkStatus.Active));

            // 模拟落地后原订单仍然受阻。保留转移选项，同一订单不再主动起飞。
            blocked.Manager.SetComponentData(factory, deployed);
            blocked.Manager.SetComponentData(factory, identity);
            blocked.Place(factory, flight.Destination.x, flight.Destination.y);
            state = blocked.State;
            state.Tick = 60 * MatchState.TickRate;
            blocked.Manager.SetComponentData(blocked.Match, state);
            ExpectWait(AtlasFactoryRisk.AlreadyCommitted);

            void ExpectWait(AtlasFactoryRisk reason)
            {
                blocked.Ai.Update();
                var waiting = Decision(blocked);
                Assert.That(waiting.Choice.Action, Is.EqualTo(AtlasFactoryAction.Keep));
                Assert.That(blocked.Manager.GetBuffer<AtlasRelocationCommand>(blocked.Match).Length, Is.Zero);
                var move = blocked.Manager.GetBuffer<AtlasFactoryOption>(blocked.Match).AsNativeArray().ToArray()
                    .Skip(waiting.Start).Take(waiting.CandidateCount).Single(o => o.Action == AtlasFactoryAction.Relocate);
                Assert.That(move.Risk.HasFlag(reason), Is.True);
            }
        }

        [Test]
        public void ConfirmedAirThreatChoosesNearbyFlakOrDistantFighterAndKeepsRetoolIntact()
        {
            using var near = Front(42);
            using var far = Front(122);
            var flak = Accepted(near);
            Assert.That(flak.Command.TargetModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(flak.Order.UnitId, Is.EqualTo(124));
            Assert.That(flak.Order.Progress, Is.EqualTo(2d / 15).Within(.00001));
            Assert.That(near.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));

            var fighter = Accepted(far);
            Assert.That(fighter.Command.TargetModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(fighter.Command.TargetUnitId, Is.EqualTo(105));
            Assert.That(fighter.Order.Id, Is.Zero, "改装期间不能提前创立新订单");
            Assert.That(Decision(far).Choice.Seconds, Is.EqualTo(12).Within(.00001));
            far.StepEconomy(14);
            far.StepAiFull();
            Assert.That(Decision(far).Task, Is.EqualTo(AtlasFactoryTask.Occupied));
            Assert.That(far.Manager.GetBuffer<FactoryRetoolReceipt>(far.Match).Length, Is.Zero);
            Assert.That(far.Orders[0].CompletedWork, Is.EqualTo(2).Within(.00001));
            far.StepEconomy(74);
            var switched = Accepted(far);
            Assert.That(switched.Order.Id, Is.EqualTo(fighter.Command.NewOrderId));
            Assert.That(switched.Order.Progress, Is.EqualTo(.1f).Within(.00001));
            Assert.That(far.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
        }

        static CombatTestWorld Front(float targetX)
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 8, 175, 108, 106, 113, 107, 109, 109, 109, 109),
                CombatTestWorld.Funded(4, 39, 8, 175, 129)
            }, width: 44, height: 16, deposits: new[] { new int2(6, 2) });
            game.Place(game.Units[1], 30, 34);
            game.Place(game.Units[3], targetX - 4, 34);
            game.Place(game.Units[10], targetX, 34);
            game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetModule = FactoryModuleKind.Land, TargetUnitId = 111,
                NewOrderId = 1, ExitPosition = new float2(34, 34)
            });
            game.StepEconomy(15);
            Enable(game);
            game.StepAiFull();
            Assert.That(Decision(game).Choice.Action, Is.EqualTo(AtlasFactoryAction.Keep));
            game.StepEconomy(14);
            game.StepAiFull();
            Assert.That(Decision(game).Choice.Action, Is.EqualTo(AtlasFactoryAction.ChangeProduct));
            return game;
        }

        [Test]
        public void ThreatenedCoreSpecializesOnceOnlyWithSparePowerAndFactorySupport()
        {
            using var supplied = ThreatenedBase(170);
            using var limited = ThreatenedBase(109);
            WorkOrder[] Changes(CombatTestWorld game) => game.Orders.AsNativeArray().ToArray()
                .Where(job => job.Kind == WorkKind.CoreSpecialization).ToArray();

            Assert.That(Changes(limited), Is.Empty);
            Assert.That(limited.Economy[0].CoreEnergyGeneration, Is.EqualTo(4));
            var fortress = Changes(supplied).Single();
            Assert.That(fortress.ProducerId, Is.EqualTo(1));
            Assert.That(fortress.Specialization, Is.EqualTo(AtlasCoreForm.Fortress));
            Assert.That(fortress.InvestedEnergy, Is.Positive);
            Assert.That(supplied.Economy[0].CoreEnergyGeneration, Is.Zero);
            supplied.StepEconomy(14);
            supplied.StepAiFull();
            var continued = Changes(supplied).Single();
            Assert.That(continued.Id, Is.EqualTo(fortress.Id));
            Assert.That(continued.InvestedEnergy, Is.GreaterThan(fortress.InvestedEnergy));
        }

        static CombatTestWorld ThreatenedBase(ushort plant)
        {
            var seat = CombatTestWorld.Funded(0, 3, 8, 175, 108, 106, 107, 107, 109, plant);
            seat.StartingMass = 410;
            seat.StartingEnergy = 960;
            var game = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 8, 175, 111) },
                width: 32, height: 16, deposits: new[] { new int2(6, 2), new int2(8, 2) });
            game.Place(game.Units[1], 46, 34);
            game.Place(game.Units[8], 26, 34);
            game.Manager.SetComponentData(game.Units[0], new Health { Current = 2500 });
            Enable(game);
            game.StepEconomy(15);
            game.StepAiFull();
            return game;
        }
    }
}
