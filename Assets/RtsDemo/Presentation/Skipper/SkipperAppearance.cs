using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class SkipperAppearance : AtlasVehicleAppearance
    {
        public Transform Fore, Middle, Aft, Crown, Port, Starboard, PortLight, StarboardLight;

        protected override void Articulate(UnitMotion m)
        {
            Fore.localRotation = Middle.localRotation = Aft.localRotation = Roll(m.Travel, .309f);
            Crown.localRotation = Quaternion.Euler(0, m.AimDegrees - 22 * m.Death, 12 * m.Death);
            bool first = m.ShotNumber == 0 || (m.ShotNumber & 1) != 0;
            float tilt = (-5 * Mathf.Sin(1.9f * m.Time) - 3 * m.Speed) * MotionAmplitude;
            float pulse = 4 * m.Fire * MotionAmplitude;
            Port.localRotation = Quaternion.Euler(tilt - (first ? pulse : 0) + 16 * m.Death, 0, 0);
            Starboard.localRotation = Quaternion.Euler(tilt - (first ? 0 : pulse) - 8 * m.Death, 0, 0);
            EffectOrigin = first ? PortLight : StarboardLight;
        }
    }
}
