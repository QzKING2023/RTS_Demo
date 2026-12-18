using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class GeneratorAppearance : AtlasStructureAppearance
    {
        public Transform WestFan, EastFan, ExhaustL, ExhaustR;

        protected override void Articulate(UnitMotion motion)
        {
            float angle = motion.Time * 116 * MotionAmplitude;
            WestFan.localRotation = Quaternion.Euler(0, angle, 0);
            EastFan.localRotation = Quaternion.Euler(0, -angle, 0);
        }
    }
}
