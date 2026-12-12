using System;
using System.IO;
using NUnit.Framework;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.EditMode
{
    public class UnitArtPreviewTests
    {
        [TestCase(0f)]
        [TestCase(1f)]
        public void OptInSampleBoundsEncloseTheMovingShapeDuringOverlappingActions(float turn)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<UnitAppearance>("Assets/RtsDemo/Editor/Samples/Sample111.prefab");
            var sample = Object.Instantiate(prefab);
            try
            {
                sample.Pose(new UnitMotion { Hit = 1, Fire = 1, Turn = turn });
                foreach (var part in sample.GetComponentsInChildren<MeshFilter>())
                foreach (var vertex in part.sharedMesh.vertices)
                {
                    var point = sample.transform.InverseTransformPoint(part.transform.TransformPoint(vertex));
                    Assert.That(sample.VisualBounds.Contains(point), Is.True, $"Moving vertex {point}");
                }
            }
            finally { Object.DestroyImmediate(sample.gameObject); }
        }

        [Test]
        public void AllThreeModelsRepaintForSeatAndPoseOutsidePlayMode()
        {
            using var preview = new UnitArtPreview();
            var target = RenderTexture.GetTemporary(512, 384, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var folder = Environment.GetEnvironmentVariable("RTS_PREVIEW_CAPTURE");
            var sheet = string.IsNullOrEmpty(folder) ? null :
                new Texture2D(target.width * 3, target.height * 2, TextureFormat.RGB24, false);
            try
            {
                int column = 0;
                foreach (ushort id in new ushort[] { 111, 214, 311 })
                {
                    var first = Render(id, 0, 0);
                    var second = Render(id, 0, 4);
                    var common = Render(id, 0, 4, true);
                    var firing = Render(id, 33, 4, true);
                    Assert.That(Different(first, second), Is.GreaterThan(100), $"Seat color of {id}");
                    Assert.That(Different(second, common), Is.GreaterThan(100), $"Common color of {id}");
                    Assert.That(Different(common, firing), Is.GreaterThan(100), $"Firing pose of {id}");
                    Assert.That(Different(firing, Render(id, 33, 0, true)), Is.Zero, $"Seat-independent pose of {id}");
                    sheet?.SetPixels32(column, target.height, target.width, target.height, first);
                    sheet?.SetPixels32(column, 0, target.width, target.height, firing);
                    column += target.width;
                }
                if (sheet != null)
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, "UnitArtPreview.png"), sheet.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(pixels);
                if (sheet != null) Object.DestroyImmediate(sheet);
                RenderTexture.ReleaseTemporary(target);
            }

            Color32[] Render(ushort unit, int tick, byte seat, bool commonColor = false)
            {
                preview.Render(unit, target, tick, seat, commonColor);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return pixels.GetPixels32();
            }

            static int Different(Color32[] a, Color32[] b)
            {
                int count = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    // Count clearly visible changes above minor color quantization differences.
                    if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) +
                        Math.Abs(a[i].b - b[i].b) > 24) count++;
                }
                return count;
            }
        }
    }
}
