using System;
using System.Collections.Generic;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public struct UnitMotion
    {
        public uint Tick, ShotTick, HitTick, ShotNumber;
        public float Time, Speed, Turn, AimDegrees, Fire, Hit, Death;
        public Vector3 GroundNormal;
    }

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

        public UnitMotion Motion { get; private set; }

        public void Pose(UnitMotion motion)
        {
            Motion = motion;
            OnMotion(motion);
        }

        // Absolute local poses also support a paused view and editor scrubbing.
        protected virtual void OnMotion(UnitMotion motion)
        {
            if (motion.Death > 0) gameObject.SetActive(false);
            if (MovingParts.Length > 0)
            {
                MovingParts[0].localRotation = Quaternion.Euler(0, 0, -motion.Turn * MotionAmplitude * 90);
                MovingParts[0].localPosition = new Vector3(0, motion.Hit, -motion.Fire) * MotionAmplitude;
            }
        }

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
