using System;
using System.Collections.Generic;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // The prefab owns all meshes, materials and pivots. Author +Z forward, with the
    // committed body center at the origin and one local unit per chassis radius.
    [DisallowMultipleComponent]
    public class UnitAppearance : MonoBehaviour
    {
        public ushort UnitId;
        public Bounds VisualBounds;
        public Renderer[] SeatRegions = Array.Empty<Renderer>();
        public Transform EffectOrigin;
        public Transform[] MovingParts = Array.Empty<Transform>();
        public float MotionAmplitude;

        public static IEnumerable<UnitAppearance> LoadDefaults()
        {
            foreach (var prefab in Resources.LoadAll<GameObject>("UnitAppearances"))
                if (prefab.TryGetComponent<UnitAppearance>(out var appearance))
                    yield return appearance;
        }

        private static readonly int SeatColor = Shader.PropertyToID("_SeatColor");
        private static readonly int VisualParams = Shader.PropertyToID("_VisualParams");
        private MaterialPropertyBlock properties;
        private Vector4 lastTint, lastVisual;

        public void SetColors(Vector4 tint, Vector4 visual)
        {
            if (properties != null && lastTint == tint && lastVisual == visual) return;
            lastTint = tint;
            lastVisual = visual;
            properties ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(properties);
                properties.SetVector(SeatColor, tint);
                properties.SetVector(VisualParams, visual);
                region.SetPropertyBlock(properties);
            }
        }
    }
}
