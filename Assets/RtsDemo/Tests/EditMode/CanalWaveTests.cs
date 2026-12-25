using NUnit.Framework;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Tests.EditMode
{
    public sealed class CanalWaveTests
    {
        [Test]
        public void HullResponseSeparatesSwellAccelerationTurnAndGunRecoil()
        {
            Assert.AreEqual(0, CanalWaves.Exposure(-1));
            Assert.That(CanalWaves.Exposure(6), Is.InRange(.3f, .4f));
            Assert.AreEqual(1, CanalWaves.Exposure(14));
            var point = new float2(184, 114);
            float3 peak = default;
            for (int i = 0; i < 20; i++)
            {
                float t = i * .25f;
                var light = CanalWaves.Sample(114, point, quaternion.identity, t, 14, default);
                var heavy = CanalWaves.Sample(119, point, quaternion.identity, t, 14, default);
                var values = new float3(light.Offset.y, light.Pitch, light.Roll);
                peak = math.max(peak, math.abs(values));
                Assert.IsTrue(math.all(math.abs(new float3(heavy.Offset.y, heavy.Pitch, heavy.Roll)) <=
                    math.abs(values) * .6f + .0001f));
            }
            Assert.IsTrue(math.all(peak > new float3(.12f, 2, 2)));

            var motion = new UnitMotion { Speed = 1 };
            var cruise = CanalWaves.Sample(114, point, quaternion.identity, 0, 14, motion);
            motion.Acceleration = 1;
            motion.Turn = .25f;
            var turn = CanalWaves.Sample(114, point, quaternion.identity, 0, 14, motion);
            Assert.Less(turn.Pitch, cruise.Pitch - 2);
            Assert.Greater(turn.Roll, cruise.Roll + 5);
            motion.Fire = 1;
            Assert.AreEqual(turn, CanalWaves.Sample(114, point, quaternion.identity, 0, 14, motion));
            motion.Additional.Add(new MountMotion { Fire = 1, AimDegrees = 90 });
            var broadside = CanalWaves.Sample(114, point, quaternion.identity, 0, 14, motion);
            Assert.Less(broadside.Offset.x, -.08f);
            Assert.Greater(broadside.Roll, turn.Roll + 2);
            var salvo = CanalWaves.Sample(119, point, quaternion.identity, 0, 14, new UnitMotion { Fire = 1 });
            Assert.Less(salvo.Offset.z, -.1f);
        }

        [Test]
        public void TogglingWavesOnlyMovesVisibleSurfaceModelAndPreservesTickDigest()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 28, 42, 175, 114, 104), CombatTestWorld.Funded(4, 95, 47)
            } });
            var ship = game.Units[1];
            var sub = game.Units[2];
            game.Place(ship, 184, 114);
            game.Place(sub, 192, 114);
            var manager = game.Manager;
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(ship);
            view.Attach(sub);
            var observer = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            var go = new GameObject();
            try
            {
                var renderer = go.AddComponent<BattlefieldRenderer>();
                using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
                renderer.Build(map, false, maps.GetSingleton<MapBlueprintSingleton>().Blueprint);
                manager.World.GetExistingSystemManaged<UnitAppearanceSystem>().Battlefield = renderer;
                var water = go.GetComponent<MeshRenderer>().sharedMaterials[2];
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(water.shader));
                for (int tick = 0; tick <= 1; tick++)
                {
                    if (tick > 0) game.Step();
                    observer.Update();
                    renderer.SetMatchTime((float)game.State.MatchElapsedSeconds);
                    var before = TickDigest.Capture(manager, game.Match).CsvRow();
                    renderer.WavesEnabled = false;
                    view.Draw();
                    Assert.AreEqual(Vector4.zero, water.GetVector("_SwellWave"));
                    var flat = view.Model(ship).transform.localToWorldMatrix;
                    var submerged = view.Model(sub).transform.localToWorldMatrix;
                    Assert.AreEqual(before, TickDigest.Capture(manager, game.Match).CsvRow());
                    renderer.WavesEnabled = true;
                    view.Draw();
                    Assert.Greater(water.GetVector("_SwellWave").w, 0);
                    Assert.AreNotEqual(flat, view.Model(ship).transform.localToWorldMatrix);
                    Assert.AreEqual(submerged, view.Model(sub).transform.localToWorldMatrix);
                    Assert.AreEqual(before, TickDigest.Capture(manager, game.Match).CsvRow());
                }
                manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = 1 });
                manager.SetComponentData(ship, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Sonar } });
                observer.Update();
                view.Draw();
                Assert.IsNull(view.Model(ship));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
