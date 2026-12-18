#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.PlayMode
{
    public class LinebackerPlayModeTests
    {
        [Test]
        public void ImportedLevelsKeepGroundContactAndSupportPicking()
        {
            var model = Resources.Load<LinebackerAppearance>("UnitAppearances/111");
            Assert.That(model.UnitId, Is.EqualTo(111));
            Assert.That(model.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(model.Details.Length, Is.EqualTo(4));
            foreach (var part in model.Details)
            foreach (var mesh in new[] { part.Filter.sharedMesh, part.Simplified, part.Silhouette })
            {
                Assert.That(mesh.isReadable, Is.True, mesh.name);
                Assert.That(mesh.subMeshCount, Is.EqualTo(1), mesh.name);
                Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount), mesh.name);
                if (part.Filter.transform == model.Tracks)
                    Assert.That(mesh.bounds.min.y, Is.EqualTo(-1).Within(.001f), mesh.name);
                if (part.Filter.transform == model.Slide)
                    Assert.That(mesh.bounds.max.z, Is.EqualTo(model.EffectOrigin.localPosition.z).Within(.005f), mesh.name);
            }
        }

        [UnityTest]
        public IEnumerator RecoilUsesOneRepresentationAtEachDistance()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            yield return null;
            while (duel.Tick < 15) duel.Step();
            yield return null;
            var tip = duel.Model(duel.Right).EffectOrigin.position;
            foreach (float value in new[] { .58f, .53f, .5f, .46f, .15f, 1f })
            {
                zoom.SetZoom(value);
                yield return null;
                var item = zoom.Projections[duel.Right];
                var model = duel.Model(duel.Right);
                Assert.That(item.SymbolBounds.width > 0, Is.EqualTo(model == null), $"zoom {value} px {item.ModelPixels}");
                if (model == null) continue;
                Assert.That(model.Motion.Fire, Is.EqualTo(1));
                Assert.That(model.EffectOrigin.position, Is.EqualTo(tip));
            }
        }

        [UnityTest]
        public IEnumerator LowAngleAndReversalsKeepIndependentDetail()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var camera = duel.View;
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var folder = Environment.GetEnvironmentVariable("B3_LOD_DIR");
            var pixels = string.IsNullOrEmpty(folder) ? null : new Texture2D(1280, 720, TextureFormat.RGB24, false);
            int frame = 0;
            void Save(string view)
            {
                if (pixels == null) return;
                Directory.CreateDirectory(folder);
                var label = $"{frame++:D3}-{view}";
                duel.CaptureFrame(target, pixels);
                File.WriteAllBytes(Path.Combine(folder, label + ".png"), pixels.EncodeToPNG());
                foreach (var unit in new[] { duel.Left, duel.Right })
                {
                    if (!zoom.Projections.TryGetValue(unit, out var item)) continue;
                    File.AppendAllText(Path.Combine(folder, "frames.csv"), FormattableString.Invariant(
                        $"{label},{duel.Tick},{zoom.ZoomPercent:F3},{item.SimId},{item.ModelPixels:F2},{item.Detail},{item.Anchor.x:F1},{item.Anchor.y:F1}\n"));
                }
            }

            try
            {
                camera.targetTexture = target;
                zoom.SetView(SpectatorView.Near);
                yield return null;
                var left = duel.Model(duel.Left);
                var right = duel.Model(duel.Right);
                var midpoint = (left.transform.position + right.transform.position) / 2;
                camera.transform.rotation = Quaternion.Euler(8, 72, 0);
                camera.transform.position = midpoint - camera.transform.forward * 19;
                yield return null;
                Save("pair");
                Assert.That(left.Detail, Is.EqualTo(UnitDetail.Lod0));
                Assert.That(right.Detail, Is.EqualTo(UnitDetail.Lod1));
                Assert.That(camera.pixelRect.Contains(zoom.Projections[duel.Left].Anchor), Is.True);
                Assert.That(camera.pixelRect.Contains(zoom.Projections[duel.Right].Anchor), Is.True);

                var trace = new System.Collections.Generic.List<TickDigest>();
                void Advance()
                {
                    duel.Step();
                    trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                zoom.SetView(SpectatorView.Near);
                while (duel.Tick < 15)
                {
                    Advance();
                    yield return null;
                    if (duel.Tick > 3) continue;
                    var turn = right.Motion;
                    Save("turn");
                    zoom.SetZoom(.54f);
                    yield return null;
                    Assert.That(right.Motion, Is.EqualTo(turn));
                    Save("turn");
                    zoom.SetView(SpectatorView.Near);
                }
                var motion = right.Motion;
                foreach (float pitch in new[] { 16f, 84f })
                {
                    camera.transform.rotation = Quaternion.Euler(pitch, 0, 0);
                    foreach (float distance in new[] { 10f, 24f, 49f })
                    {
                        camera.transform.position = right.transform.position - camera.transform.forward * distance;
                        yield return null;
                        Save(pitch == 16 ? "side" : "plan");
                        Assert.That(right.Motion, Is.EqualTo(motion));
                    }
                }
                var overlap = new System.Collections.Generic.List<UnitDetail>();
                var levels = new System.Collections.Generic.HashSet<UnitDetail>();
                foreach (float value in new[] { 1f, .87f, .78f, .72f, .66f, .62f, .59f, .56f, .53f, .50f,
                    .47f, .44f, .41f, .38f, .35f, .32f, .15f, .43f, .50f, .56f, .50f, .50f, .58f, .65f, 1f })
                {
                    zoom.SetZoom(value);
                    yield return null;
                    Save("zoom");
                    var item = zoom.Projections[duel.Right];
                    levels.Add(item.Detail);
                    // Cross the 106 px re-entry threshold before revisiting the overlap band.
                    if (value == .56f) Assert.That(item.ModelPixels, Is.GreaterThanOrEqualTo(106f));
                    if (value == .50f)
                    {
                        Assert.That(item.ModelPixels, Is.GreaterThanOrEqualTo(90f).And.LessThan(106f));
                        overlap.Add(item.Detail);
                    }
                    var current = duel.Model(duel.Right);
                    if (item.Detail == UnitDetail.Symbol) Assert.That(current, Is.Null);
                    else
                    {
                        Assert.That(current.Detail, Is.EqualTo(item.Detail));
                        Assert.That(current.Motion, Is.EqualTo(motion));
                    }
                }
                Assert.That(levels.Count, Is.EqualTo(4));
                Assert.That(overlap, Is.EqualTo(new[]
                    { UnitDetail.Lod1, UnitDetail.Lod2, UnitDetail.Lod1, UnitDetail.Lod1 }));
                right = duel.Model(duel.Right);
                bool hit = false, death = false;
                while (duel.Tick < 80 && right != null)
                {
                    Advance();
                    yield return null;
                    if (right == null) break;
                    var action = right.Motion;
                    if (action.Hit > 0 && !hit || action.Death > 0 && !death)
                    {
                        hit |= action.Hit > 0;
                        death |= action.Death > 0;
                        foreach (float value in new[] { 1f, .62f, .54f, 1f })
                        {
                            zoom.SetZoom(value);
                            yield return null;
                            Save(action.Death > 0 ? "death" : "hit");
                            Assert.That(right.Motion, Is.EqualTo(action));
                        }
                    }
                }
                Assert.That(hit && death, Is.True);
                duel.Launch(111, 111, Array.Empty<UnitAppearance>());
                var control = new System.Collections.Generic.List<TickDigest>();
                foreach (var _ in trace)
                {
                    duel.Step();
                    control.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                Assert.That(TickDigest.FirstDifference(trace, control), Is.Null);
            }
            finally
            {
                camera.targetTexture = null;
                if (pixels != null) Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator WheelRoundTripKeepsTheFollowedLinebacker()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            yield return input.Click(zoom.Projections[duel.Right].DisplayCenter);
            yield return input.Click(zoom.Projections[duel.Right].DisplayCenter);
            yield return input.WheelRoundTrip(duel.View.pixelRect.center, zoom, duel.Right);
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
        }

        [UnityTest]
        public IEnumerator Engagement() => FixedEngagement.Check(111);

        [UnityTest]
        public IEnumerator PausedRoundTripThroughFullMapRestoresRecoilAndTheCentralMarker()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.SetView(SpectatorView.Near);
            yield return null;
            while (duel.Tick < 15) duel.Step();
            yield return null;
            var model = duel.Model(duel.Right);
            Assert.That(model.Motion.Fire, Is.EqualTo(1));
            var tip = model.EffectOrigin.position;
            AssertCentralMarker(model);
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            Assert.That(duel.Model(duel.Right), Is.Null);
            zoom.SetView(SpectatorView.Near);
            yield return null;
            model = duel.Model(duel.Right);
            Assert.That(model.Motion.Fire, Is.EqualTo(1));
            Assert.That(model.EffectOrigin.position, Is.EqualTo(tip));
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            Assert.That(effects.TracerCount, Is.EqualTo(2));
            float Distance(int n) => Vector3.Distance(tip, effects.BodyMatrix(4, n).MultiplyPoint3x4(Vector3.zero));
            Assert.That(Mathf.Min(Distance(0), Distance(1)), Is.LessThan(.001f));

            while (model.Motion.ShotTick == 15 && duel.Tick < 40)
            {
                duel.Step();
                yield return null;
            }
            Assert.That(model.Motion.ShotNumber, Is.EqualTo(2));
            AssertCentralMarker(model);
        }

        [UnityTest]
        public IEnumerator ConsecutiveShotsKeepTheCentralTipAcrossAChangeOfScale()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            yield return null;
            var model = duel.Model(duel.Right);
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            float firstScale = model.transform.localScale.x;
            for (int shot = 1; shot <= 2; shot++)
            {
                while (model.Motion.ShotNumber < shot && duel.Tick < 40)
                {
                    duel.Step();
                    yield return null;
                    if (duel.Tick == 14)
                    {
                        Capture(duel, duel.Model(duel.Left), "cyan", 206);
                        Capture(duel, model, "side", 26);
                        Capture(duel, model, "plan", 0, 78);
                    }
                }
                Assert.That(model.Motion.ShotTick, Is.EqualTo(duel.Tick));
                Assert.That(effects.FlashCount, Is.EqualTo(2));
                Assert.That(effects.TracerCount, Is.EqualTo(2));
                var tip = model.EffectOrigin.position;
                float Distance(int n) => Vector3.Distance(tip, effects.BodyMatrix(4, n).MultiplyPoint3x4(Vector3.zero));
                Assert.That(Mathf.Min(Distance(0), Distance(1)), Is.LessThan(.001f));
                AssertCentralMarker(model);
                Capture(duel, model, "tip", 10);
                Capture(duel, model, "overhead", 0, 86);
                if (shot == 1)
                {
                    var scale = duel.Manager.GetComponentData<UnitVisualState>(duel.Right);
                    scale.VisualScale = .8f;
                    duel.Manager.SetComponentData(duel.Right, scale);
                }
                else Assert.That(model.transform.localScale.x, Is.LessThan(firstScale));
            }
        }

        private static void AssertCentralMarker(UnitAppearance model)
        {
            var unit = (LinebackerAppearance)model;
            Assert.That(model.EffectOrigin.parent, Is.SameAs(unit.Slide));
            Vector3 local = unit.Turret.InverseTransformPoint(model.EffectOrigin.position);
            Assert.That(local.x, Is.EqualTo(0).Within(.001f));
            Assert.That(unit.Slide.localPosition.z, Is.LessThan(0), "Visible recoil");
            var mesh = unit.Slide.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(model.EffectOrigin.localPosition.z, Is.EqualTo(mesh.bounds.max.z).Within(.005f));
        }

        private static void Capture(FixedEngagement duel, UnitAppearance model, string view, float yaw, float pitch = 23)
        {
            var folder = Environment.GetEnvironmentVariable("B1_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            var camera = duel.View;
            var position = camera.transform.position;
            var rotation = camera.transform.rotation;
            var size = camera.orthographicSize;
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
                camera.transform.position = model.transform.position - camera.transform.forward * 9;
                camera.orthographicSize = 1.24f;
                duel.CaptureFrame(target, pixels);
                File.WriteAllBytes(Path.Combine(folder, $"111-{view}-{duel.Tick}.png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                camera.orthographicSize = size;
                camera.transform.SetPositionAndRotation(position, rotation);
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
#endif
