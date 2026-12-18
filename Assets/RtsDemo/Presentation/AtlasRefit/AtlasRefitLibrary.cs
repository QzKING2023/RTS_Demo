using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    // Each fitting has its own pivot, three meshes and the same sockets at every detail.
    // Used when authoring prefab 108 and when assembling a fresh study instance.
    public sealed class AtlasRefitLibrary : ScriptableObject
    {
        [Serializable]
        public struct Socket
        {
            public string Name;
            public Vector3 Offset;
        }

        [Serializable]
        public class Fitting
        {
            public string Name;
            public Vector3 Origin;
            public Mesh Near, Middle, Far;
            public Socket[] Sockets;
        }

        public Material Finish;
        public Fitting[] Parts;

        public Transform Mount(AtlasStructureAppearance model, string role)
        {
            var part = Array.Find(Parts, p => p.Name == role)
                       ?? throw new ArgumentException("Unknown fitting " + role);
            var support = role == "Float" ? model.transform : model.Upper;
            var t = new GameObject(role).transform;
            t.SetParent(support, false);
            t.localPosition = part.Origin;
            foreach (var socket in part.Sockets)
            {
                var point = new GameObject(socket.Name).transform;
                point.SetParent(t, false);
                point.localPosition = socket.Offset;
            }
            var filter = t.gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = part.Near;
            var renderer = t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Finish;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Add(ref model.MovingParts, t);
            Add(ref model.SeatRegions, renderer);
            Add(ref model.Details, new UnitAppearance.DetailPart
            {
                Filter = filter, Simplified = part.Middle, Silhouette = part.Far
            });
            return t;
        }

        private static void Add<T>(ref T[] items, T item)
        {
            Array.Resize(ref items, items.Length + 1);
            items[^1] = item;
        }
    }
}
