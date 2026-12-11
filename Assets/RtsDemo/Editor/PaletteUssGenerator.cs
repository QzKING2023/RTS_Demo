using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using RtsDemo.Core;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Editor
{
    public static class PaletteUssGenerator
    {
        public const string AssetPath = "Assets/RtsDemo/Presentation/Palette.uss";

        public static string Generate()
        {
            var output = new StringBuilder("/* Generated from Palette.cs. */\n:root {\n");
            foreach (PaletteToken token in Enum.GetValues(typeof(PaletteToken)))
            {
                string name = Regex.Replace(token.ToString(), "([a-z])([A-Z])", "$1-$2").ToLowerInvariant();
                output.Append("    --palette-").Append(name).Append(": #")
                    .Append(ColorUtility.ToHtmlStringRGBA(Palette.GetColor(token))).Append(";\n");
            }
            return output.Append("}\n").ToString();
        }

        public static void WriteAsset()
        {
            string contents = Generate();
            if (!File.Exists(AssetPath) || File.ReadAllText(AssetPath) != contents)
                File.WriteAllText(AssetPath, contents);
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
