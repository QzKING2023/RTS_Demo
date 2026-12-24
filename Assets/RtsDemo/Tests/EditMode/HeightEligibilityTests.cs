using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace RtsDemo.Tests
{
    public class HeightEligibilityTests
    {
        static SeatSetup Seat(byte seat, ushort unit, int x)
        {
            ushort core = (ushort)(unit / 100 * 100 + 1);
            var setup = CombatTestWorld.Seat(seat, x, 1, core, troops: 0);
            setup.Loadout = new[] { setup.Loadout[0], new StartingUnit { UnitId = unit, Count = 1 } };
            setup.StartingEnergy = setup.EnergyStorageCap = 720;
            return setup;
        }

        internal static CombatTestWorld Pair(ushort source, ushort target, float distance, bool focus,
            HeightBandMask excluded = 0, bool detected = true, bool domain = true, bool shoal = false,
            bool rival = false)
        {
            bool water = source is 104 or 117 or 120 or 204 or 310;
            var right = Seat(4, target, 14);
            if (rival) right.Loadout = new[] { right.Loadout[0], right.Loadout[1], new StartingUnit { UnitId = 105, Count = 1 } };
            var game = new CombatTestWorld(new[] { Seat(0, source, 1), right },
                terrain: (x, z) => new MapCell(water && z >= 3
                    ? shoal && x == 5 ? ElevationTier.Shallows : ElevationTier.Seabed
                    : ElevationTier.Plains),
                configure: a =>
                {
                    a.Combat.MoveSpeed = 0;
                    a.Combat.SonarRange = a.Combat.RadarRange = detected ? 32 : 0;
                    a.Combat.OpticalRange = 10;
                    if (a.UnitId == source) a.Space.ExcludedTargetBands = excluded;
                    if (a.UnitId == source && !domain) a.Weapon.TargetDomains = CombatDomainMask.Land;
                });
            game.Place(game.Units[1], 14, 22);
            game.Place(game.Units[3], 14 + distance, 22);
            if (rival) game.Place(game.Units[4], 14, 10);
            if (focus)
            {
                var order = new EndgameCoreFocus();
                order.BySeat.Add(game.Manager.GetComponentData<SimId>(game.Units[3]).Value);
                game.Manager.AddComponentData(game.Match, order);
            }
            return game;
        }

        [TestCase((ushort)105, (ushort)121, HeightBandMask.HighAir)]
        [TestCase((ushort)104, (ushort)120, HeightBandMask.Deep)]
        [TestCase((ushort)116, (ushort)121, HeightBandMask.HighAir)]
        [TestCase((ushort)117, (ushort)120, HeightBandMask.Deep)]
        public void HeightConditionAloneCanExcludeAnInRangePair(ushort source, ushort target, HeightBandMask band)
        {
            foreach (bool focus in new[] { false, true })
            foreach (bool eligible in new[] { true, false })
            {
                using var game = Pair(source, target, 16, focus, eligible ? 0 : band);
                Verify(game, eligible, eligible);
            }
        }

        [Test]
        public void AllDefaultPairsUseInclusiveHorizontalDistance([Values] bool focus, [Values(15.99f, 16f, 16.01f)] float distance)
        {
            foreach (ushort source in new ushort[] { 116, 105, 205, 309, 117, 104, 120, 204, 310 })
            {
                ushort[] targets = source is 116 or 105 or 205 or 309
                    ? new ushort[] { 105, 121, 205, 305, 309 } : new ushort[] { 104, 120, 204, 304, 310 };
                foreach (ushort target in targets)
                {
                    using var game = Pair(source, target, distance, focus);
                    Verify(game, distance <= 16, distance <= 16);
                }
            }
        }

        [Test]
        public void SeparateContactAndDomainFromOcclusion([Values] bool focus)
        {
            using var noContact = Pair(104, 120, 16, focus, detected: false);
            Verify(noContact, false, false);
            using var noDomain = Pair(104, 120, 16, focus, domain: false);
            Verify(noDomain, false, false);
            using var occluded = Pair(104, 120, 16, focus, shoal: true);
            Verify(occluded, true, false);
            using var surface = Pair(117, 120, 16, focus, shoal: true);
            Verify(surface, true, false);
        }

        [TestCase(false, 16f, 4)]
        [TestCase(false, 12f, 3)]
        [TestCase(true, 16f, 3)]
        [TestCase(true, 16.01f, 4)]
        public void FocusPrecedesNearestThenStableId(bool focus, float distance, int expected)
        {
            using var game = Pair(116, 121, distance, focus, rival: true);
            game.Step();
            Assert.That(game.Manager.GetComponentData<WeaponState>(game.Units[1]).TargetId,
                Is.EqualTo(game.Manager.GetComponentData<SimId>(game.Units[expected]).Value));
        }

        [Test]
        public void TankSightFollowsFixedStepsAndPausedSwitchesWithoutChangingSimulation()
        {
            using var visuals = new UnitVisualTestWorld();
            static CombatTestWorld Battle() => new(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175),
                CombatTestWorld.Funded(4, 24, 6, 175, 111)
            }, width: 32, height: 16);
            using var control = Battle();
            using var game = Battle();
            var manager = game.Manager;
            var tank = game.Units[2];
            using var query = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
            Assert.That(catalog.Value.TryGetById(111, out var definition));
            UnitPresentationSpawner.Attach(manager, tank, definition, visuals.MeshLibrary);
            var links = manager.GetComponentData<UnitLayerLinks>(tank);
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            var layers = manager.World.CreateSystem(typeof(UnitVisualSystem));
            var playback = new SpectatorPlaybackState();
            void Check(int team, ObserverContact expected)
            {
                uint tick = game.State.Tick;
                playback.ObserverTeamIndex = team;
                playback.ApplyObserverIntel(manager);
                Assert.That(SpectatorMotion.ContactAt(manager, tank, tick, team), Is.EqualTo(expected));
                Assert.That(SpectatorMotion.ContactAt(manager, tank, tick + 1, team), Is.EqualTo(ObserverContact.Hidden));
                Assert.That(SpectatorMotion.ContactAt(manager, tank, tick, team == 0 ? 1 : 0),
                    Is.EqualTo(ObserverContact.Hidden));
                layers.Update(manager.World.Unmanaged);
                Assert.That(manager.GetComponentData<UnitVisualParams>(links.ChassisEntity).Value.x > .001f,
                    Is.EqualTo(expected == ObserverContact.Identified));
                Assert.That(manager.GetComponentData<UnitVisualParams>(links.RadarSquare).Value.x > .001f,
                    Is.EqualTo(expected == ObserverContact.Anonymous));
                Assert.That(game.State.Tick, Is.EqualTo(tick));
                Assert.That(TickDigest.Capture(manager, game.Match).CsvRow(),
                    Is.EqualTo(TickDigest.Capture(control.Manager, control.Match).CsvRow()));
            }

            playback.ObserverTeamIndex = 0;
            playback.ApplyObserverIntel(manager);
            foreach (var mask in new[] { IntelMask.Radar, IntelMask.None, IntelMask.Optical })
            {
                playback.IsPaused = false;
                control.Step();
                game.Step();
                // Inject identical committed contacts to isolate presentation from sensor ranges.
                var contacts = new TeamIntel { Team0 = new IntelEcho { Mask = mask, Position = new float2(30, 22) } };
                control.Manager.SetComponentData(control.Units[2], contacts);
                manager.SetComponentData(tank, contacts);
                motion.Update();
                var expected = mask == IntelMask.Radar ? ObserverContact.Anonymous :
                    mask == IntelMask.None ? ObserverContact.Hidden : ObserverContact.Identified;
                Assert.That(SpectatorMotion.ContactAt(manager, tank, game.State.Tick, 0), Is.EqualTo(expected));
                Check(-1, ObserverContact.Identified);
                Check(1, ObserverContact.Identified);
                Check(0, expected);
                playback.IsPaused = true;
                Check(-1, ObserverContact.Identified);
                Check(1, ObserverContact.Identified);
                Check(0, expected);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IdentificationLossAndChangingTheViewDoNotChangeCommittedEvents(bool water)
        {
            ushort source = water ? (ushort)104 : (ushort)105;
            ushort target = water ? (ushort)120 : (ushort)121;
            using var visuals = new UnitVisualTestWorld();
            using var control = Pair(source, target, 8, false);
            using var game = Pair(source, target, 8, false);
            var manager = game.Manager;
            using var query = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
            var unit = game.Units[3];
            Assert.That(catalog.Value.TryGetById(target, out var def));
            UnitPresentationSpawner.Attach(manager, unit, def, visuals.MeshLibrary);
            var links = manager.GetComponentData<UnitLayerLinks>(unit);
            var system = manager.World.CreateSystem(typeof(UnitVisualSystem));
            var observer = new SpectatorPlaybackState();
            float Alpha(Entity layer) => manager.GetComponentData<UnitVisualParams>(layer).Value.x;
            void Observe(int team)
            {
                observer.ObserverTeamIndex = team;
                observer.ApplyObserverIntel(manager);
                system.Update(manager.World.Unmanaged);
            }

            float health = manager.GetComponentData<Health>(unit).Current;
            for (int tick = 1; tick <= 46; tick++)
            {
                float x = tick == 1 ? 22 : tick == 2 ? 50 : 30;
                control.Place(control.Units[3], x, 22);
                game.Place(unit, x, 22);
                control.Step();
                game.Step();
                Observe(-1);
                Assert.That(Alpha(links.ChassisEntity), Is.Positive);
                Observe(0);
                bool identified = tick == 1;
                bool echo = tick > 2;
                Assert.That(Alpha(links.ChassisEntity) > 0, Is.EqualTo(identified));
                Assert.That(Alpha(links.RadarSquare) > 0, Is.EqualTo(echo && !water));
                Assert.That(Alpha(links.SonarDiamond) > 0, Is.EqualTo(echo && water));
                if (!identified)
                {
                    Assert.That(Alpha(links.IconEntity) + Alpha(links.ShadowEntity), Is.Zero);
                    Assert.That(manager.GetComponentData<LocalTransform>(links.ChassisEntity).Position, Is.EqualTo(float3.zero));
                }
                if (echo)
                {
                    var marker = water ? links.SonarDiamond : links.RadarSquare;
                    Assert.That(manager.GetComponentData<LocalTransform>(marker).Position,
                        Is.EqualTo(new float3(30, water ? 3.15f : 4.15f, 22)));
                    Assert.That(manager.GetComponentData<UnitSeatColor>(marker).Value, Is.EqualTo(new float4(1)));
                }
                Observe(1);
                Assert.That(Alpha(links.ChassisEntity), Is.Positive);
                Assert.That(Alpha(links.RadarSquare) + Alpha(links.SonarDiamond), Is.Zero);
                var model = manager.GetComponentData<LocalTransform>(links.ChassisEntity);
                model.Position.y += tick;
                manager.SetComponentData(links.ChassisEntity, model);
                manager.SetComponentData(unit, new UnitVisualState { VisualScale = 2 });
                Assert.That(TickDigest.FirstDifference(new[] { TickDigest.Capture(control.Manager, control.Match) },
                    new[] { TickDigest.Capture(manager, game.Match) }), Is.Null);
            }
            Assert.That(manager.GetComponentData<Health>(unit).Current, Is.LessThan(health));
            game.Kill(3);
            game.Step();
            Observe(0);
            SpectatorBootstrap.AttachWreck(manager, unit, catalog, visuals.MeshLibrary);
            Assert.That(Alpha(unit), Is.Zero);
            Observe(1);
            Assert.That(Alpha(unit), Is.Positive);
            Observe(0);
            Assert.That(Alpha(unit), Is.Zero);
        }

        static void Verify(CombatTestWorld game, bool candidate, bool selected)
        {
            var manager = game.Manager;
            var source = game.Units[1];
            var target = game.Units[3];
            using var query = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
            UnitDefinitionBlob Definition(Entity e) =>
                catalog.Value.GetByIndex(manager.GetComponentData<UnitIdentity>(e).CatalogIndex);
            var a = Definition(source);
            var b = Definition(target);
            var pair = $"{a.Identity.UnitId} → {b.Identity.UnitId}";
            Assert.That(a.Weapon.Range, Is.EqualTo(16), pair);
            var health = manager.GetComponentData<Health>(target).Current;
            game.Step();
            var contact = manager.GetComponentData<TeamIntel>(target).Team0.Mask;
            var distance = math.distancesq(game.Pose(1).Position, game.Pose(3).Position);
            Assert.That(LandCombatSystem.IsCandidate(a, b, distance, contact), Is.EqualTo(candidate), pair);
            Assert.That(manager.GetComponentData<WeaponState>(source).TargetId,
                Is.EqualTo(selected ? manager.GetComponentData<SimId>(target).Value : 0u), pair);
            game.Step(44);
            Assert.That(!manager.HasComponent<Health>(target) || manager.GetComponentData<Health>(target).Current < health,
                Is.EqualTo(selected), pair);
        }
    }
}
