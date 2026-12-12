using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class DartAppearance : UnitAppearance
    {
        public Transform Hover, Left, Right, Axis, Core, Orbit;

        private static readonly int Pulse = Shader.PropertyToID("_Pulse");
        private MaterialPropertyBlock properties;

        protected override void OnMotion(UnitMotion motion)
        {
            // Nothing advances between commits. The first visible shot already has
            // a focused prism, even if the frame skipped several ticks.
            float t = motion.Time;
            float focus = Mathf.SmoothStep(0, 1, motion.Fire * 1.65f);
            float collapse = motion.Death * motion.Death;
            float lift = MotionAmplitude * Mathf.Sin(3.4f * t);
            Hover.localPosition = Vector3.up * (lift + .045f * motion.Speed - .56f * collapse);
            var slope = motion.GroundNormal.sqrMagnitude > .1f
                ? Quaternion.FromToRotation(Vector3.up, motion.GroundNormal) : Quaternion.identity;
            Hover.localRotation = slope * Quaternion.Euler(
                4 * motion.Speed - 5 * motion.Hit, 0, -12 * motion.Turn + 3 * motion.Hit);
            Hover.localScale = Vector3.one * (1 - collapse * .6f);

            // The linked prisms yaw together while the suspended vanes bank and
            // close in on the beam. The attachment is on the moving forward tip.
            var aim = Quaternion.Inverse(Hover.localRotation) * Quaternion.Euler(0, motion.AimDegrees, 0);
            Axis.localRotation = Quaternion.Slerp(Quaternion.identity, aim, focus);
            Axis.localPosition = Axis.localRotation * Vector3.forward * (.09f * motion.Fire - .03f * motion.Hit);
            float pulse = Mathf.Sin(t * 4.5f);
            Core.localPosition = Orbit.localPosition = Vector3.up * (.11f + .06f * focus);
            Core.localScale = Vector3.one * (1 + .035f * pulse + .16f * motion.Fire - .55f * motion.Death);
            Orbit.localRotation = Quaternion.Euler(24 + 10 * pulse, 0, -16) *
                Quaternion.Euler(0, t * 105, 0);
            Orbit.localScale = Vector3.one * (1 + .1f * motion.Hit + .5f * motion.Death);
            PoseWing(Left, -1);
            PoseWing(Right, 1);

            properties ??= new MaterialPropertyBlock();
            var phase = new Vector4(t, motion.Fire, motion.Hit, motion.Death);
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(properties);
                properties.SetVector(Pulse, phase);
                region.SetPropertyBlock(properties);
            }

            void PoseWing(Transform wing, int side)
            {
                float sway = Mathf.Sin(3.4f * t + side * 1.35f);
                float spread = .067f + .025f * sway + .05f * motion.Speed;
                float offset = Mathf.Lerp(spread, -.042f, focus) + .33f * motion.Death;
                wing.localPosition = new Vector3(side * offset,
                    .06f * sway + .09f * side * motion.Turn - .035f * motion.Hit,
                    .095f * focus - .085f * motion.Speed + side * .15f * motion.Turn);
                wing.localRotation = Quaternion.Euler(3 * sway, -9 * motion.Turn,
                    side * (5 * sway - 10 * motion.Speed + 6 * focus + 64 * motion.Death));
            }
        }
    }
}
