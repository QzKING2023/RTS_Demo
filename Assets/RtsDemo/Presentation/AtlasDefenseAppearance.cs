using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class AtlasDefenseAppearance : AtlasStructureAppearance
    {
        public Transform Crown, Leaf, Band, Beacon, Waterline;
        public Slide Cap;

        public static bool IsMarine(ushort id) => id is >= 151 and <= 153 or >= 157 and <= 159;
        public static bool IsStation(ushort id) => id is >= 154 and <= 159;
        public static int FixedTier(ushort id) => (id - 145) % 3 + 1;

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
            PreviewCycle(motion.Battlefield ? (motion.Tracking ? .65f : 0) + .35f * motion.Fire : 0);
        }

        public override Transform Muzzle(int mountIndex, uint shotId)
        {
            if (mountIndex != 0 || EffectOrigin == null) return null;
            uint round = Motion.ShotNumber > 0 ? Motion.ShotNumber - 1 : 0;
            string socket = UnitId switch
            {
                146 => round % 2 == 0 ? "Accent" : "AccentR",
                148 or 149 => round % 2 == 0 ? "West1" : "East1",
                150 => (round % 4) switch { 0 => "West1", 1 => "East1", 2 => "West2", _ => "East2" },
                152 => round % 2 == 0 ? "Crest1" : "Crest2",
                153 => (round % 3) switch { 0 => "Crest1", 1 => "Crest2", _ => "Crest3" },
                _ => null
            };
            return socket == null ? EffectOrigin : EffectOrigin.parent.Find(socket) ?? EffectOrigin;
        }

        public override void PreviewCycle(float amount)
        {
            float t = IsStation(UnitId) && !Powered ? 0 : Mathf.Clamp01(amount);
            if (Leaf) Leaf.localRotation = Quaternion.Euler(-(UnitId < 148 ? 10 : 18) * t, 0, 0);
            if (Cap.Part) Cap.Offset(Vector3.up * (.085f * t));
        }
    }
}
