using NUnit.Framework;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public sealed class AtlasRadarWarningTests
    {
        static CombatTestWorld Scenario()
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 4, 175, 154),
                CombatTestWorld.Funded(4, 42, 4, 175, 154)
            }, 48, 24);
            world.Place(world.Units[1], 32, 32);
            world.Place(world.Units[3], 160, 32);
            return world;
        }

        static Projectile Missile(byte team, float x, float speed) => new()
        {
            ShotId = 7, Team = team, LaunchTick = 15,
            StrategicTier = StrategicMissileTier.Strategic,
            Origin = new float3(x, 10, 32), Velocity = new float3(speed, 60, 0),
            Gravity = 10, Lifetime = Projectile.FlightLifetime(12, 10),
            AimPosition = new float2(x + speed * 12, 32)
        };

        static void Observe(CombatTestWorld world, AtlasRadarWarnings warnings, uint tick)
        {
            var state = world.State;
            state.Tick = tick;
            world.Manager.SetComponentData(world.Match, state);
            warnings.Update(world.Manager, world.Match);
        }

        [Test]
        public void HiddenTargetAndLauncherCannotChangeEqualHorizontalEchoes()
        {
            using var world = Scenario();
            var shot = Missile(1, 32, 9);
            AtlasRadarWarning Read(Projectile missile)
            {
                var shots = world.Manager.GetBuffer<Projectile>(world.Match);
                shots.Clear();
                shots.Add(missile);
                var warnings = new AtlasRadarWarnings(0);
                Observe(world, warnings, 15);
                Assert.That(warnings.Current[0].From, Is.EqualTo(AtlasIncomingDirection.Unknown));
                Observe(world, warnings, 16);
                return warnings.Current[0];
            }

            var original = Read(shot);
            shot.AimPosition = new float2(174, 62);
            Assert.That(Read(shot), Is.EqualTo(original));
            shot.SourceId = 104;
            shot.SourceSeat = 5;
            shot.Origin.y = 24;
            shot.Velocity.y = 36;
            shot.StrategicTier = StrategicMissileTier.Tactical;
            shot.Lifetime = Projectile.FlightLifetime(6, 12);
            Assert.That(Read(shot), Is.EqualTo(original));
            Assert.That(original.From, Is.EqualTo(AtlasIncomingDirection.West));
            Assert.That(original.MinCell, Is.EqualTo(new int2(8, 8)));
            Assert.That(original.MaxCell, Is.EqualTo(new int2(37, 8)));
            Assert.That(original.EarliestSecond, Is.Zero);
            Assert.That(original.LatestSecond, Is.EqualTo(14));
        }

        [Test]
        public void ReversedInsertionAndRenumberingPreserveCurrentAndSimultaneousLossOrder()
        {
            using var world = Scenario();
            var forward = new AtlasRadarWarnings(0);
            var reverse = new AtlasRadarWarnings(0);
            var missiles = new[] { Missile(1, 32, 9), Missile(1, 32, 9), Missile(1, 64, -9) };
            void Sample(AtlasRadarWarnings warnings, uint tick, bool reversed)
            {
                var shots = world.Manager.GetBuffer<Projectile>(world.Match);
                shots.Clear();
                for (int i = 0; i < missiles.Length; i++)
                {
                    var shot = missiles[reversed ? missiles.Length - 1 - i : i];
                    shot.ShotId = (uint)(i + 1);
                    shots.Add(shot);
                }
                Observe(world, warnings, tick);
            }

            for (uint tick = 15; tick <= 16; tick++)
            {
                Sample(forward, tick, false);
                Sample(reverse, tick, true);
                Assert.That(reverse.Current, Is.EqualTo(forward.Current));
            }
            Assert.That(forward.Current.Count, Is.EqualTo(3));
            Assert.That(forward.Current[0].From, Is.EqualTo(AtlasIncomingDirection.East));
            Assert.That(forward.Current[1].From, Is.EqualTo(AtlasIncomingDirection.West));
            Assert.That(forward.Current[2], Is.EqualTo(forward.Current[1]));
            world.Manager.GetBuffer<Projectile>(world.Match).Clear();
            Observe(world, forward, 17);
            Observe(world, reverse, 17);
            Assert.That(forward.Current, Is.Empty);
            Assert.That(reverse.Current, Is.Empty);
            Assert.That(forward.History.Count, Is.EqualTo(3));
            Assert.That(reverse.History, Is.EqualTo(forward.History));
        }

        [Test]
        public void BoundaryIsInclusiveAndBothTeamsOnlyObserveHostileMissiles()
        {
            using var world = Scenario();
            var shots = world.Manager.GetBuffer<Projectile>(world.Match);
            shots.Add(Missile(1, 96, 8));
            var opposite = Missile(0, 96, -8);
            opposite.ShotId = 8;
            shots.Add(opposite);
            var shell = Missile(1, 96, 0);
            shell.ShotId = 9;
            shell.StrategicTier = StrategicMissileTier.None;
            shots.Add(shell);
            foreach (byte team in new byte[] { 0, 1 })
            {
                var warnings = new AtlasRadarWarnings(team);
                Observe(world, warnings, 15);
                Assert.That(warnings.Current.Count, Is.EqualTo(1));
                Observe(world, warnings, 16);
                Assert.That(warnings.Current, Is.Empty);
                Assert.That(warnings.History.Count, Is.EqualTo(1));
                Assert.That(warnings.History[0].ObservedTick, Is.EqualTo(15));
            }
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void PowerLossOrRadarPauseFreezesHistoryAndBreaksContinuity(bool stalled, bool paused)
        {
            using var world = Scenario();
            world.Manager.GetBuffer<Projectile>(world.Match).Add(Missile(1, 40, 8));
            var warnings = new AtlasRadarWarnings(0);
            Observe(world, warnings, 15);
            Observe(world, warnings, 16);
            var last = warnings.Current[0];
            world.Manager.SetComponentData(world.Units[1], new EnergyConsumer { Stalled = stalled, RadarPaused = paused });
            Observe(world, warnings, 17);
            Assert.That(warnings.Current, Is.Empty);
            Observe(world, warnings, 18);
            Assert.That(warnings.History.Count, Is.EqualTo(1));
            Assert.That(warnings.History[0], Is.EqualTo(last));
            world.Manager.SetComponentData(world.Units[1], new EnergyConsumer { PoweredSeconds = 1 });
            Observe(world, warnings, 19);
            Assert.That(warnings.Current[0].From, Is.EqualTo(AtlasIncomingDirection.Unknown));
            world.Manager.GetBuffer<Projectile>(world.Match).Clear();
            Observe(world, warnings, 20);
            Assert.That(warnings.Current, Is.Empty);
            Assert.That(warnings.History[1].ObservedTick, Is.EqualTo(19));
        }

        [Test]
        public void DirectionUsesIncomingBearingAndRegionIncludesWholeEdgeCell()
        {
            var offsets = new[]
            {
                new float2(0, 1), new float2(1, 1), new float2(1, 0), new float2(1, -1),
                new float2(0, -1), new float2(-1, -1), new float2(-1, 0), new float2(-1, 1)
            };
            var center = new float2(10, 10);
            for (int i = 0; i < offsets.Length; i++)
            {
                var warning = AtlasRadarWarnings.Estimate(center + offsets[i], 30, center, 31, new int2(5), 4);
                Assert.That(warning.From, Is.EqualTo((AtlasIncomingDirection)(i + 1)));
                Assert.That(warning.EarliestSecond, Is.EqualTo(1));
                Assert.That(warning.LatestSecond, Is.EqualTo(2));
            }
            var edge = AtlasRadarWarnings.Estimate(new float2(18, 10), 30, new float2(19, 10), 31, new int2(5), 4);
            Assert.That(edge.MinCell, Is.EqualTo(new int2(4, 2)));
            Assert.That(edge.MaxCell, Is.EqualTo(edge.MinCell));
        }
    }
}
