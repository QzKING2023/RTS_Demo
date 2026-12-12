using System.Linq;
using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AssassinationMatchTests
    {
        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)]
        public void AutonomousTeamsReachRepeatableTerminalTick(int n)
        {
            var seats = Enumerable.Range(0,2*n).Select(i => CombatTestWorld.Seat(
                (byte)(i/n*4+i%n), i<n ? 2 : 9, 1+i%n*2, (ushort)(i<n ? 101 : 201))).ToArray();
            MatchState first = default;
            for (int run = 0; run < 2; run++)
            {
                using var f = new CombatTestWorld(seats,padding:run*13);
                Assert.That(f.Units.Length,Is.EqualTo(4*n));
                Assert.That(f.Manager.GetBuffer<SeatState>(f.Match).Length,Is.EqualTo(2*n));
                var prime = f.Units[2*n];
                var start = f.Manager.GetComponentData<UnitPose>(prime);
                for (int i = 0; i < 4000 && !f.State.Finished; i++) f.Step();
                Assert.That(f.State.Finished,Is.True);
                Assert.That(f.State.WinningTeam,Is.InRange(0,1));
                Assert.That(f.Manager.GetComponentData<UnitPose>(prime).Position,Is.EqualTo(start.Position));
                var terminal = f.State;
                Assert.That(terminal.MatchElapsedSeconds,Is.EqualTo(terminal.Tick/30d));
                f.Step(5);
                Assert.That(f.State,Is.EqualTo(terminal));
                if (run == 0) first = terminal;
                else Assert.That(terminal,Is.EqualTo(first));
            }
        }

        [Test]
        public void TickStateAgreesAcrossEntityAllocationHistories()
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1), CombatTestWorld.Seat(4,8,1)};
            using var left = new CombatTestWorld(seats);
            using var right = new CombatTestWorld(seats.Reverse().ToArray(),padding:19);
            for (int tick = 0; tick < 320; tick++)
            {
                left.Step();
                right.Step();
                Assert.That(left.State,Is.EqualTo(right.State));
                for (int i = 0; i < left.Units.Length; i++)
                {
                    var a = left.Units[i];
                    var b = right.Units[i];
                    Assert.That(left.Pose(i),Is.EqualTo(right.Pose(i)));
                    bool alive = left.Manager.HasComponent<Health>(a);
                    Assert.That(right.Manager.HasComponent<Health>(b),Is.EqualTo(alive));
                    if (alive)
                    {
                        Assert.That(left.Manager.GetComponentData<Health>(a),Is.EqualTo(right.Manager.GetComponentData<Health>(b)));
                        Assert.That(left.Manager.GetComponentData<WeaponState>(a),Is.EqualTo(right.Manager.GetComponentData<WeaponState>(b)));
                    }
                    else Assert.That(left.Manager.GetComponentData<Wreckage>(a),Is.EqualTo(right.Manager.GetComponentData<Wreckage>(b)));
                }
            }
        }

        [Test]
        public void LastMotherMassEliminatesOnlyItsSeatAndDestroysVisualLayers()
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1,301,2), CombatTestWorld.Seat(1,1,6),
                CombatTestWorld.Seat(4,14,1),CombatTestWorld.Seat(5,14,6)};
            using var f = new CombatTestWorld(seats,configure:a => { if (a.UnitId == 302) a.Chassis.IsStructure = true; });
            var manager = f.Manager;
            var layer = manager.CreateEntity();
            manager.AddComponentData(f.Units[2],new UnitLayerLinks { ChassisEntity = layer });
            f.Kill(0);
            f.Step();
            Assert.That(manager.GetBuffer<SeatState>(f.Match)[0].LiveCores,Is.EqualTo(1));
            Assert.That(manager.HasComponent<Health>(f.Units[2]),Is.True);
            f.Kill(1);
            f.Step();
            Assert.That(f.State.Finished,Is.False);
            Assert.That(manager.Exists(layer),Is.False);
            Assert.That(manager.HasComponent<UnitLayerLinks>(f.Units[2]),Is.False);
            Assert.That(manager.GetComponentData<Wreckage>(f.Units[2]).MassValue,Is.EqualTo(17.5f));
            Assert.That(manager.GetComponentData<Wreckage>(f.Units[0]).MassValue,Is.EqualTo(280));
            var before = f.Pose(3);
            f.Step();
            Assert.That(f.Pose(3).Position,Is.Not.EqualTo(before.Position));
            f.Kill(3);
            f.Step();
            Assert.That(f.State.WinningTeam,Is.EqualTo(1));
            Assert.That(f.State.MatchElapsedSeconds,Is.EqualTo(4/30d));
        }

        [TestCase(false)] [TestCase(true)]
        public void CoincidentFinalHitsUseShotIdWithExplicitTeamAssignments(bool reverse)
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1, troops:0),CombatTestWorld.Seat(1,9,1, troops:0)};
            seats[0].OverrideTeam = seats[1].OverrideTeam = true;
            seats[0].TeamIndex = 1;
            using var f = new CombatTestWorld(seats,configure:a => a.Weapon.Mode = WeaponMode.None);
            var shots = f.Manager.GetBuffer<Projectile>(f.Match);
            for (int n = 0; n < 2; n++)
            {
                int i = reverse ? 1-n : n;
                var p = f.Pose(i);
                shots.Add(new Projectile { ShotId = (uint)(i+1), Team = (byte)i, LaunchTick = 1,
                    Origin = new float3(p.Position.x,p.Elevation+1,p.Position.y), Damage = 9999, Lifetime = 1 });
            }
            f.Step();
            Assert.That(f.State.WinningTeam,Is.Zero);
            Assert.That(f.Manager.HasComponent<Wreckage>(f.Units[0]),Is.True);
            Assert.That(f.Manager.HasComponent<Health>(f.Units[1]),Is.True);
        }

        [Test]
        public void SerializedDefinitionsMatchFactory()
        {
            var serialized = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            var expected = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                Assert.That(serialized, Is.Not.Null);
                var actualDefinitions = serialized.Definitions.OrderBy(definition => definition.UnitId).ToArray();
                var expectedDefinitions = expected.Definitions.OrderBy(definition => definition.UnitId).ToArray();
                Assert.That(actualDefinitions.Length, Is.EqualTo(expectedDefinitions.Length));
                for (int i = 0; i < expectedDefinitions.Length; i++)
                {
                    var actual = actualDefinitions[i];
                    var definition = expectedDefinitions[i];
                    string unit = $"Unit {definition.UnitId}";
                    Assert.That(actual.UnitId, Is.EqualTo(definition.UnitId), unit);
                    Assert.That(actual.DisplayName, Is.EqualTo(definition.DisplayName), unit);
                    Assert.That(actual.Faction, Is.EqualTo(definition.Faction), unit);
                    Assert.That(actual.Domain, Is.EqualTo(definition.Domain), unit);
                    Assert.That(actual.Role, Is.EqualTo(definition.Role), unit);
                    Assert.That(actual.Tier, Is.EqualTo(definition.Tier), unit);
                    Assert.That(actual.Chassis, Is.EqualTo(definition.Chassis), unit);
                    Assert.That(actual.Space, Is.EqualTo(definition.Space), unit);
                    Assert.That(actual.Turret, Is.EqualTo(definition.Turret), unit);
                    Assert.That(actual.Combat, Is.EqualTo(definition.Combat), unit);
                    Assert.That(actual.Weapon, Is.EqualTo(definition.Weapon), unit);
                    Assert.That(actual.Economy, Is.EqualTo(definition.Economy), unit);
                    Assert.That(actual.WreckageFraction, Is.EqualTo(definition.WreckageFraction), unit);
                }
            }
            finally { UnitVisualTestWorld.DestroyCatalog(expected); }
        }
    }
}
