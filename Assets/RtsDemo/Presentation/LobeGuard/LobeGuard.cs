using UnityEngine;

namespace RtsDemo.Presentation
{
    public sealed class LobeGuard : UnitAppearance
    {
        private static readonly int Flow = Shader.PropertyToID("_Flow");
        private static readonly int Impact = Shader.PropertyToID("_Impact");
        private static readonly int Surface = Shader.PropertyToID("_Surface");
        private MaterialPropertyBlock parameters;

        protected override void OnMotion(UnitMotion motion)
        {
            float angle = motion.AimDegrees * Mathf.Deg2Rad;
            var aim = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
            var ground = motion.GroundNormal;
            var slope = -ground / Mathf.Max(.1f, ground.y);
            var origin = aim * .81f;
            origin.y = .38f + Vector3.Dot(slope, origin);
            EffectOrigin.localPosition = origin;

            parameters ??= new MaterialPropertyBlock();
            var mantle = SeatRegions[0];
            mantle.GetPropertyBlock(parameters);
            parameters.SetVector(Flow, new Vector4(motion.Time, motion.Speed, motion.Turn, MotionAmplitude));
            parameters.SetVector(Impact, new Vector4(motion.Fire, motion.Hit, motion.Death, 0));
            parameters.SetVector(Surface, new Vector4(slope.x, slope.z, aim.x, aim.z));
            mantle.SetPropertyBlock(parameters);
        }
    }
}
