using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class LinebackerAppearance : UnitAppearance
    {
        public Transform Tracks, Hull, Turret, Port, Starboard;
        public Transform PortTip, StarboardTip;
        private static readonly int Damage = Shader.PropertyToID("_Damage");
        private MaterialPropertyBlock properties;
        private Vector2 damage;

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
            Turret.localPosition = new Vector3(0, collapse * (.58f - .7f * collapse), -.27f);
            bool port = motion.ShotNumber == 0 || (motion.ShotNumber & 1) == 1;
            float slide = -.18f * motion.Fire * MotionAmplitude;
            Port.localPosition = new Vector3(-.23f, 0, port ? slide : 0);
            Starboard.localPosition = new Vector3(.23f, 0, port ? 0 : slide);
            EffectOrigin = port ? PortTip : StarboardTip;

            var next = new Vector2(hit, collapse);
            if (damage == next) return;
            damage = next;
            properties ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(properties);
                properties.SetVector(Damage, damage);
                region.SetPropertyBlock(properties);
            }
        }
    }
}
