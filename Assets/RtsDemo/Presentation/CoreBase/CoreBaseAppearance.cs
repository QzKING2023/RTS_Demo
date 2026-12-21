using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class CoreBaseAppearance : AtlasStructureAppearance
    {
        public Slide WestDoor, EastDoor, Mast;
        public Transform Bridge, Dispatch, Beacon;
        public Transform[] Impellers;

        protected override void Articulate(UnitMotion motion)
        {
            PreviewCycle(0);
            for (int i = 0; i < Impellers.Length; i++)
            {
                float sign = i == 0 || i == 3 ? 1 : -1;
                Impellers[i].localRotation = Quaternion.Euler(0, sign * motion.Time * 54 * MotionAmplitude, 0);
            }
        }

        internal override void SetPassage(Bounds? opening)
        {
            base.SetPassage(opening);
            if (opening.HasValue && WestDoor.Part.gameObject.activeSelf) PreviewCycle(1);
        }

        public override void PreviewCycle(float amount)
        {
            float t = Mathf.Clamp01(amount);
            // FBX converts the source's lateral coordinates to Unity's handedness.
            WestDoor.Offset(Vector3.right * (Mathf.Sign(WestDoor.Rest.x) * .249f * t));
            EastDoor.Offset(Vector3.right * (Mathf.Sign(EastDoor.Rest.x) * .249f * t));
            Mast.Offset(Vector3.up * (.029f * t));
        }
    }
}
