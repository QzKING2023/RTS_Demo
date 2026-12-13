#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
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
        public IEnumerator MovingAndTurningHalfwayBetweenCommits()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            yield return null;
            var model = duel.Model(duel.Left);
            var start = model.transform.position;
            var facing = model.transform.rotation;
            duel.Step(.5f);
            yield return null;
            var end = duel.Manager.GetComponentData<UnitPose>(duel.Left);
            var heading = Quaternion.Euler(0, math.degrees(end.HeadingRadians), 0);
            Assert.That(Vector3.Distance(start, end.Center), Is.GreaterThan(.01f));
            Assert.That(Quaternion.Angle(facing, heading), Is.GreaterThan(10));
            Assert.That(Vector3.Distance(model.transform.position, (start + (Vector3)end.Center) / 2), Is.LessThan(.0001f));
            Assert.That(Quaternion.Angle(model.transform.rotation, Quaternion.Slerp(facing, heading, .5f)), Is.LessThan(.1f));
        }

        [UnityTest]
        public IEnumerator MixedAppearancesShareEachFrameAndKeepCommittedActionTimes()
        {
            using var duel = new FixedEngagement();
            var world = duel.Spectator.ActiveWorld;
            var manager = duel.Manager;
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var effects = world.GetExistingSystemManaged<ProjectileVisualSystem>();
            var folder = System.Environment.GetEnvironmentVariable("B2_MOTION_CAPTURE_DIR");
            foreach (ushort id in new ushort[] { 111, 214, 311 })
            {
                ushort legacy = (ushort)(id == 111 ? 311 : 111);
                var definitions = UnitAppearance.LoadDefaults().Where(p => p.UnitId == id).ToArray();
                var baseline = new TickDigest[19];
                var actual = new TickDigest[baseline.Length];
                duel.Launch(id, legacy, definitions);
                uint firstShot = 0;
                for (int i = 0; i < baseline.Length; i++)
                {
                    duel.Step();
                    baseline[i] = TickDigest.Capture(manager, duel.Match);
                    if (firstShot == 0 && manager.GetComponentData<WeaponState>(duel.Left).NextFireTick > 0) firstShot = duel.Tick;
                }
                Assert.That(firstShot, Is.InRange(1, 17));

                duel.Launch(id, legacy, definitions);
                var view = id == 214 ? SpectatorView.Tactical : SpectatorView.Near;
                zoom.SetView(view, new Vector2(144, 50));
                yield return null;
                var model = duel.Model(duel.Left);
                var body = manager.GetComponentData<UnitLayerLinks>(duel.Right).ChassisEntity;
                for (int i = 0; i < actual.Length; i++)
                {
                    var from = manager.GetComponentData<UnitPose>(duel.Right);
                    duel.Step(.5f);
                    actual[i] = TickDigest.Capture(manager, duel.Match);
                    yield return null;
                    var to = manager.GetComponentData<UnitPose>(duel.Right);
                    var position = manager.GetComponentData<LocalTransform>(body).Position;
                    Assert.That(math.distance(position, (from.Center + to.Center) / 2 + math.up() * .06f), Is.LessThan(.0001f));
                    Assert.That(model.Motion.ShotTick, Is.EqualTo(duel.Tick >= firstShot ? firstShot : 0));
                    if (duel.Tick > 2 && (duel.Tick + 1 < firstShot || duel.Tick > firstShot + 2)) continue;
                    CheckFrame("half");
                    var time = world.Time;
                    try
                    {
                        // Finish this same interval without advancing simulation.
                        world.SetTime(new Unity.Core.TimeData(time.ElapsedTime + .5 / MatchState.TickRate, 0));
                        world.GetExistingSystem<UnitVisualSystem>().Update(world.Unmanaged);
                        world.GetExistingSystemManaged<UnitAppearanceSystem>().Update();
                        effects.Update();
                        CheckFrame("end");
                    }
                    finally { world.SetTime(time); }
                }
                Assert.That(TickDigest.FirstDifference(baseline, actual), Is.Null);

                void CheckFrame(string phase)
                {
                    Assert.That(SpectatorMotion.TryGetPose(manager, duel.Left, out var displayed, out _));
                    Assert.That((Vector3)displayed.Center, Is.EqualTo(model.transform.position));
                    if (duel.Tick == firstShot)
                    {
                        Assert.That(SpectatorMotion.TryGetPose(manager, duel.Right, out var other, out _));
                        Assert.That(Vector3.Distance(other.Center, effects.BodyMatrix(4, 0).MultiplyPoint3x4(Vector3.zero)),
                            Is.LessThan(.001f), $"Legacy {legacy} at {duel.Tick} {phase}");
                    }
                    if (duel.Tick >= firstShot && id != 214)
                    {
                        using var rounds = manager.GetBuffer<Projectile>(duel.Match).ToNativeArray(Allocator.Temp);
                        var round = rounds.Single(p => p.SourceSeat == 0);
                        var expected = duel.Tick == firstShot ? model.EffectOrigin.position :
                            (Vector3)Ballistics.Position(round.Origin, round.Velocity, round.Gravity, (duel.Tick - firstShot) / 30f);
                        Assert.That(Vector3.Distance(expected, effects.BodyMatrix(0, 0).MultiplyPoint3x4(Vector3.zero)),
                            Is.LessThan(.001f), $"{id} at {duel.Tick} {phase}");
                    }
                    if (string.IsNullOrEmpty(folder)) return;
                    Directory.CreateDirectory(folder);
                    var target = RenderTexture.GetTemporary(1280, 720, 24);
                    var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                    try
                    {
                        duel.View.targetTexture = target;
                        duel.CaptureFrame(target, image);
                        var name = $"{id}-vs-{legacy}-{duel.Tick:D2}-{phase}";
                        File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                        Debug.Log($"{name} {view} center={model.transform.position:F5} tip={model.EffectOrigin.position:F5} shot={model.Motion.ShotTick}");
                    }
                    finally
                    {
                        duel.View.targetTexture = null;
                        Object.DestroyImmediate(image);
                        RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator RampShadowAndArticulationShareTheInterpolatedBody()
        {
            using var duel = new FixedEngagement();
            foreach (ushort id in new ushort[] { 111, 214, 311 })
            {
                duel.Launch(id, id);
                var map = duel.Spectator.CurrentConfig.BuildMap();
                int index = System.Array.FindIndex(map.Cells.ToArray(), c => c.Tier == ElevationTier.Plains && c.Ramp != RampDirection.None);
                var cell = new int2(index % map.Size.x, index / map.Size.x);
                duel.Place(duel.Right, cell, cell + MapSymmetryTransform.Offset(map[cell].Ramp));
                yield return null;
                var model = duel.Model(duel.Right);
                var start = model.transform.position;
                duel.Step(.5f);
                yield return null;
                var manager = duel.Manager;
                var end = manager.GetComponentData<UnitPose>(duel.Right);
                Assert.That(SpectatorMotion.TryGetPose(manager, duel.Right, out var pose, out _));
                Assert.That(pose.Elevation, Is.GreaterThan(start.y));
                Assert.That(pose.Elevation, Is.LessThan(end.Elevation));
                Assert.That((Vector3)pose.Center, Is.EqualTo(model.transform.position));
                var shadow = manager.GetComponentData<UnitLayerLinks>(duel.Right).ShadowEntity;
                var transform = manager.GetComponentData<LocalTransform>(shadow);
                Vector3 normal = model.transform.TransformDirection(model.Motion.GroundNormal);
                Assert.That(Vector3.Angle(normal, transform.Up()), Is.LessThan(.1f), "Receiver slope");
                using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
                Assert.That(MapQuery.TryGetSurfaceHeight(ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value,
                    transform.Position.xz, out float surface));
                Assert.That(transform.Position.y, Is.EqualTo(surface + .025f).Within(.001f));
                Assert.That(model.Motion.Time, Is.EqualTo(1f / 60).Within(.0001f));
                Assert.That(model.Motion.Speed, Is.EqualTo(.5f).Within(.001f));
                manager.SetComponentData(duel.Right, default(LandOrder));
                duel.Step(.5f);
                yield return null;
                Assert.That((Vector3)end.Center, Is.EqualTo(model.transform.position), $"Stopping {id}");
                Assert.That(model.Motion.Speed, Is.EqualTo(.5f).Within(.001f));
                duel.Step(.5f);
                yield return null;
                Assert.That(model.Motion.Speed, Is.Zero);
                Assert.That((Vector3)end.Center, Is.EqualTo(model.transform.position));
            }
        }

        [UnityTest]
        public IEnumerator PausedObserverKeepsOnlyContinuouslyAuthorizedMotionAndShots()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            var manager = duel.Manager;
            var observer = duel.Spectator.PlaybackState;
            var shots = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            while (duel.Tick < 40 && manager.GetComponentData<WeaponState>(duel.Left).NextFireTick == 0)
                duel.Step(.5f);
            yield return null;
            Assert.That(shots.TracerCount, Is.EqualTo(2));
            // Bravo loses sight of Alpha between draws while the spectator remains omniscient.
            manager.SetComponentData(duel.Left, default(TeamIntel));
            observer.ApplyObserverIntel(manager);
            duel.Step(.5f);
            yield return null;
            var own = duel.Model(duel.Right);
            var center = own.transform.position;
            var recoil = own.Motion.Fire;
            Assert.That(recoil, Is.Positive);
            Assert.That(center, Is.Not.EqualTo((Vector3)manager.GetComponentData<UnitPose>(duel.Right).Center));
            // Both Atlas tracers share one batch. The right-hand shot moves left.
            var tracer = new[] { shots.BodyMatrix(4, 0), shots.BodyMatrix(4, 1) }.Single(m => m.m02 < 0);
            observer.ObserverTeamIndex = 1;
            observer.ApplyObserverIntel(manager);
            yield return null;
            Assert.That(duel.Model(duel.Right).transform.position, Is.EqualTo(center));
            Assert.That(duel.Model(duel.Right).Motion.Fire, Is.EqualTo(recoil));
            Assert.That(shots.TracerCount, Is.EqualTo(1));
            Assert.That(shots.BodyMatrix(4, 0), Is.EqualTo(tracer));
            Assert.That(duel.Model(duel.Left).Motion.Fire, Is.Zero);
            Assert.That(duel.Model(duel.Left).transform.position,
                Is.EqualTo((Vector3)manager.GetComponentData<UnitPose>(duel.Left).Center));
        }

        [UnityTest]
        public IEnumerator AHiddenTickBreaksContinuityEvenBetweenTwoFullMapDraws()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            var manager = duel.Manager;
            var unit = duel.Right;
            var observer = duel.Spectator.PlaybackState;
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            while (duel.Tick < 15) duel.Step();
            yield return null;
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out _, out var before));
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(manager);
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out _, out var stillKnown));
            Assert.That(stillKnown, Is.EqualTo(before));

            var map = duel.Spectator.CurrentConfig.BuildMap();
            int index = System.Array.FindIndex(map.Cells.ToArray(), c => c.Tier == ElevationTier.Plains && c.Ramp != RampDirection.None);
            var remote = new int2(index % map.Size.x, index / map.Size.x);
            duel.Place(unit, remote, remote + MapSymmetryTransform.Offset(map[remote].Ramp));
            duel.Step();
            Assert.That(manager.GetComponentData<TeamIntel>(unit).Team0.Mask & IntelMask.Optical, Is.EqualTo(IntelMask.None));
            duel.Place(unit, new int2(37, 12), new int2(34, 12));
            duel.Step(.25f);
            yield return null;
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out var pose, out var after));
            Assert.That(after, Is.Not.EqualTo(before));
            Assert.That(pose.Center, Is.EqualTo(manager.GetComponentData<UnitPose>(unit).Center));
            zoom.SetView(SpectatorView.Near);
            yield return null;
            Assert.That(duel.Model(unit).Motion.Speed, Is.Zero);
            Assert.That(duel.Model(unit).Motion.ShotNumber, Is.Zero);

            observer.ObserverTeamIndex = -1;
            observer.ApplyObserverIntel(manager);
            manager.SetComponentData(unit, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Radar } });
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(manager);
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out _, out _), Is.False);
            observer.ObserverTeamIndex = -1;
            observer.ApplyObserverIntel(manager);
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out _, out var renewed));
            Assert.That(renewed, Is.Not.EqualTo(after));
            duel.Launch(111, 111);
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out _, out _), Is.False);
        }

        [UnityTest]
        public IEnumerator AssassinationClearsTheDefeatedModelsWithoutAnotherTick()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            duel.View.GetComponent<StrategicZoomController>().SetView(SpectatorView.Near);
            yield return null;
            var defeated = duel.Model(duel.Right);
            Assert.That(defeated, Is.Not.Null);
            using var input = new SpectatorInput();
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.Tactical, duel.Manager.GetComponentData<UnitPose>(duel.Right).Position);
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(defeated.transform.position);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Right));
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
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
            Assert.That(SpectatorMotion.TryGetPose(manager, duel.Right, out _, out _), Is.False);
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
