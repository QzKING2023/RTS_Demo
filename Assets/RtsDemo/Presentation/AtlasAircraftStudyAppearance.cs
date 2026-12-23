using System;
using System.Collections.Generic;
using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 实战姿态和美术预览共用已经导入的关节、弹舱与发射挂点。
    public sealed class AtlasAircraftStudyAppearance : UnitAppearance
    {
        public enum Curve { Stroke, Swing, First, Second, Spin, Open, Drop, Shutter, Transfer, Lower, Vector }

        [Serializable]
        public struct Gesture
        {
            public Transform Part;
            public Vector3 Rest, Rotation, Offset;
            public Curve Channel;
        }

        public string ModelName;
        public int Tier, Revision;
        public float StudyRadius, DesignHeight;
        public bool High;
        public Transform Center, Keel, Wreck, Radar, Sight;
        public Transform[] Muzzles, Releases, Transfers, Hooks, Feet;
        public Renderer Indicator;
        public Gesture[] Gestures;
        private string[] parts;
        public bool Powered { get; private set; } = true;
        public float Landing { get; private set; }

        public void Preview(float phase, UnitDetail detail, float amplitude = 1, bool powered = true)
        {
            if (detail is not (UnitDetail.Lod0 or UnitDetail.Lod1 or UnitDetail.Lod2))
                throw new ArgumentOutOfRangeException(nameof(detail));
            SetDetail(detail);
            Powered = powered;
            MotionAmplitude = Mathf.Clamp01(amplitude);
            Pose(new UnitMotion { Time = 8 * phase, GroundNormal = Vector3.up });
        }

        protected override void OnMotion(UnitMotion motion)
        {
            if (motion.Battlefield)
            {
                Powered = !motion.Offline;
                if (Indicator) Indicator.enabled = Powered;
                BattlePose(motion);
                return;
            }
            if (Indicator) Indicator.enabled = Powered;
            float phase = Mathf.Repeat(motion.Time / 8, 1);
            float angle = phase * (2 * Mathf.PI);
            float swing = Mathf.Sin(angle) * MotionAmplitude;
            float stroke = .5f * (1 - Mathf.Cos(angle)) * MotionAmplitude;
            // Limit the timeline before evaluating the interlocks. At any amplitude the door
            // must already be open when its load begins to move through the aperture.
            float travel = (1 - Mathf.Abs(2 * phase - 1)) * MotionAmplitude;
            float Ramp(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, travel));
            Landing = Transfers.Length > 0 ? Ramp(.85f, 1) : 0;
            foreach (var g in Gestures)
            {
                float value = g.Channel switch
                {
                    Curve.Swing => swing,
                    Curve.First => Mathf.Max(0, swing),
                    Curve.Second => Mathf.Max(0, -swing),
                    Curve.Spin => MotionAmplitude == 0 || (!Powered && g.Part == Radar) ? 0 : phase,
                    Curve.Vector => Ramp(0, .212f),
                    Curve.Open => Ramp(.04f, .4f),
                    Curve.Drop => Ramp(.42f, .92f),
                    Curve.Shutter => Ramp(.015f, .22f) - Ramp(.77f, .85f),
                    Curve.Transfer => Ramp(.23f, .43f) - Ramp(.63f, .765f),
                    Curve.Lower => Ramp(.434f, .50f) - Ramp(.561f, .626f),
                    _ => stroke
                };
                g.Part.SetLocalPositionAndRotation(g.Rest + g.Offset * value, Quaternion.Euler(g.Rotation * value));
            }
        }

        private void BattlePose(UnitMotion motion)
        {
            parts ??= Array.ConvertAll(Gestures, g => g.Part.name);
            Landing = motion.TransportLanding;
            var emitters = Muzzles.Length != 0 ? Muzzles : Releases;
            int tube = motion.ShotNumber == 0 ? 0 : (int)((motion.ShotNumber - 1) % (uint)Mathf.Max(1, emitters.Length));
            EffectOrigin = emitters.Length == 0 ? null : emitters[tube];
            bool aiming = motion.Tracking || motion.Fire > 0;
            float bank = Mathf.Clamp(-motion.Turn * 2, -1, 1);
            float thrust = 1 - motion.Speed;
            for (int i = 0; i < Gestures.Length; ++i)
            {
                var g = Gestures[i];
                var angles = g.Rotation;
                float t;
                switch (parts[i])
                {
                    case "Crown": case "MountL": case "MountR":
                        angles = Vector3.up * motion.AimDegrees;
                        t = aiming ? 1 : 0;
                        break;
                    case "Pitch": case "GimbalL": case "GimbalR":
                        t = aiming ? .75f + .25f * motion.Fire : 0;
                        break;
                    case "Cannon": case "CannonL": case "CannonR":
                    case "Tube": case "TubeL": case "TubeR":
                        t = EffectOrigin && EffectOrigin.parent == g.Part ? motion.Fire : 0;
                        break;
                    case "VectorL1": case "VectorL2": case "VectorL3":
                    case "VectorR1": case "VectorR2": case "VectorR3":
                        t = thrust;
                        break;
                    case "Optic":
                        t = Mathf.Sin(motion.Time * 1.5f);
                        break;
                    default:
                        t = g.Channel switch
                        {
                            Curve.Swing => bank,
                            Curve.Spin => Powered ? Mathf.Repeat(motion.Time / 2, 1) : 0,
                            Curve.Vector => thrust,
                            Curve.Open => Mathf.Clamp01(motion.Fire * 2),
                            Curve.Drop => motion.Fire,
                            Curve.Shutter => Transfers.Length > 0 ? motion.BayShutter : 0,
                            Curve.Transfer => Transfers.Length > 0 ? motion.BayTransfer : 0,
                            Curve.Lower => Transfers.Length > 0 ? motion.BayLower : 0,
                            // 炮艇火箭舱等非运输舱位部件不随战斗时间自动动作。
                            _ => 0
                        };
                        break;
                }
                g.Part.SetLocalPositionAndRotation(g.Rest + g.Offset * t, Quaternion.Euler(angles * t));
            }
        }

        // Project the neutral silhouette once for the isolated preview. The soft edge uses
        // vertex alpha in the existing battlefield overlay. The caller owns the resulting mesh.
        public Mesh BuildShadow()
        {
            const int n = 37;
            var bounds = VisualBounds;
            float step = Mathf.Max(bounds.size.x, bounds.size.z) / (n - 7);
            float x0 = bounds.center.x - step * (n / 2);
            float z0 = bounds.center.z - step * (n / 2);
            var covered = new bool[n, n];
            foreach (var detail in Details)
            {
                var m = transform.worldToLocalMatrix * detail.Filter.transform.localToWorldMatrix;
                var v = detail.Silhouette.vertices;
                var points = new Vector2[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    var p = m.MultiplyPoint3x4(v[i]);
                    points[i] = new Vector2((p.x - x0) / step, (p.z - z0) / step);
                }
                var indices = detail.Silhouette.triangles;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = points[indices[i]];
                    var b = points[indices[i + 1]];
                    var c = points[indices[i + 2]];
                    float area = Cross(b - a, c - a);
                    if (Mathf.Abs(area) < .00001f) continue;
                    var min = Vector2Int.CeilToInt(Vector2.Min(a, Vector2.Min(b, c)));
                    var max = Vector2Int.FloorToInt(Vector2.Max(a, Vector2.Max(b, c)));
                    for (int z = Mathf.Max(min.y, 0); z <= Mathf.Min(max.y, n - 1); z++)
                    for (int x = Mathf.Max(min.x, 0); x <= Mathf.Min(max.x, n - 1); x++)
                    {
                        var p = new Vector2(x, z) - a;
                        float u = Cross(p, c - a) / area, w = Cross(b - a, p) / area;
                        if (u >= 0 && w >= 0 && u + w <= 1) covered[x, z] = true;
                    }
                }
            }
            var positions = new Vector3[n * n];
            var colors = new Color32[n * n];
            var triangles = new List<int>();
            var ink = Palette.GetColor(PaletteToken.UiHardShadow);
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int weight = 0, i = z * n + x;
                for (int j = Mathf.Max(0, z - 2); j <= Mathf.Min(n - 1, z + 2); j++)
                for (int k = Mathf.Max(0, x - 2); k <= Mathf.Min(n - 1, x + 2); k++)
                    if (covered[k, j]) weight += (3 - Mathf.Abs(x - k)) * (3 - Mathf.Abs(z - j));
                positions[i] = new Vector3(x0 + x * step, 0, z0 + z * step);
                colors[i] = ink;
                colors[i].a = (byte)(ink.a * weight / 81);
                if (x == 0 || z == 0 || (weight == 0 && colors[i-1].a + colors[i-n].a + colors[i-n-1].a == 0)) continue;
                triangles.Add(i - n - 1); triangles.Add(i - 1); triangles.Add(i);
                triangles.Add(i - n - 1); triangles.Add(i); triangles.Add(i - n);
            }
            var shadow = new Mesh { name = ModelName + " study shadow", vertices = positions, colors32 = colors };
            shadow.SetTriangles(triangles, 0);
            return shadow;

            static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        }

        // Center is the aircraft datum. The authored root sits one normalized radius above the keel.
        // Pass the height above this particular patch of ground after setting the preview pose.
        public void Place(Transform shade, Vector3 ground, float yaw, float centerHeight)
        {
            float center = transform.InverseTransformPoint(Center.position).y;
            float rise = Mathf.Lerp(centerHeight - StudyRadius * center, StudyRadius, Landing);
            transform.SetPositionAndRotation(ground + Vector3.up * rise, Quaternion.Euler(0, yaw, 0));
            transform.localScale = Vector3.one * StudyRadius;
            if (!shade) return;
            float gap = Mathf.Max(0, rise - StudyRadius);
            float drift = Mathf.Min(.6f, gap * .19f);
            shade.position = ground + new Vector3(drift, .025f, -drift);
            shade.localScale = Vector3.one * Mathf.Clamp(1 - .071f * gap, .45f, 1);
        }
    }
}
