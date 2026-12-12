using System.IO;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Editor
{
    internal static class GeneratedUnitAsset
    {
        // Preserve the GUID and local file ID used by prefabs and preview instances.
        public static T Save<T>(T asset, string path) where T : Object
        {
            asset.name = Path.GetFileNameWithoutExtension(path);
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(asset, path);
                return asset;
            }
            EditorUtility.CopySerialized(asset, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(asset);
            return existing;
        }
    }
}
