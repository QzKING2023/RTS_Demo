using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class LobberAppearance : AtlasVehicleAppearance
    {
        public Transform Yoke, Pod;

        protected override void Articulate(UnitMotion m)
        {
            Yoke.localRotation = Quaternion.Euler(0, m.AimDegrees + 15 * m.Death, -19 * m.Death);
            float lift = m.Battlefield ? (m.TransportPose ? 0 : -18 * m.Deployment) : Mathf.Sin(m.Time * 2) * 2;
            Pod.localRotation = Quaternion.Euler((lift - 4 * m.Fire) * MotionAmplitude + 16 * m.Death, 0, 0);
        }
    }
}
