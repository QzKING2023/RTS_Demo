using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class LinebackerAppearance : UnitAppearance
    {
        public Transform Tracks, Hull, Turret, Slide;
        private static readonly int Damage = Shader.PropertyToID("_Damage");
        private MaterialPropertyBlock properties;
        private Vector4 damage;
        internal bool Instanced { get; private set; }

        // 只取当前可见姿态。炮管最亮，炮塔承接反光，车体与履带不跟着整片闪白。
        internal float Flash(Transform part) => Mathf.Clamp01(Motion.Fire) *
            (part == Slide ? 1f : part == Turret ? .38f : 0f);

        internal void SetInstanced(bool value)
        {
            if (Instanced == value) return;
            foreach (var part in SeatRegions) part.forceRenderingOff = value;
            Instanced = value;
        }

        protected override void OnMotion(UnitMotion motion)
        {
            // Keep the soles in the slope plane. The body centre is one vertical radius above it.
            Vector3 up = motion.GroundNormal == default ? Vector3.up : motion.GroundNormal;
            Tracks.localRotation = Quaternion.FromToRotation(Vector3.up, up);
            Tracks.localPosition = up * (1 - up.y);

            // The committed turn decays monotonically. Cross neutral once as the springs unload.
            float lean = motion.Turn * (1.5f * Mathf.Sqrt(Mathf.Abs(motion.Turn)) - .5f);
            float lag = -6 * motion.Turn * MotionAmplitude;
            float bounce = Mathf.Sin(motion.Time * 24) * motion.Speed;
            float hit = motion.Hit;
            float collapse = motion.Death;
            Hull.localRotation = Quaternion.Euler(
                (bounce * .9f - hit * 5) * MotionAmplitude, lag, lean * 6 * MotionAmplitude - 4 * collapse);
            Hull.localPosition = Vector3.up * ((.013f * bounce - .05f * hit) * MotionAmplitude - .08f * collapse);

            Turret.localRotation = Quaternion.Euler(-motion.Fire * 3 * MotionAmplitude + 11 * collapse,
                motion.AimDegrees - lag + 18 * collapse, 14 * collapse);
            Turret.localPosition = new Vector3(0, -.08f + collapse * (.58f - .7f * collapse), -.16f);
            Slide.localPosition = Vector3.back * (.145f * motion.Fire * MotionAmplitude + .24f * collapse);

            if (Instanced) return;
            var next = new Vector4(hit, collapse, 1, motion.Fire);
            if (damage == next) return;
            damage = next;
            properties ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(properties);
                // 其他阿特拉斯车型也用这份着色器，第三分量仅由本车写入。
                properties.SetVector(Damage, new Vector4(hit, collapse, 1, Flash(region.transform)));
                region.SetPropertyBlock(properties);
            }
        }
    }
}
