using System;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // Standalone art studies. Dimensions and the scrub cycle do not come from a live unit.
    public sealed class AtlasMobileStudyAppearance : UnitAppearance
    {
        public enum Curve { Stroke, Swing, First, Second, Spread, Plant, Aim, Kick }

        [Serializable]
        public struct Gesture
        {
            public Transform Part;
            public Vector3 Rest, Rotation, Offset;
            public Curve Channel;
        }

        public string ModelName;
        public int Tier;
        public float StudyRadius;
        public Transform Ground, Waterline;
        public Transform[] Points;
        public Transform[] Soles;
        public Gesture[] Gestures;
        private (Transform point, Transform shade)[] shoeShadows;

        // Distance from the sole to the authored water plane in normalized model units.
        public float Draft => Waterline ? transform.InverseTransformPoint(Waterline.position).y -
            transform.InverseTransformPoint(Ground.position).y : 0;

        public Transform CreateContact(Mesh tread, Material shade)
        {
            var root = new GameObject("Contact").transform;
            root.SetParent(transform, false);
            if (Soles.Length == 0) Add(root);
            foreach (var foot in Soles)
            {
                var pad = new GameObject(foot.name).transform;
                pad.SetParent(root, false);
                pad.localPosition = transform.InverseTransformPoint(foot.position) - transform.InverseTransformPoint(Ground.position);
                pad.localScale = new Vector3(.36f, 1, .49f);
                Add(pad);
            }
            int jackCount = 0;
            foreach (var g in Gestures) if (g.Channel == Curve.Plant) jackCount++;
            if (jackCount != 0)
            {
                shoeShadows = new (Transform, Transform)[jackCount];
                int i = 0;
                foreach (var g in Gestures)
                {
                    if (g.Channel != Curve.Plant) continue;
                    var point = g.Part.Find("Shoe" + g.Part.name.Substring("Pad".Length));
                    if (!point) throw new InvalidOperationException("Missing shoe on " + g.Part.name);
                    var patch = new GameObject("Contact " + point.name).transform;
                    patch.SetParent(root, false);
                    Add(patch);
                    patch.gameObject.SetActive(false);
                    shoeShadows[i++] = (point, patch);
                }
            }
            return root;

            void Add(Transform holder)
            {
                holder.gameObject.AddComponent<MeshFilter>().sharedMesh = tread;
                holder.gameObject.AddComponent<MeshRenderer>().sharedMaterial = shade;
            }
        }

        public void Place(Transform contact, Vector3 ground, float yaw, bool water)
        {
            if (water && !Waterline) throw new ArgumentException("No waterline on " + ModelName);
            float rise = StudyRadius * (water ? 1 - Draft : 1);
            transform.SetPositionAndRotation(ground + Vector3.up * rise, Quaternion.Euler(0, yaw, 0));
            transform.localScale = Vector3.one * StudyRadius;
            contact.gameObject.SetActive(!water);
            float drift = (Soles.Length == 0 ? .14f : .04f) * StudyRadius;
            contact.position = ground + new Vector3(drift, .025f, -drift);
        }

        public void Preview(float phase, UnitDetail detail, float amplitude = 1)
        {
            if (detail is not (UnitDetail.Lod0 or UnitDetail.Lod1 or UnitDetail.Lod2))
                throw new ArgumentOutOfRangeException(nameof(detail));
            SetDetail(detail);
            MotionAmplitude = Mathf.Clamp01(amplitude);
            Pose(new UnitMotion { Time = phase * 3, GroundNormal = Vector3.up });
        }

        protected override void OnMotion(UnitMotion motion)
        {
            float cycle = motion.Time * (2 * Mathf.PI / 3);
            float swing = Mathf.Sin(cycle);
            float stroke = .5f * (1 - Mathf.Cos(cycle));
            float travel = 1 - Mathf.Abs(2 * Mathf.Repeat(motion.Time / 3, 1) - 1);
            float Ramp(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, travel));
            foreach (var g in Gestures)
            {
                float value = g.Channel switch
                {
                    Curve.Swing => swing,
                    Curve.First => Mathf.Max(0, swing),
                    Curve.Second => Mathf.Max(0, -swing),
                    Curve.Spread => Ramp(0, .27f),
                    Curve.Plant => Ramp(.27f, .5f),
                    Curve.Aim => Ramp(.5f, .88f),
                    Curve.Kick => Ramp(.9f, 1),
                    _ => stroke
                };
                // A reduced turn or kick still needs all supporting feet on the plane.
                if (MotionAmplitude == 0 || g.Channel is not (Curve.Spread or Curve.Plant))
                    value *= MotionAmplitude;
                g.Part.SetLocalPositionAndRotation(g.Rest + g.Offset * value, Quaternion.Euler(g.Rotation * value));
            }
            if (shoeShadows == null) return;
            float ground = transform.InverseTransformPoint(Ground.position).y;
            foreach (var (point, patch) in shoeShadows)
            {
                var local = patch.parent.InverseTransformPoint(point.position);
                float gap = transform.InverseTransformPoint(point.position).y - ground;
                float width = Mathf.Clamp01(1 - gap / .22f);
                bool visible = width > .01f;
                if (patch.gameObject.activeSelf != visible) patch.gameObject.SetActive(visible);
                if (!visible) continue;
                patch.localScale = (Tier == 3 ? new Vector3(.17f, 1, .218f) : new Vector3(.149f, 1, .184f)) * width;
                patch.localPosition = new Vector3(local.x, 0, local.z);
            }
        }
    }
}
