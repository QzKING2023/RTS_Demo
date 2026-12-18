using UnityEngine;

namespace RtsDemo.Presentation
{
    // The source uses a common centre for the grounded frame and sprung body.
    // Children retain the rest translations imported from Blender.
    public abstract class AtlasVehicleAppearance : UnitAppearance
    {
        public Transform Frame, Hull;
        private static readonly int Damage = Shader.PropertyToID("_Damage");
        private MaterialPropertyBlock block;
        private Vector2 damage;

        protected sealed override void OnMotion(UnitMotion motion)
        {
            var normal = motion.GroundNormal == default ? Vector3.up : motion.GroundNormal;
            Frame.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
            Frame.localPosition = normal * (1 - normal.y);
            float bounce = Mathf.Sin(motion.Time * 21) * motion.Speed;
            float amount = MotionAmplitude;
            Hull.localPosition = Vector3.up * ((.006f * bounce - .014f * motion.Hit) * amount - .057f * motion.Death);
            Hull.localRotation = Quaternion.Euler((bounce * .4f - motion.Hit * 1.4f) * amount, 0,
                -motion.Turn * 1.35f * amount - 5 * motion.Death);
            Articulate(motion);

            var next = new Vector2(motion.Hit, motion.Death);
            if (next == damage) return;
            damage = next;
            block ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(block);
                block.SetVector(Damage, damage);
                region.SetPropertyBlock(block);
            }
        }

        protected abstract void Articulate(UnitMotion motion);

        protected Quaternion Roll(float travel, float radius)
        {
            // Travel is a distance in world units along the observed path. Do not integrate render time.
            float radians = travel / Mathf.Max(.001f, radius * transform.lossyScale.x);
            return Quaternion.Euler(Mathf.Rad2Deg * radians * MotionAmplitude, 0, 0);
        }
    }
}
