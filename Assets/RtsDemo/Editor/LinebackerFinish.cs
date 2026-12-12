using System.IO;
using RtsDemo.Core;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Editor
{
    public static partial class LinebackerGenerator
    {
        private enum Mark
        {
            Plain, Shoulder, Intake, Skirt, SideStripe, Roof, Headlight,
            End, Rail, Glacis, Tail, Brow, Vent, Cap, Clasp
        }

        // UVs address a four-by-four sheet. Leave margins for mip filtering.
        private static Vector3 Stencil(Mark mark, float x, float y, float bevel)
        {
            int tile = (int)mark;
            return new Vector3((tile % 4 + .125f + .75f * x) * .25f,
                (tile / 4 + .125f + .75f * y) * .25f, bevel);
        }

        private static Material Finish()
        {
            const string path = Folder + "/Stencils.png";
            var texture = new Texture2D(512, 512, TextureFormat.RGBA32, false, true);
            texture.SetPixels32(new Color32[texture.width * texture.height]);
            // RGBA are independent masks for seat, recess, bare metal and service paint.
            Color32 seat = new(255, 0, 0, 0);
            Color32 ink = new(0, 255, 0, 0);
            Color32 ribs = new(0, 226, 29, 0);
            Color32 silver = new(0, 0, 235, 0);
            Color32 service = new(0, 0, 0, 255);

            void Rect(Mark tile, Color32 mask, int x, int y, int width, int height)
            {
                int ox = (int)tile % 4 * 128 + 16 + x;
                int oy = (int)tile / 4 * 128 + 16 + y;
                for (int j = 0; j < height; ++j)
                for (int i = 0; i < width; ++i)
                    texture.SetPixel(ox + i, oy + j, mask);
            }

            Rect(Mark.Shoulder, seat, -16, 30, 128, 12);
            Rect(Mark.Shoulder, seat, -16, 49, 128, 12);
            Rect(Mark.Shoulder, ink, -16, 16, 128, 2);
            Rect(Mark.Shoulder, ink, -16, 77, 128, 2);
            for (int n = 0; n < 3; n++) Rect(Mark.Shoulder, ink, 29, 67 + 3 * n, 38, 2);

            Rect(Mark.Intake, ink, 6, 4, 84, 88);
            Rect(Mark.Intake, seat, 12, 10, 4, 76);
            for (int n = 0; n < 7; n++) Rect(Mark.Intake, ribs, 26, 13 + 11 * n, 54, 6);

            Rect(Mark.Skirt, ink, 16, 20, 66, 61);
            Rect(Mark.Skirt, service, 16, 20, 6, 61);
            for (int n = 0; n < 6; n++) Rect(Mark.Skirt, ribs, 32 + 8 * n, 36, 4, 28);
            Rect(Mark.SideStripe, ink, 6, 16, 84, 50);
            Rect(Mark.SideStripe, seat, 11, 30, 74, 16);
            Rect(Mark.SideStripe, service, 35, 89, 26, 6);

            Rect(Mark.Roof, ink, 10, 34, 76, 49);
            Rect(Mark.Roof, seat, 12, 35, 72, 4);
            for (int n = 0; n < 6; n++) Rect(Mark.Roof, ribs, 15, 43 + 6 * n, 66, 3);
            // Stencilled fleet number 04, read from the right side.
            Rect(Mark.Roof, ink, 14, 7, 21, 10);
            Rect(Mark.Roof, default, 18, 10, 13, 4);
            Rect(Mark.Roof, ink, 22, 20, 13, 3);
            Rect(Mark.Roof, ink, 22, 20, 4, 11);
            Rect(Mark.Roof, ink, 14, 26, 21, 3);

            Rect(Mark.Headlight, ink, 5, 17, 86, 54);
            Rect(Mark.Headlight, silver, 16, 26, 64, 17);
            Rect(Mark.End, ink, 12, 9, 72, 78);
            Rect(Mark.End, seat, 28, 37, 40, 22);
            Rect(Mark.Rail, seat, -16, 11, 128, 10);
            Rect(Mark.Rail, ink, -16, 23, 128, 3);
            Rect(Mark.Glacis, ink, 26, 0, 44, 96);
            Rect(Mark.Glacis, ribs, 31, 8, 34, 52);
            Rect(Mark.Glacis, ribs, 31, 69, 34, 27);
            for (int n = 0; n < 4; n++) Rect(Mark.Tail, ink, 13, 16 + n * 19, 70, 9);
            Rect(Mark.Brow, ink, 6, 12, 84, 67);
            Rect(Mark.Brow, seat, 13, 43, 70, 12);
            Rect(Mark.Vent, ink, 5, 14, 86, 68);
            for (int n = 0; n < 7; n++) Rect(Mark.Vent, ribs, 15 + n * 10, 23, 4, 50);
            Rect(Mark.Clasp, ink, 8, 28, 80, 48);
            Rect(Mark.Clasp, service, 45, 28, 6, 48);
            Rect(Mark.Cap, ink, 10, 16, 76, 54);
            Rect(Mark.Cap, service, 18, 76, 60, 6);

            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            var mat = new Material(Shader.Find("RtsDemo/Linebacker")) { name = "Atlas" };
            mat.SetTexture("_Markings", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            mat.SetVector("_CoastSun", Tint(PaletteToken.CoastSun).linear);
            mat.SetVector("_CoastHaze", Tint(PaletteToken.CoastHaze).linear);
            mat.SetVector("_Edge", Tint(PaletteToken.TurretHighlight).linear);
            mat.SetVector("_Amber", Color.Lerp(Tint(PaletteToken.AlertDanger), Tint(PaletteToken.EnergyAccent), .71f).linear);
            return GeneratedUnitAsset.Save(mat, Folder + "/Atlas.mat");
        }

        private static Color Tint(PaletteToken token) => Palette.GetColor(token);
    }
}
