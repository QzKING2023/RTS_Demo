using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class MassExtractorAppearance : AtlasStructureAppearance
    {
        public Transform Chuck, Deposit;
        public Slide Ram;

        protected override void Articulate(UnitMotion motion)
        {
            // Purely mechanical idle loop. The stroke conveys no income, progress or stall data.
            float phase = motion.Time * MotionAmplitude;
            Chuck.localRotation = Quaternion.Euler(0, phase * 62, 0);
            float lift = .5f - .5f * Mathf.Cos(phase * 3.8f);
            Ram.Offset(Vector3.up * (.174765f * lift * (1 - motion.Death)));
        }
    }
}
