using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class EngineerAppearance : AtlasVehicleAppearance
    {
        public Transform Lift, Reach, Grab, Left, Right, Tool;

        protected override void Articulate(UnitMotion m)
        {
            // Travel and impact settle back to the transport pose. No invented work orders.
            float settle = (.75f * m.Speed * Mathf.Sin(11 * m.Time) + 2 * m.Hit) * MotionAmplitude;
            float work = m.Working && !m.TransportPose ? .7f - .3f * Mathf.Cos(4 * m.Time) : 0;
            PoseTool(work, settle, m.Death);
        }

        // Explicit studio pose for checking articulation before the full construction animation pass.
        public void PreviewTool(float open) => PoseTool(Mathf.Clamp01(open), 0, 0);

        private void PoseTool(float open, float settle, float collapse)
        {
            float lift = 8 * open + settle - 12 * collapse;
            float reach = -29 * open - 1.65f * settle + 13 * collapse;
            Lift.localRotation = Quaternion.Euler(lift, 0, 0);
            Reach.localRotation = Quaternion.Euler(reach, 0, 0);
            Grab.localRotation = Quaternion.Euler(-lift - reach, 0, 0);
            Left.localRotation = Quaternion.Euler(0, 0, 22 * open);
            Right.localRotation = Quaternion.Euler(0, 0, -22 * open);
        }
    }
}
