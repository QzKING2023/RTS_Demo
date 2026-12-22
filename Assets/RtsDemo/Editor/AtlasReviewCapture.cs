using System;
using System.IO;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Presentation.AtlasBuildingStudy;

namespace RtsDemo.Editor
{
    public static class AtlasReviewCapture
    {
        public static void Capture()
        {
            var folder = Environment.GetEnvironmentVariable("ATLAS_REVIEW_OUTPUT");
            if (!Application.isBatchMode || string.IsNullOrEmpty(folder) ||
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RTS_SPEC_RUN")))
                throw new InvalidOperationException("Use the managed art capture.");

            using var preview = new UnitArtPreview();
            var target = RenderTexture.GetTemporary(1600, 1000, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            int failures = 0;
            try
            {
                foreach (string key in File.ReadLines(Path.Combine(folder, "shots.txt")))
                {
                    try
                    {
                        var parts = key.Split('-');
                        ushort id = ushort.Parse(parts[0]);
                        void Draw()
                        {
                            if (id == 0) preview.RenderSite(target, 0, 1, false, includeColossus: parts[1] == "1");
                            else if (id is 107 or 108 or 109 or >= 145 and <= 167 or >= 170 and <= 175)
                            {
                                var module = parts.Length > 2 ? Enum.Parse<FactoryModuleKind>(parts[2]) : FactoryModuleKind.Land;
                                var form = parts.Length > 3 ? Enum.Parse<CoreForm>(parts[3]) : CoreForm.Base;
                                var site = AtlasDefenseAppearance.IsMarine(id) || module == FactoryModuleKind.Naval
                                    ? Site.Water : Site.Ground;
                                preview.RenderStudy(id, target, 0, 1, false, int.Parse(parts[1]), module,
                                    form, site, UnitDetail.Lod0);
                            }
                            else preview.Render(id, target, 0, 1, false);
                        }
                        Shot("near", 145, 28, 4.6f);
                        Shot("high", 180, 55, 6.2f);
                        Shot("wide", 215, 65, 11);

                        void Shot(string view, float yaw, float pitch, float distance)
                        {
                            preview.Azimuth = yaw;
                            preview.Elevation = pitch;
                            preview.Distance = distance;
                            Draw();
                            RenderTexture.active = target;
                            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                            RenderTexture.active = previous;
                            File.WriteAllBytes(Path.Combine(folder, key + "-" + view + ".png"), pixels.EncodeToPNG());
                        }
                    }
                    catch (Exception error)
                    {
                        RenderTexture.active = previous;
                        Debug.LogError(key + " " + error);
                        failures++;
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
            if (failures > 0) throw new InvalidOperationException($"Failed shots: {failures}");
        }
    }
}
