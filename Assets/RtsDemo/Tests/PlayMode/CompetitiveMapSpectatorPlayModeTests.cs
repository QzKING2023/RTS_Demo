#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.PlayMode
{
    public class CompetitiveMapSpectatorPlayModeTests
    {
        private static readonly (int SeatsPerTeam, MapPreset Preset, string ButtonName, string MetaLabel)[] Cases =
        {
            (1, MapPreset.CanisFjord, "map-canisfjord-btn", "1v1 · Canis Fjord"),
            (2, MapPreset.IsisCaldera, "map-isiscaldera-btn", "2v2 · Isis Caldera"),
            (3, MapPreset.CrossfireCanal, "map-crossfirecanal-btn", "3v3 · Crossfire Canal"),
            (4, MapPreset.SetonsIsthmus, "map-setonsisthmus-btn", "4v4 · Seton's Isthmus")
        };

        [UnityTest]
        public IEnumerator CompetitiveMapsLaunchAutoSelectZoomAndAdvanceInSpectator(
            [ValueSource(nameof(Cases))] (int SeatsPerTeam, MapPreset Preset, string ButtonName, string MetaLabel) testCase)
        {
            var (seatsPerTeam, expectedPreset, expectedButtonName, expectedMetaLabel) = testCase;
            using var game = new FixedEngagement();
            const string ui = "Assets/RtsDemo/Presentation/UI/";
            var panel = new GameObject("Competitive match HUD");
            var settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>(ui + "SpectatorPanelSettings.asset"));
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                panel.SetActive(false);
                var renderer = panel.AddComponent<PanelRenderer>();
                renderer.panelSettings = settings;
                renderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ui + "SpectatorHud.uxml");
                var hud = panel.AddComponent<SpectatorHudController>();
                panel.SetActive(true);
                hud.SetBootstrap(game.Spectator);
                yield return null;

                hud.OpenMatchmaker();
                hud.SetDraftSeatsPerTeam(seatsPerTeam);
                yield return null;
                Assert.That(hud.Root.Q<Button>(expectedButtonName).ClassListContains("hud-btn--active"), Is.True);
                AssertFitsWithinHud(hud.Root, "matchmaker-modal");
                AssertFitsWithinHud(hud.Root, "modal-launch-btn");

                Assert.That(hud.LaunchDraftMatch(), Is.True);
                yield return null;
                Assert.That(hud.Root.Q<Label>("meta-map-label").text, Is.EqualTo(expectedMetaLabel));
                Assert.That(game.Spectator.CurrentConfig.MapPreset, Is.EqualTo(expectedPreset));

                var manager = game.Manager;
                Vector2 openingSpawnXZ;
                using (var opening = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose)))
                using (var units = opening.ToEntityArray(Allocator.Temp))
                {
                    var seatZeroOpening = units.First(unit => manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex == 0);
                    openingSpawnXZ = manager.GetComponentData<UnitPose>(seatZeroOpening).Position;
                }

                const int ticks = 900;
                for (int i = 0; i < ticks; i++)
                    game.Step();
                yield return null;
                Assert.That(game.Tick, Is.EqualTo(ticks));
                Assert.That(manager.GetComponentData<MatchState>(game.Match).WinningTeam, Is.EqualTo(-1));

                Vector2 focusUnitXZ = openingSpawnXZ;
                using (var live = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose)))
                {
                    Assert.That(live.CalculateEntityCount(), Is.GreaterThan(seatsPerTeam * 2));
                    using var liveUnits = live.ToEntityArray(Allocator.Temp);
                    var seatZeroUnits = liveUnits
                        .Where(unit => manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex == 0)
                        .ToArray();
                    if (seatZeroUnits.Length > 0)
                    {
                        focusUnitXZ = manager.GetComponentData<UnitPose>(seatZeroUnits[0]).Position;
                    }
                }

                var captureDir = Environment.GetEnvironmentVariable("COMPETITIVE_MAP_CAPTURE_DIR");
                if (!string.IsNullOrEmpty(captureDir))
                {
                    Directory.CreateDirectory(captureDir);
                    target = RenderTexture.GetTemporary(1600, 1000, 24);
                    pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                    game.View.targetTexture = target;
                }

                var zoom = game.View.GetComponent<StrategicZoomController>();
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                VerifyViewAndCapture(SpectatorView.FullMap);

                zoom.SetView(SpectatorView.Tactical, openingSpawnXZ);
                yield return null;
                VerifyViewAndCapture(SpectatorView.Tactical);

                zoom.SetView(SpectatorView.Near, focusUnitXZ);
                yield return null;
                VerifyViewAndCapture(SpectatorView.Near);

                void VerifyViewAndCapture(SpectatorView view)
                {
                    Assert.That(zoom.CurrentView, Is.EqualTo(view));
                    if (target == null) return;
                    game.CaptureFrame(target, pixels);
                    var fileName = $"{seatsPerTeam}v{seatsPerTeam}_{expectedPreset}_{view}.png";
                    File.WriteAllBytes(Path.Combine(captureDir, fileName), pixels.EncodeToPNG());
                }
            }
            finally
            {
                if (target != null)
                {
                    game.View.targetTexture = null;
                    RenderTexture.ReleaseTemporary(target);
                }
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(settings);
            }
        }

        private static void AssertFitsWithinHud(VisualElement root, string elementName)
        {
            var bounds = root.Q<VisualElement>(elementName).worldBound;
            var viewport = root.worldBound;
            Assert.That(bounds.width, Is.GreaterThan(0), elementName);
            Assert.That(bounds.height, Is.GreaterThan(0), elementName);
            Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(viewport.xMin), elementName);
            Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(viewport.yMin), elementName);
            Assert.That(bounds.xMax, Is.LessThanOrEqualTo(viewport.xMax), elementName);
            Assert.That(bounds.yMax, Is.LessThanOrEqualTo(viewport.yMax), elementName);
        }
    }
}
#endif
