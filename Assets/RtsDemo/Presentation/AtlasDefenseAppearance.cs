using UnityEngine;

namespace RtsDemo.Presentation
{
    // M1c is a set of independent art studies. The player and batch runner provide no state to it.
    public sealed class AtlasDefenseAppearance : AtlasStructureAppearance
    {
        public Transform Crown, Leaf, Band, Beacon, Waterline;
        public Slide Cap;

        public static bool IsMarine(ushort id) => id is >= 151 and <= 153 or >= 157 and <= 159;
        public static bool IsStation(ushort id) => id is >= 154 and <= 159;
        public static int FixedTier(ushort id) => (id - 145) % 3 + 1;

        // Preview-only switch. It has no effect on the three tower families.
        public bool Powered { get; set; } = true;

        protected override void Articulate(UnitMotion motion)
        {
            bool lit = Powered || !IsStation(UnitId);
            if (Beacon && Beacon.gameObject.activeSelf != lit)
                Beacon.gameObject.SetActive(lit);
            float phase = lit ? motion.Time * MotionAmplitude : 0;
            if (Crown)
            {
                float yaw = IsStation(UnitId) ? 120f * phase : motion.AimDegrees * MotionAmplitude;
                Crown.localRotation = Quaternion.Euler(0, yaw, 0);
            }
            if (Band) Band.localRotation = Quaternion.Euler(0, -120f * phase, 0);
            PreviewCycle(0);
        }

        public override void PreviewCycle(float amount)
        {
            float t = IsStation(UnitId) && !Powered ? 0 : Mathf.Clamp01(amount);
            if (Leaf) Leaf.localRotation = Quaternion.Euler(-(UnitId < 148 ? 10 : 18) * t, 0, 0);
            if (Cap.Part) Cap.Offset(Vector3.up * (.085f * t));
        }
    }
}
