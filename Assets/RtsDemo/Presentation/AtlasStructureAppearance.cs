using System;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // The same local mesh fits an authored square site or the old catalog radius.
    // Only the art studies apply the design footprint. Matches always use the committed pose.
    public abstract class AtlasStructureAppearance : UnitAppearance
    {
        [Serializable]
        public struct Slide
        {
            public Transform Part;
            public Vector3 Rest;
            public Slide(Transform part) { Part = part; Rest = part.localPosition; }
            public void Offset(Vector3 delta) => Part.localPosition = Rest + delta;
        }

        public Transform Foundation, Upper;
        public int SiteCells;
        public float StudyRadius => SiteCells * (2f / 3f);

        private static readonly int Damage = Shader.PropertyToID("_Damage");
        private Vector2 damage;
        private MaterialPropertyBlock block;

        protected sealed override void OnMotion(UnitMotion motion)
        {
            var normal = motion.GroundNormal == default ? Vector3.up : motion.GroundNormal;
            Foundation.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
            Foundation.localPosition = normal * (1 - normal.y);
            Upper.localPosition = Vector3.down * (.009f * motion.Hit + .083f * motion.Death);
            Upper.localRotation = Quaternion.Euler(0, 0, 3 * motion.Death);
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

        // Only a presentation study drives the bay strokes, never a private work order.
        public virtual void PreviewCycle(float amount) { }
    }
}
