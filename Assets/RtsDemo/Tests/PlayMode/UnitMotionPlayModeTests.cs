#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class UnitMotionPlayModeTests
    {
        static UnitAppearance Sample =>
            AssetDatabase.LoadAssetAtPath<UnitAppearance>("Assets/RtsDemo/Editor/Samples/Sample111.prefab");

        [UnityTest]
        public IEnumerator CombatAndTerrain() => FixedEngagement.Check(111, Sample);

        [UnityTest]
        public IEnumerator AssassinationClearsTheDefeatedModelsWithoutAnotherTick()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            duel.View.GetComponent<StrategicZoomController>().SetView(SpectatorView.Near);
            yield return null;
            var defeated = duel.Model(duel.Right);
            Assert.That(defeated, Is.Not.Null);
            var manager = duel.Manager;
            using (var query = manager.CreateEntityQuery(typeof(Health), typeof(UnitIdentity), typeof(UnitSeatTeam)))
            using (var units = query.ToEntityArray(Allocator.Temp))
            {
                foreach (var unit in units)
                    if (manager.GetComponentData<UnitSeatTeam>(unit).TeamIndex == 1 &&
                        manager.GetComponentData<UnitIdentity>(unit).IsCommandCore)
                        manager.SetComponentData(unit, new Health { Current = 0 });
            }
            duel.Step();
            yield return null;
            Assert.That(manager.GetComponentData<MatchState>(duel.Match).Finished, Is.True);
            Assert.That(manager.HasComponent<Wreckage>(duel.Right), Is.True);
            Assert.That(defeated == null || !defeated.gameObject.activeInHierarchy, Is.True);
            Assert.That(duel.Model(duel.Left), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator CommittedTurnMovesTheSamplePivotWhileTheRootKeepsTheExactPose()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111, new[] { Sample });
            yield return null;
            var model = duel.Model(duel.Left);
            var pivot = model.MovingParts[0];
            var initial = pivot.localRotation;
            duel.Step();
            yield return null;
            Assert.That(model.transform.position, Is.EqualTo((Vector3)duel.Manager.GetComponentData<UnitPose>(duel.Left).Center));
            Assert.That(Quaternion.Angle(pivot.localRotation, initial), Is.GreaterThan(1));
            var held = pivot.localRotation;
            yield return null;
            Assert.That(pivot.localRotation, Is.EqualTo(held));
        }

        [UnityTest]
        public IEnumerator ConsecutiveShotsStartAtTheVisibleMovingTip()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111, new[] { Sample });
            yield return null;
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            for (int i = 0; i < 2; i++)
            {
                uint reload = duel.Manager.GetComponentData<WeaponState>(duel.Right).NextFireTick;
                while (duel.Tick < 40 && duel.Manager.GetComponentData<WeaponState>(duel.Right).NextFireTick == reload)
                    duel.Step();
                yield return null;
                Vector3 tip = duel.Model(duel.Right).EffectOrigin.position;
                Assert.That(duel.Model(duel.Right).Motion.ShotNumber, Is.EqualTo(i + 1));
                Assert.That(effects.TracerCount, Is.EqualTo(2));
                float Distance(int n) => Vector3.Distance(effects.BodyMatrix(4, n).MultiplyPoint3x4(Vector3.zero), tip);
                Assert.That(Mathf.Min(Distance(0), Distance(1)), Is.LessThan(.001f));
            }
        }

        [UnityTest]
        public IEnumerator UnconfiguredUnitsKeepTheLegacyFlashTracerAndSporeInMixedMatches()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Inspecting projectile silhouettes requires a graphics device.");
            using var duel = new FixedEngagement();
            var target = RenderTexture.GetTemporary(256, 256, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                duel.View.targetTexture = target;
                foreach (var configured in new ushort[] { 311, 111 })
                {
                    duel.Launch(111, 311, UnitAppearance.LoadDefaults().Where(p => p.UnitId == configured).ToArray());
                    yield return null;
                    var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
                    while (duel.Tick < 15) duel.Step();
                    yield return null;
                    if (configured == 311)
                    {
                        Assert.That(effects.FlashCount, Is.EqualTo(1));
                        CheckColor(0, new Vector3(-.45f, 0, 0), "legacy flash");
                    }
                    duel.Step();
                    duel.Step();
                    yield return null;
                    if (configured == 311)
                        CheckColor(0, new Vector3(0, 0, .5f), "legacy tracer");
                    else
                        CheckColor(4, new Vector3(-.24f, 0, -.22f), "legacy spore's outer lobe");

                    void CheckColor(byte seat, Vector3 local, string label)
                    {
                        var body = effects.BodyMatrix(seat, 0);
                        var camera = duel.View;
                        camera.orthographicSize = 1;
                        camera.transform.rotation = Quaternion.Euler(90, 0, 0);
                        camera.transform.position = body.MultiplyPoint3x4(Vector3.zero) + Vector3.up * 9;
                        duel.CaptureFrame(target, pixels);
                        Vector3 screen = camera.WorldToScreenPoint(body.MultiplyPoint3x4(local));
                        var color = pixels.GetPixel(Mathf.RoundToInt(screen.x), Mathf.RoundToInt(screen.y));
                        camera.GetComponent<StrategicZoomController>().ApplyAndSync();
                        Assert.That(color.r, Is.GreaterThan(.88f), $"{label} at {local} was {color}");
                        Assert.That(color.b, Is.LessThan(seat == 0 ? .7f : .2f), label);
                    }
                }
            }
            finally
            {
                duel.View.targetTexture = null;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator OpticalLossCancelsTheShotEvenWhenItsPositionRemainsInView()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111, new[] { Sample });
            var control = duel.Spectator.PlaybackState;
            control.ObserverTeamIndex = 1;
            control.ApplyObserverIntel(duel.Manager);
            yield return null;
            yield return null;
            Assert.That(duel.Model(duel.Left), Is.Null);
            while (duel.Tick < 40 && duel.Manager.GetComponentData<WeaponState>(duel.Left).NextFireTick == 0)
                duel.Step();
            yield return null;
            var model = duel.Model(duel.Left);
            var shots = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            Assert.That(shots.TracerCount, Is.EqualTo(2));
            var optical = duel.Manager.GetComponentData<TeamIntel>(duel.Left);
            var layers = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Left);
            var echo = new IntelEcho { Mask = IntelMask.Radar, Position = new float2(143, 48) };
            duel.Manager.SetComponentData(duel.Left, new TeamIntel { Team1 = echo });
            yield return null;
            Assert.That(model == null || !model.gameObject.activeInHierarchy, Is.True);
            Assert.That(shots.TracerCount, Is.EqualTo(1), "Only the friendly projectile may remain");
            Assert.That(shots.FlashCount, Is.EqualTo(1));
            Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(layers.ShadowEntity).Value.x, Is.Zero);
            Assert.That(duel.Manager.GetComponentData<LocalTransform>(layers.RadarSquare).Position.xz, Is.EqualTo(echo.Position));
            duel.Manager.SetComponentData(duel.Left, default(TeamIntel));
            yield return null;
            Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(layers.RadarSquare).Value.x, Is.Zero);
            duel.Manager.SetComponentData(duel.Left, optical);
            yield return null;
            Assert.That(shots.TracerCount, Is.EqualTo(1), "Do not replay across an identification gap");
            Assert.That(duel.Model(duel.Left).Motion.Fire, Is.Zero);
            Assert.That(duel.Model(duel.Left).Motion.Speed, Is.Zero);
        }

        [UnityTest]
        public IEnumerator AFiredShotReactsThroughMultipleCommittedTicksAndHoldsOnPause()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111, new[] { Sample });
            yield return null;
            yield return null;
            var model = duel.Model(duel.Left);
            var pivot = model.MovingParts[0];
            var rest = pivot.localPosition;
            while (duel.Tick < 40 && duel.Manager.GetComponentData<WeaponState>(duel.Left).NextFireTick == 0)
                duel.Step();
            Assert.That(duel.Manager.GetBuffer<Projectile>(duel.Match).Length, Is.GreaterThan(0));
            duel.Step();
            yield return null;
            Assert.That(model.Motion.Speed, Is.GreaterThan(0));
            Assert.That(pivot.localPosition.z, Is.LessThan(rest.z));
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            Vector3 tip = model.EffectOrigin.position;
            float Distance(int n) => Vector3.Distance(effects.BodyMatrix(0, n).MultiplyPoint3x4(Vector3.zero), tip);
            float Nearest() => Mathf.Min(Distance(0), Distance(1));
            Assert.That(effects.TracerCount, Is.EqualTo(2));
            Assert.That(Nearest(), Is.LessThan(.001f), "The first rendered Tick is one commit after launch");
            var recoil = pivot.localPosition;
            var playback = duel.Spectator.PlaybackState;
            playback.Speed = 4;
            playback.ApplyTimeScale();
            yield return null;
            Assert.That(pivot.localPosition, Is.EqualTo(recoil));
            Assert.That(Nearest(), Is.LessThan(.001f), "While paused, repeat the first rendered position");
            playback.IsPaused = false;
            playback.ApplyTimeScale();
            duel.Step();
            yield return null;
            Assert.That(model.Motion.ShotNumber, Is.EqualTo(1));
            Assert.That(pivot.localPosition.z, Is.GreaterThan(recoil.z));
            Assert.That(Nearest(), Is.GreaterThan(.01f), "Resume the simulated trajectory on the next Tick");
        }
    }
}
#endif
