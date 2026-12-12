using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class PaletteConsistencyTests
    {
        private const string Authored =
            "TerrainSeabed=12293D TerrainShallows=1D415E TerrainPlains=2F363D TerrainPlateau=434C55 " +
            "TerrainCliffRim=7C8B99 TerrainCliffShadow=12161A TerrainRamp=55606B TerrainGridLine=FFFFFF0D " +
            "MassDeposit=00E676 EnergyAccent=FFC400 EnergyShield=00E5FF WreckageNeutral=636E78 " +
            "AlertDanger=FF2A55 DormantGrey=475569 UnitInkOutline=0B0E12 TurretHighlight=F1F5F9 " +
            "SeatA1=00E5FF SeatB1=FF6D00 SeatA2=00E676 SeatB2=FF2A55 SeatA3=448AFF SeatB3=FFC400 " +
            "SeatA4=1DE9B6 SeatB4=FF4081 UiSurfacePrimary=131920ED UiSurfaceInset=0F141A " +
            "UiSurfaceHeader=141B24 UiBorderHard=0B0E12 UiBorderSubtle=263240 UiTextPrimary=F8FAFC " +
            "UiTextSecondary=CBD5E1 UiTextMuted=94A3B8 RampStripe=FFFFFF47 UiHardShadow=0000006B " +
            "EnergyShieldRim=00E5FFAD EnergyShieldFill=00E5FF1C AtlasHullBase=232C36 LatticeCoreBase=162330 " +
            "AmalgamNucleus=FFFFFF TacticalIconBorder=090D14 SubmergedHydroRing=7DD3FC SonarContactPulse=38BDF8 KineticTracer=FDE047 " +
            "CoastGrass=749F61 CoastHighland=88B588 CoastShelf=5BACCE CoastChannel=2E6EB2 " +
            "CoastWater=397DC1AE CoastLagoon=68C2DEAE CoastFoam=DBF5E4DC " +
            "CoastSky=69ADD9 CoastHaze=C4E2EE CoastPeak=729AAD CoastSun=FFF0D2 " +
            "CoastField=B9BF83 CoastStone=7B899A CoastRim=ACBBC4 CoastRamp=988E7B " +
            "CoastShade=283D5559 CoastPine=6B9652 CoastFir=30705C";

        [Test]
        public void PaletteAndGeneratedStylesheetMatchArtBible()
        {
            string uss = File.ReadAllText(PaletteUssGenerator.AssetPath);
            var pairs = Authored.Split(' ');
            Assert.That(Enum.GetValues(typeof(PaletteToken)).Length, Is.EqualTo(pairs.Length));
            foreach (string pair in pairs)
            {
                string[] parts = pair.Split('=');
                var token = Enum.Parse<PaletteToken>(parts[0]);
                string hex = parts[1].Length == 6 ? parts[1] + "FF" : parts[1];
                Assert.That(ColorUtility.ToHtmlStringRGBA(Palette.GetColor(token)), Is.EqualTo(hex), parts[0]);
                string cssName = System.Text.RegularExpressions.Regex.Replace(parts[0], "([a-z])([A-Z])", "$1-$2")
                    .ToLowerInvariant();
                Assert.That(uss, Does.Contain($"--palette-{cssName}: #{hex};"));
            }
            Assert.That(AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>(PaletteUssGenerator.AssetPath),
                Is.Not.Null);
            Assert.That(uss.Replace("\r\n", "\n"), Is.EqualTo(PaletteUssGenerator.Generate()));
        }

        [Test]
        public void SpectatorSceneBuildsWithPaletteMaterialsAndNoPhysics()
        {
            Assert.That(EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path),
                Is.EqualTo(new[] { SpectatorSceneSetup.ScenePath }));
            Assert.That(BattlefieldAudit.Validate(), Is.Empty);
        }
    }
}
