using System;
using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 170–174 are independent art studies. All motions are absolute, with no economy inputs.
    public sealed class AtlasIndustryAppearance : AtlasStructureAppearance
    {
        [Serializable]
        public struct Rotor
        {
            public Transform Part;
            public float DegreesPerSecond;
        }

        public TechTier Tier;
        public Rotor[] Rotors = Array.Empty<Rotor>();
        public Slide Lift, Left, Right;
        public float Travel;

        protected override void Articulate(UnitMotion motion)
        {
            float time = motion.Time * MotionAmplitude;
            foreach (var rotor in Rotors)
                rotor.Part.localRotation = Quaternion.Euler(0, time * rotor.DegreesPerSecond, 0);
            PreviewCycle(0);
        }

        public override void PreviewCycle(float amount)
        {
            float t = Mathf.Clamp01(amount);
            if (Lift.Part != null) Lift.Offset(Vector3.up * (Travel * t));
            if (Left.Part == null) return;
            Close(Left);
            Close(Right);

            void Close(Slide die) => die.Offset(Vector3.left * (Mathf.Sign(die.Rest.x) * .07f * t));
        }
    }
}
