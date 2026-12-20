using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasDuelOrderTests
    {
        [Test]
        public void OrderRowsDistinguishChangingExitFromNewDeliveriesAndUpgrades()
        {
            var start = CombatTestWorld.Funded(0, 3, 3, 101, 108, 106);
            start.StartingMass = start.MassStorageCap = 350;
            start.StartingEnergy = start.EnergyStorageCap = 1200;
            using var game = new CombatTestWorld(new[] { start, CombatTestWorld.Funded(4, 14, 3) },
                configure: unit => unit.Combat.MoveSpeed = 0);
            game.Place(game.Units[0], 6, 14);
            game.Place(game.Units[1], 14, 14);
            game.Place(game.Units[2], 18, 14);
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            void Order(uint id, ushort product, float2 exit, int ticks, TechTier upgrade = default)
            {
                game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = 2, NewOrderId = id, TargetUnitId = product, ExitPosition = exit, UpgradeBaseTier = upgrade
                });
                for (int i = 0; i < ticks; i++)
                {
                    game.StepEconomy();
                    observer.Observe(game.Manager, game.Match);
                }
            }

            Order(1, 111, new float2(18, 14), 95); // 工程兵堵住出口，坦克付清后等待交付。
            Order(2, 111, new float2(22, 14), 1);
            Order(3, 113, new float2(14, 18), 90);
            Order(4, 111, new float2(14, 22), 45);
            Order(5, 112, new float2(10, 10), 46); // 中途转产，补付尾款后交付作战单位。
            Order(6, 111, new float2(18, 14), 45);
            Order(7, 111, new float2(18, 18), 46); // 同样补付尾款，这次只更换出口。
            Order(8, 0, default, 180, TechTier.T2);
            var rows = Export(game.State, observer.Seats[0]);
            Assert.That(rows, Has.Length.EqualTo(9));
            Assert.That(rows[0], Is.EqualTo("seat,order,producer,unit,kind,status,accepted,paid,delivered,id,mass,energy," +
                "transferredMass,transferredEnergy,paidMass,paidEnergy,paymentCount,relocated,combatDelivery,upgraded"));
            Assert.That(rows[1], Does.StartWith("0,1,2,111,Production,Canceled,1,90,0,0,"));
            Assert.That(rows[2], Does.StartWith("0,2,2,111,Production,Complete,96,96,96,"));
            Assert.That(rows[2], Does.EndWith(",35,120,0,0,0,True,False,0"));
            Assert.That(rows[3], Does.StartWith("0,3,2,113,Production,Complete,97,186,186,"));
            Assert.That(rows[3], Does.EndWith(",90,False,False,0"));
            Assert.That(rows[5], Does.EndWith(",45,False,True,0"));
            Assert.That(rows[7], Does.EndWith(",45,True,False,0"));
            var partial = rows[7].Split(',');
            for (int i = 12; i <= 15; i++)
                Assert.That(double.Parse(partial[i], CultureInfo.InvariantCulture), Is.EqualTo(i % 2 == 0 ? 17.5 : 60).Within(.001));
            Assert.That(rows[8], Does.StartWith("0,8,2,108,FactoryUpgrade,Complete,369,548,0,0,"));
            Assert.That(rows[8], Does.EndWith(",180,False,False,548"));
        }

        [TestCase(1, 0)]
        [TestCase(0, 1)]
        public void MissingChargeIsReportedEvenForAnUnfinishedOrder(float mass, float energy)
        {
            var seat = new AtlasSeatTimeline();
            seat.Orders.Add(new FactoryOrderOutcome
            {
                Order = new WorkOrder { Id = 1, InvestedMass = mass, InvestedEnergy = energy }
            });
            Assert.Throws<AssertionException>(() => Export(default, seat));
        }

        static string[] Export(MatchState end, AtlasSeatTimeline seat)
        {
            const string variable = "RTS_ATLAS_REPLAY_DIR";
            var previous = Environment.GetEnvironmentVariable(variable);
            var root = Path.GetFullPath(Path.Combine("Temp", $"atlas-orders-{Guid.NewGuid():N}"));
            var directory = root + "-duels";
            try
            {
                Environment.SetEnvironmentVariable(variable, root);
                using (var export = new AtlasEncounterExport("sample", duel: true))
                {
                    var config = MatchLaunchConfig.CreateAtlasDuel(1);
                    new AtlasDuelEvidence(export, config, (int)end.Tick).Write(config, end, seat, 0);
                }
                return File.ReadAllLines(Path.Combine(directory, "sample", "work.csv"));
            }
            finally
            {
                Environment.SetEnvironmentVariable(variable, previous);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}
