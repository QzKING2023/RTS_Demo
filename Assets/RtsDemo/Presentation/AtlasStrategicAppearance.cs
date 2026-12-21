using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class AtlasStrategicAppearance : AtlasStructureAppearance
    {
        public Transform Crown, Spine, Halo, Beacon;
        public Slide West, East, Lantern;

        public bool Powered { get; set; } = true;
        public static int FixedTier(ushort id) => 2 + (id - 160) % 2;
        private static readonly Vector3 HaloAxis = Quaternion.AngleAxis(59, Vector3.right) * Vector3.up;

        protected override void Articulate(UnitMotion motion)
        {
            if (Beacon.gameObject.activeSelf != Powered) Beacon.gameObject.SetActive(Powered);
            float phase = Powered ? motion.Time * MotionAmplitude : 0;
            if (Crown)
            {
                float yaw = motion.Battlefield ? motion.AimDegrees : 26 * Mathf.Sin(phase * Mathf.PI / 4);
                Crown.localRotation = Quaternion.Euler(0, yaw, 0);
            }
            if (Halo) Halo.localRotation = Quaternion.AngleAxis(-45 * phase, HaloAxis);
            // 发射井尚未接入战略武器，不能用预览循环伪造发射。
            float stroke = Spine ? (motion.Tracking ? .7f : 0) + .3f * motion.Fire :
                Lantern.Part && motion.ShieldActive ? 1 : 0;
            PreviewCycle(motion.Battlefield ? stroke : 0);
        }

        public override void PreviewCycle(float amount)
        {
            float t = Powered ? Mathf.Clamp01(amount) : 0;
            if (Spine) Spine.localRotation = Quaternion.Euler(-10 * t, 0, 0);
            if (West.Part)
            {
                // FBX maps the authored negative X to the positive X side in Unity.
                West.Offset(Vector3.right * (.42f * t));
                East.Offset(Vector3.left * (.42f * t));
            }
            if (Lantern.Part) Lantern.Offset(Vector3.up * (.12f * t));
        }
    }
}
