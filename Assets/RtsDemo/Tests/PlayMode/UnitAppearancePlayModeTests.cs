#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class UnitAppearancePlayModeTests
    {
        private SpectatorBootstrap spectator;
        private UnitAppearance sample;
        private MatchLaunchConfig opening;
        private EntityManager Manager => spectator.ActiveWorld.EntityManager;

        [SetUp]
        public void SetUp()
        {
            sample = AssetDatabase.LoadAssetAtPath<UnitAppearance>("Assets/RtsDemo/Editor/Samples/Sample111.prefab");
            Assert.That(sample, Is.Not.Null);
            var field = new GameObject("Spectator appearance test");
            field.SetActive(false);
            spectator = field.AddComponent<SpectatorBootstrap>();
            field.GetComponent<BattlefieldRenderer>().SetMaterials(
                AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/BattlefieldUnlitOpaque.mat"),
                AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/BattlefieldUnlitOverlay.mat"));
            spectator.SetUnitAssets(AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/UnitDotsUnlit.mat"),
                AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset"));
            spectator.SetDefaultMatchMode(true, 1);
            spectator.PlaybackState.IsPaused = true;
            field.SetActive(true);

            // Twin Straits, seed 42. Four seats a side include both a mobile commander and a Prime Core.
            opening = MatchLaunchConfig.CreateDefault(4);
            opening.Scenario = new ScenarioDeployment(ScenarioKind.Static, 16, new[] { 1, 0, 0, 0 });
        }

        [TearDown]
        public void TearDown()
        {
            if (spectator != null) Object.DestroyImmediate(spectator.gameObject);
        }

        [UnityTest]
        public IEnumerator BothSeatsUseTheSampleAtTheCommittedCenterAlongsideOldUnitsAndBuildings()
        {
            spectator.LaunchMatch(opening, new[] { sample });
            yield return null;
            yield return null;

            var models = Object.FindObjectsByType<UnitAppearance>();
            foreach (byte seat in new byte[] { 0, 4 })
            {
                var unit = FindUnit(111, seat);
                var pose = Manager.GetComponentData<UnitPose>(unit);
                var model = models.Single(m => m.transform.position == (Vector3)pose.Center);
                Assert.That(model.UnitId, Is.EqualTo(111));
                Assert.That(model.transform.forward, Is.EqualTo((Vector3)math.forward(quaternion.RotateY(pose.HeadingRadians))));
                var properties = new MaterialPropertyBlock();
                model.SeatRegions.First().GetPropertyBlock(properties);
                Assert.That(properties.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(seat).Value));
                Assert.That(ShowsLegacyBody(unit), Is.False);
            }
            Assert.That(ShowsLegacyBody(FindUnit(101, 0)), Is.True, "Atlas commander");
            Assert.That(ShowsLegacyBody(FindUnit(201, 1)), Is.True, "Lattice Prime Core");
        }

        [UnityTest]
        public IEnumerator PausedObserverSwitchRemovesTheEnemyAndKeepsTheFriendlyBody()
        {
            spectator.LaunchMatch(opening, new[] { sample });
            yield return null;
            yield return null;
            var enemy = Manager.GetComponentData<UnitPose>(FindUnit(111, 4)).Center;
            var friendly = Manager.GetComponentData<UnitPose>(FindUnit(111, 0)).Center;
            var original = Object.FindObjectsByType<UnitAppearance>()
                .Single(m => m.transform.position == (Vector3)enemy);
            Assert.That(VisibleAt(enemy), Is.True);

            spectator.PlaybackState.ObserverTeamIndex = 0;
            spectator.PlaybackState.ApplyObserverIntel(Manager);
            yield return null;
            Assert.That(original == null || !original.gameObject.activeInHierarchy, Is.True, "No hidden enemy, even at the origin");
            Assert.That(VisibleAt(enemy), Is.False);
            Assert.That(VisibleAt(friendly), Is.True);
            spectator.PlaybackState.ObserverTeamIndex = -1;
            spectator.PlaybackState.ApplyObserverIntel(Manager);
            yield return null;
            Assert.That(VisibleAt(enemy), Is.True);
        }

        private static bool VisibleAt(float3 center) =>
            Object.FindObjectsByType<UnitAppearance>().Any(m => m.transform.position == (Vector3)center &&
                m.SeatRegions.Any(r => r.enabled && r.gameObject.activeInHierarchy));

        [UnityTest]
        public IEnumerator ConversionToWreckageRemovesTheBody()
        {
            spectator.LaunchMatch(opening, new[] { sample });
            yield return null;
            yield return null;
            var unit = FindUnit(111, 0);
            var center = Manager.GetComponentData<UnitPose>(unit).Center;
            Assert.That(VisibleAt(center), Is.True);
            Manager.SetComponentData(unit, new Health { Current = 0 });
            Step();
            yield return null;
            Assert.That(Manager.HasComponent<Wreckage>(unit), Is.True);
            Assert.That(VisibleAt(center), Is.False);
        }

        private void Step()
        {
            var world = spectator.ActiveWorld;
            var group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            var rate = group.RateManager;
            var time = world.Time;
            try
            {
                group.RateManager = null;
                var tick = Manager.GetComponentData<MatchState>(spectator.ActiveMatch).Tick + 1;
                world.SetTime(new Unity.Core.TimeData(tick / (double)MatchState.TickRate, 1f / MatchState.TickRate));
                group.Update();
                Assert.That(Manager.GetComponentData<MatchState>(spectator.ActiveMatch).Tick, Is.EqualTo(tick));
            }
            finally
            {
                group.RateManager = rate;
                world.SetTime(time);
            }
        }

        [UnityTest]
        public IEnumerator RelaunchWithoutDefinitionsRestoresTheBodyAndPreservesEveryTick()
        {
            spectator.LaunchMatch(opening, new[] { sample });
            yield return null;
            yield return null;
            var unit = FindUnit(111, 0);
            var center = Manager.GetComponentData<UnitPose>(unit).Center;
            Assert.That(VisibleAt(center), Is.True);
            var first = Trace();
            spectator.LaunchMatch(opening, System.Array.Empty<UnitAppearance>());
            Assert.That(VisibleAt(center), Is.False, "Old model still active in restart frame");
            yield return null;
            yield return null;
            Assert.That(ShowsLegacyBody(FindUnit(111, 0)), Is.True);
            Assert.That(Object.FindAnyObjectByType<UnitAppearance>(), Is.Null);
            Assert.That(TickDigest.FirstDifference(first, Trace()), Is.Null);
        }

        private TickDigest[] Trace()
        {
            var trace = new TickDigest[31];
            for (int i = 0; i < trace.Length; i++)
            {
                if (i != 0) Step();
                trace[i] = TickDigest.Capture(Manager, spectator.ActiveMatch);
            }
            return trace;
        }

        private Entity FindUnit(ushort id, byte seat)
        {
            using var query = Manager.CreateEntityQuery(typeof(Health), typeof(UnitIdentity), typeof(UnitSeatTeam));
            using var units = query.ToEntityArray(Allocator.Temp);
            return units.First(e => Manager.GetComponentData<UnitIdentity>(e).UnitId == id &&
                Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex == seat);
        }

        private bool ShowsLegacyBody(Entity unit)
        {
            var links = Manager.GetComponentData<UnitLayerLinks>(unit);
            return Visible(links.ChassisEntity) || Visible(links.TurretEntity);

            bool Visible(Entity layer) => Manager.Exists(layer) && Manager.HasComponent<MaterialMeshInfo>(layer) &&
                Manager.GetComponentData<UnitVisualParams>(layer).Value.x > 0;
        }
    }
}
#endif
