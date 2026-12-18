#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public sealed class AtlasVehiclePlayModeTests
    {
        [UnityTest] public IEnumerator ScoutRunsTheObservedRoute() => CheckRoute(113);
        [UnityTest] public IEnumerator EngineerRunsTheObservedRoute() => CheckRoute(106);

        [UnityTest]
        public IEnumerator PresentationLeavesTheTwoRoutesUnchanged()
        {
            using var duel = new FixedEngagement();
            var shown = new List<TickDigest>();
            var control = new List<TickDigest>();
            foreach (var trace in new[] { shown, control })
            {
                duel.RouteAppearances = trace == shown ? null : System.Array.Empty<UnitAppearance>();
                duel.LaunchRoute((113, new int2(34, 12), new int2(37, 12)), 0,
                    (106, new int2(36, 11), new int2(33, 11)), allied: true);
                yield return null;
                yield return null;
                Assert.That(duel.Model(duel.Left) is SurveyorAppearance, Is.EqualTo(trace == shown));
                Assert.That(duel.Model(duel.Right) is EngineerAppearance, Is.EqualTo(trace == shown));
                for (int i = 0; i < 48; i++)
                {
                    duel.Step();
                    yield return null;
                    trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
            }
            Assert.That(TickDigest.FirstDifference(shown, control), Is.Null);
        }

        [UnityTest]
        public IEnumerator BothVehiclesSwapEveryPartAcrossTheZoomRange()
        {
            using var duel = new FixedEngagement();
            duel.LaunchRoute((113, new int2(34, 12), new int2(37, 12)), 0,
                (106, new int2(36, 11), new int2(33, 11)), allied: true);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            try
            {
                duel.View.targetTexture = target;
                var units = new[] { duel.Left, duel.Right };
                var seen = new[] { new HashSet<UnitDetail>(), new HashSet<UnitDetail>() };
                var prefabs = new UnitAppearance[] { Resources.Load<SurveyorAppearance>("UnitAppearances/113"),
                    Resources.Load<EngineerAppearance>("UnitAppearances/106") };
                zoom.SetView(SpectatorView.Near, duel.Manager.GetComponentData<UnitPose>(duel.Left).Position);
                yield return null;
                yield return null;
                foreach (var fraction in new[] { 1f, .84f, .72f, .66f, .6f, .55f, .5f, .45f, .4f, .32f, .15f,
                    .38f, .46f, .52f, .59f, .66f, .76f, 1f })
                {
                    zoom.SetZoom(fraction);
                    yield return null;
                    for (int u = 0; u < units.Length; u++)
                    {
                        var projection = zoom.Projections[units[u]];
                        var model = duel.Model(units[u]);
                        seen[u].Add(projection.Detail);
                        Assert.That(projection.SymbolBounds.width > 0, Is.EqualTo(model == null));
                        if (projection.Detail == UnitDetail.Symbol)
                        {
                            Assert.That(model, Is.Null);
                            continue;
                        }
                        Assert.That(model.Detail, Is.EqualTo(projection.Detail));
                        for (int i = 0; i < model.Details.Length; i++)
                        {
                            var original = prefabs[u].Details[i];
                            var expected = projection.Detail switch
                            {
                                UnitDetail.Lod0 => original.Filter.sharedMesh,
                                UnitDetail.Lod1 => original.Simplified,
                                UnitDetail.Lod2 => original.Silhouette,
                                _ => null
                            };
                            Assert.That(model.Details[i].Filter.sharedMesh, Is.SameAs(expected));
                        }
                    }
                }
                foreach (var levels in seen)
                    CollectionAssert.AreEquivalent(new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2,
                        UnitDetail.Symbol }, levels);
            }
            finally
            {
                duel.View.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static IEnumerator CheckRoute(ushort id)
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.LaunchRoute((id, new int2(34, 12), new int2(37, 12)), 0);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var start = duel.Manager.GetComponentData<UnitPose>(duel.Left);
            zoom.SetView(SpectatorView.Near, start.Position);
            yield return null;
            yield return null;
            var model = (AtlasVehicleAppearance)duel.Model(duel.Left);
            Assert.That(model.UnitId, Is.EqualTo(id));
            Assert.That(model.Detail, Is.Not.EqualTo(UnitDetail.Symbol));
            var point = duel.View.WorldToScreenPoint((Vector3)start.Center + Vector3.down * .12f);
            yield return input.Click(point);
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Left));
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));

            for (int i = 0; i < 10; i++)
            {
                float distance = model.Motion.Travel;
                duel.Step();
                yield return null;
                Assert.That(model.Motion.Travel, Is.GreaterThanOrEqualTo(distance));
                Assert.That(duel.Model(duel.Left), Is.SameAs(model));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
                Assert.That(Vector3.Angle(model.Frame.localRotation * Vector3.up, model.Motion.GroundNormal), Is.LessThan(.1f));
            }
            Assert.That(model.Motion.Travel, Is.GreaterThan(.2f));
            Assert.That(model.Motion.Fire, Is.Zero);
            if (model is SurveyorAppearance rover)
            {
                Assert.That(Quaternion.Angle(rover.Fore.localRotation, Quaternion.identity), Is.GreaterThan(.1f));
                Assert.That(rover.Fore.localRotation, Is.EqualTo(rover.Aft.localRotation));
                Assert.That(Quaternion.Angle(rover.Mast.localRotation, Quaternion.identity), Is.GreaterThan(.1f));
            }
            var paused = model.Motion.Travel;
            yield return null;
            Assert.That(model.Motion.Travel, Is.EqualTo(paused));
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            yield return null;
            Assert.That(duel.Model(duel.Left), Is.Null);
            Assert.That(zoom.Projections[duel.Left].SymbolBounds.width, Is.GreaterThan(0));
            zoom.SetView(SpectatorView.Tactical, duel.Manager.GetComponentData<UnitPose>(duel.Left).Position);
            yield return null;
            yield return null;
            var restored = duel.Model(duel.Left);
            Assert.That(restored.UnitId, Is.EqualTo(id));
            Assert.That(restored.Motion.Travel, Is.EqualTo(paused));
            Assert.That(restored.Motion.Fire, Is.Zero);
        }
    }
}
#endif
