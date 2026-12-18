using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class SurveyorAppearance : AtlasVehicleAppearance
    {
        public Transform Fore, Aft, Mast, Eye;

        protected override void Articulate(UnitMotion m)
        {
            Fore.localRotation = Aft.localRotation = Roll(m.Travel, .342f);
            // A slow independent sweep, not a target or a line-of-sight signal.
            float scan = Mathf.Sin(1.64f * m.Time) * (33 - 19 * m.Speed);
            Mast.localRotation = Quaternion.Euler(0, (scan + 14 * m.Turn) * MotionAmplitude, -16 * m.Death);
            Eye.localRotation = Quaternion.Euler((Mathf.Sin(3.28f * m.Time) * 5 + 7 * m.Hit) * MotionAmplitude
                + 33 * m.Death, 0, 0);
        }
    }
}
