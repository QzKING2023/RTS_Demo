using System;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 预览按时间轴演示，实战只消费本帧可见的运动和武器事件。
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
        private Transform[] firingPoints;
        private Transform frame;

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
            if (motion.Battlefield) InBattle(motion);
            else PreviewMotion(motion);
            UpdateContact();
        }

        private void InBattle(UnitMotion motion)
        {
            if (!frame) frame = transform.Find("Frame");
            if (frame)
            {
                var up = motion.GroundNormal == default ? Vector3.up : motion.GroundNormal;
                frame.localRotation = Quaternion.FromToRotation(Vector3.up, up);
                frame.localPosition = up * (1 - up.y);
            }

            bool engineer = UnitId is 168 or 169;
            bool stowed = motion.TransportPose || motion.Death > 0;
            float deployment = stowed ? 0 : motion.Deployment;
            float recoil = stowed ? 0 : motion.Fire;
            float yaw = stowed || engineer ? 0 : motion.AimDegrees;
            if (UnitId is 115 or 126) yaw *= Mathf.SmoothStep(0, 1, deployment);
            bool aiming = !stowed && (motion.Tracking || recoil > 0);
            float tool = motion.Working ? .7f - .3f * Mathf.Cos(4 * motion.Time) : 0;
            SelectBarrel(motion);
            foreach (var g in Gestures)
            {
                if (g.Channel == Curve.Swing || g.Channel == Curve.Aim && g.Rotation.y != 0)
                {
                    g.Part.SetLocalPositionAndRotation(g.Rest, Quaternion.Euler(0, yaw, 0));
                    continue;
                }

                float amount = g.Channel switch
                {
                    // 两段行程共用仿真的停稳时间。装填、转炮或暂停都不会触发第二轮展开。
                    Curve.Spread => Mathf.SmoothStep(0, 1, deployment / .54f),
                    Curve.Plant => Mathf.SmoothStep(0, 1, (deployment - .54f) / .46f),
                    Curve.Aim => Mathf.SmoothStep(0, 1, (deployment - .54f) / .46f),
                    Curve.Kick => recoil,
                    Curve.First or Curve.Second => EffectOrigin.parent == g.Part ? recoil : 0,
                    _ when engineer => tool,
                    _ when UnitId == 118 => stowed ? 0 : aiming ? 1 : motion.Speed * .25f,
                    _ when UnitId == 116 => aiming ? 1 : 0,
                    _ when UnitId == 127 => aiming && EffectOrigin.parent == g.Part ? 1 : 0,
                    _ => recoil
                };
                if (g.Channel is not (Curve.Spread or Curve.Plant)) amount *= MotionAmplitude;
                Vector3 offset = g.Offset * amount;
                if (UnitId == 127 && EffectOrigin.parent == g.Part && !motion.Missile)
                    offset += Vector3.back * (.042f * recoil);
                g.Part.SetLocalPositionAndRotation(g.Rest + offset, Quaternion.Euler(g.Rotation * amount));
            }
            if (UnitId == 118) Walk(motion);
        }

        private void SelectBarrel(UnitMotion motion)
        {
            if (UnitId is 116 or 125)
            {
                var channel = (motion.ShotNumber & 1) == 0 ? Curve.Second : Curve.First;
                foreach (var g in Gestures)
                    if (g.Channel == channel)
                        EffectOrigin = Points[0].parent == g.Part ? Points[0] : Points[1];
                return;
            }
            if (UnitId != 127) return;
            if (firingPoints == null)
            {
                // 两侧交替，再切换上下排。左右弹舱与四门机炮各自计数。
                firingPoints = new Transform[8];
                foreach (var point in Points)
                {
                    int group = point.name.StartsWith("Rocket", StringComparison.Ordinal) ? 4 : 0;
                    int row = point.name.EndsWith("Low", StringComparison.Ordinal) ? 2 : 0;
                    int side = point.parent.name.EndsWith("R", StringComparison.Ordinal) ? 1 : 0;
                    firingPoints[group + row + side] = point;
                }
            }
            uint ordinal = motion.Missile ? motion.MissileNumber : motion.ShotNumber - motion.MissileNumber;
            EffectOrigin = firingPoints[(motion.Missile ? 4 : 0) + (ordinal == 0 ? 0 : (int)((ordinal - 1) % 4))];
        }

        // 以底盘实际经过的距离驱动两条腿。按原有大腿和小腿长度求膝角，脚掌在支撑段贴地。
        private void Walk(UnitMotion motion)
        {
            float stride = Mathf.PI * motion.Travel / (.85f * StudyRadius);
            for (int i = 0; i < Soles.Length; ++i)
            {
                var boot = Soles[i].parent;
                var shin = boot.parent;
                var thigh = shin.parent;
                if (motion.Speed <= .001f)
                {
                    thigh.localRotation = shin.localRotation = boot.localRotation = Quaternion.identity;
                    continue;
                }
                float phase = stride + i * Mathf.PI;
                Vector3 a = shin.localPosition, b = boot.localPosition;
                var target = a + b + motion.Speed * new Vector3(0, .18f * Mathf.Max(0, Mathf.Sin(phase)),
                    -.37f * Mathf.Cos(phase));
                float reach = target.magnitude;
                float bend = Mathf.Acos(Mathf.Clamp((a.sqrMagnitude + target.sqrMagnitude - b.sqrMagnitude) /
                    (2 * a.magnitude * reach), -1, 1));
                float upper = Angle(target) + bend;
                float lower = Angle(target - a.magnitude * new Vector3(0, -Mathf.Cos(upper), Mathf.Sin(upper)));
                float hip = Mathf.Rad2Deg * (Angle(a) - upper);
                float knee = Mathf.Rad2Deg * (Angle(b) - lower);
                thigh.localRotation = Quaternion.AngleAxis(hip, Vector3.right);
                shin.localRotation = Quaternion.AngleAxis(knee - hip, Vector3.right);
                boot.localRotation = Quaternion.AngleAxis(-knee, Vector3.right);
            }
            static float Angle(Vector3 v) => Mathf.Atan2(v.z, -v.y);
        }

        private void PreviewMotion(UnitMotion motion)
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
        }

        private void UpdateContact()
        {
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
