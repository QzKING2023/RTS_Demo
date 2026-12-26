using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasStrategicRules;

namespace RtsDemo.Tests
{
    public sealed class AtlasCoordinateLaunchTests
    {
        static CombatTestWorld Scenario(ushort launcher)
        {
            var cells = new MapCell[96 * 24];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / 96 < 12 ? ElevationTier.Plains : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(96, 24), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
            var seats = new[] { CombatTestWorld.Funded(0, 3, 3, 175, launcher),
                CombatTestWorld.Funded(4, 92, 3, 175) };
            var w = new CombatTestWorld(map, new MatchSetup { Seats = seats });
            w.Manager.AddBuffer<AiControlledSeat>(w.Match).Add(new AiControlledSeat { SeatIndex = 0 });
            w.Place(w.Units[1], 22, IsNuclearSubmarine(launcher) ? 66 : 22);
            return w;
        }

        static DoctrineContext Context(CombatTestWorld w)
        {
            var manager = w.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var c = new DoctrineContext
            {
                Manager = manager, Match = w.Match, Seat = manager.GetBuffer<SeatState>(w.Match)[0],
                Map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint,
                Observation = new StrategicObservation()
            };
            c.Commands = new DoctrineCommands(c);
            for (int i = 0; i < 2; i++)
            {
                var entity = w.Units[i];
                c.Allies.Add(new FriendlyUnit
                {
                    Entity = entity, Id = manager.GetComponentData<SimId>(entity).Value,
                    Seat = manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex,
                    Pose = w.Pose(i), Health = manager.GetComponentData<Health>(entity).Current,
                    Definition = w.Catalog.GetByIndex(manager.GetComponentData<UnitIdentity>(entity).CatalogIndex)
                });
            }
            return c;
        }

        [Test]
        public void SimulationRechecksSubmarineEligibilityAfterRequest()
        {
            using var w = Scenario(NuclearSubmarineId);
            var c = Context(w);
            var actor = c.Allies[1];
            var sub = new AtlasSubmarineStrategicState { LoadedMissiles = 1, RefitUnlocked = true };
            w.Manager.SetComponentData(actor.Entity, sub);
            Assert.That(AtlasCoordinateLaunch.TryRequest(c, actor, new float2(122, 22)), Is.True);

            sub.RefitUnlocked = false;
            w.Manager.SetComponentData(actor.Entity, sub);
            w.StepEconomy();
            Assert.That(w.Manager.GetBuffer<Projectile>(w.Match).Length, Is.Zero);
            Assert.That(w.Manager.GetComponentData<AtlasSubmarineStrategicState>(actor.Entity).LoadedMissiles,
                Is.EqualTo(1));
        }

        [TestCase(TacticalMissileSiloId, TacticalMissileRange, StrategicMissileTier.Tactical)]
        [TestCase(StrategicNuclearSiloId, StrategicSiloRange, StrategicMissileTier.Strategic)]
        [TestCase(NuclearSubmarineId, SubmarineStrategicRange, StrategicMissileTier.Strategic)]
        public void EmptyUnseenPointAtRangeLaunchesOnlyForEligibleSeat(ushort launcher, float range,
            StrategicMissileTier tier)
        {
            using var w = Scenario(launcher);
            var c = Context(w);
            var actor = c.Allies[1];
            var target = actor.Pose.Position + new float2(range, 0);
            foreach (var ally in c.Allies)
            {
                var sight = new IntelQuery.SurfaceSight(ally.Definition, ally.Pose.Center, false, false);
                Assert.That(sight.Sees(ref w.Map, target), Is.False);
            }
            Assert.That(c.Observation.Contacts, Is.Empty);
            Assert.That(AtlasCoordinateLaunch.TryRequest(c, actor, target), Is.False);
            if (IsNuclearSubmarine(launcher))
            {
                var sub = new AtlasSubmarineStrategicState { LoadedMissiles = 1 };
                w.Manager.SetComponentData(actor.Entity, sub);
                Assert.That(AtlasCoordinateLaunch.TryRequest(c, actor, target), Is.False);
                sub.RefitUnlocked = true;
                w.Manager.SetComponentData(actor.Entity, sub);
            }
            else w.Manager.SetComponentData(actor.Entity, new AtlasMissileSiloState { LoadedMissiles = 1 });

            var otherSeat = actor;
            otherSeat.Seat = 1;
            Assert.That(AtlasCoordinateLaunch.TryRequest(c, otherSeat, target), Is.False);
            Assert.That(AtlasCoordinateLaunch.TryRequest(c, c.Allies[0], target), Is.False);
            Assert.That(AtlasCoordinateLaunch.TryRequest(c, actor, new float2(-1, target.y)), Is.False);
            Assert.That(AtlasCoordinateLaunch.TryRequest(c, actor, target + new float2(1, 0)), Is.False);
            Assert.That(w.Manager.GetBuffer<AtlasStrategicCommand>(w.Match).Length, Is.Zero);

            Assert.That(AtlasCoordinateLaunch.TryRequest(c, actor, target), Is.True);
            var commands = w.Manager.GetBuffer<AtlasStrategicCommand>(w.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0].Kind, Is.EqualTo(AtlasStrategicCommandKind.LaunchMissile));
            Assert.That(commands[0].ActorSimId, Is.EqualTo(actor.Id));
            Assert.That(commands[0].SeatIndex, Is.EqualTo(c.Seat.SeatIndex));
            Assert.That(commands[0].TargetPosition, Is.EqualTo(target));

            w.StepEconomy();
            var shots = w.Manager.GetBuffer<Projectile>(w.Match);
            Assert.That(shots.Length, Is.EqualTo(1));
            Assert.That(shots[0].SourceId, Is.EqualTo(actor.Id));
            Assert.That(shots[0].AimPosition, Is.EqualTo(target));
            Assert.That(shots[0].StrategicTier, Is.EqualTo(tier));
            var remaining = IsNuclearSubmarine(launcher)
                ? w.Manager.GetComponentData<AtlasSubmarineStrategicState>(actor.Entity).LoadedMissiles
                : w.Manager.GetComponentData<AtlasMissileSiloState>(actor.Entity).LoadedMissiles;
            Assert.That(remaining, Is.Zero);
        }
    }
}
