using RtsDemo.Core;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Editor
{
    public static partial class LinebackerGenerator
    {
        internal static Texture2D ImportOcclusion(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = true;
            importer.textureType = TextureImporterType.SingleChannel;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material Finish()
        {
            var occlusion = ImportOcclusion(Folder + "/LinebackerAO.png");
            // FBX UV1.x selects one of sixteen swatches. Slots 7 and 10 take the live seat.
            Color ink = Palette.GetColor(PaletteToken.UnitInkOutline);
            Color dark = Palette.GetColor(PaletteToken.AtlasHullBase);
            Color steel = Palette.GetColor(PaletteToken.WreckageNeutral);
            Color rim = Palette.GetColor(PaletteToken.CoastRim);
            Color ice = Palette.GetColor(PaletteToken.TurretHighlight);
            Color amber = Color.Lerp(Palette.GetColor(PaletteToken.AlertDanger),
                Palette.GetColor(PaletteToken.EnergyAccent), .71f);
            var swatches = new Texture2D(16, 1, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            swatches.SetPixels(new Color[]
            {
                ink, dark, Color.Lerp(dark, steel, .47f), steel, rim, Color.Lerp(rim, ice, .54f), ice, ice,
                amber, Palette.GetColor(PaletteToken.CoastFoam), ice, amber, Color.Lerp(dark, steel, .24f),
                Color.Lerp(steel, rim, .6f), ink, ink
            });
            swatches.Apply();
            var mat = new Material(Shader.Find("RtsDemo/Linebacker"));
            mat.SetTexture("_Paints", GeneratedUnitAsset.Save(swatches, Folder + "/Paints.asset"));
            mat.SetTexture("_Occlusion", occlusion);
            mat.SetVector("_CoastSun", ((Color)Palette.GetColor(PaletteToken.CoastSun)).linear);
            mat.SetVector("_CoastHaze", ((Color)Palette.GetColor(PaletteToken.CoastHaze)).linear);
            mat.SetVector("_Edge", ice.linear);
            mat.SetVector("_Ink", ink.linear);
            mat.SetVector("_Wreck", steel.linear);
            return GeneratedUnitAsset.Save(mat, Folder + "/Atlas.mat");
        }
    }
}
