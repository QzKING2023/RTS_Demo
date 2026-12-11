using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace RtsDemo.Tests
{
    public class SpectatorHudEditModeTests
    {
        [Test]
        public void HudStylesheetUsesOnlyPaletteCustomProperties()
        {
            const string ussPath = "Assets/RtsDemo/Presentation/UI/SpectatorHud.uss";
            Assert.That(File.Exists(ussPath), Is.True);
            string uss = File.ReadAllText(ussPath);
            Assert.That(uss, Does.Contain("var(--palette-ui-surface-primary)"));
            Assert.That(uss, Does.Contain("var(--palette-seat-a1)"));
            Assert.That(uss, Does.Contain("var(--palette-seat-b1)"));
            Assert.That(Regex.IsMatch(uss, @"#[0-9A-Fa-f]{3,8}\b|\brgba?\s*\("), Is.False,
                "SpectatorHud.uss must not contain raw hex or rgb/rgba color literals.");
        }

        [Test]
        public void SpectatorSceneSetupWiresUiToolkitPanelRendererWithoutUguiCanvas()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(SpectatorSceneSetup.ScenePath);
            bool opened = !scene.isLoaded;
            try
            {
                SpectatorSceneSetup.SetupAll();
                if (!scene.isLoaded)
                    scene = EditorSceneManager.OpenScene(SpectatorSceneSetup.ScenePath, OpenSceneMode.Additive);

                var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(SpectatorSceneSetup.PanelSettingsPath);
                var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(SpectatorSceneSetup.ThemeStyleSheetPath);
                var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SpectatorSceneSetup.HudUxmlPath);
                Assert.That(settings, Is.Not.Null);
                Assert.That(theme, Is.Not.Null);
                Assert.That(uxml, Is.Not.Null);
                Assert.That(settings.themeStyleSheet, Is.SameAs(theme));

                var components = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<UnityEngine.Component>(true))
                    .ToArray();
                var panels = components.OfType<PanelRenderer>().ToArray();
                Assert.That(panels.Length, Is.EqualTo(1));
                Assert.That(panels[0].panelSettings, Is.SameAs(settings));
                Assert.That(panels[0].visualTreeAsset, Is.SameAs(uxml));
                Assert.That(panels[0].GetComponent<SpectatorHudController>(), Is.Not.Null);
                Assert.That(components.Any(c => c != null && c.GetType().Name == "Canvas"), Is.False);
                Assert.That(BattlefieldAudit.Validate(), Is.Empty);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (opened && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void FactionBadgeElementAcceptsAllThreeFactions()
        {
            var badge = new FactionBadgeElement();
            foreach (Faction faction in new[] { Faction.Atlas, Faction.Lattice, Faction.Amalgam })
            {
                badge.Faction = faction;
                badge.Eliminated = false;
                Assert.That(badge.Faction, Is.EqualTo(faction));
                Assert.That(badge.Eliminated, Is.False);
            }
            badge.Eliminated = true;
            Assert.That(badge.Eliminated, Is.True);
        }

        [Test]
        public void HudUxmlDefinesAnalyticsDrawerTabsLedgerFeedAndChartsSeam()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SpectatorSceneSetup.HudUxmlPath);
            Assert.That(uxml, Is.Not.Null);
            var tree = uxml.CloneTree();
            Assert.That(tree.Q<VisualElement>("analytics-drawer-host"), Is.Not.Null);
            Assert.That(tree.Q<Button>("drawer-tab-ledger"), Is.Not.Null);
            Assert.That(tree.Q<Button>("drawer-tab-events"), Is.Not.Null);
            Assert.That(tree.Q<Button>("drawer-tab-charts"), Is.Not.Null);
            Assert.That(tree.Q<VisualElement>("ledger-rows-host"), Is.Not.Null);
            Assert.That(tree.Q<ScrollView>("doctrine-events-scroll"), Is.Not.Null);
            Assert.That(tree.Q<VisualElement>("analytics-charts-slot"), Is.Not.Null);
        }
    }
}
