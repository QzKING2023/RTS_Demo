using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // Written by EconomyVisualSystem after applying its production visibility rule.
    internal struct FactoryAppearanceState : IComponentData
    {
        public FactoryModuleKind Module;
        public TechTier Tier;
        public bool Retooling;
    }

    public sealed class UniversalFactoryAppearance : AtlasStructureAppearance
    {
        public Transform Gantry, Delivery, Exit, HoistTip;
        public Transform AirDeck, Slipway, DockLift, DockSpine;
        public Slide Rail, Trolley, Hoist;
        internal bool Retooling;
        private bool finishApplied;

        internal void ResetFactory()
        {
            Retooling = false;
            finishApplied = false;
            SetConfiguration(FactoryModuleKind.Land, TechTier.T1);
        }

        public void SetConfiguration(FactoryModuleKind module, TechTier tier)
        {
            Show(Gantry, module == FactoryModuleKind.Land);
            Show(AirDeck, module == FactoryModuleKind.Air);
            Show(Slipway, module == FactoryModuleKind.Naval);
            Show(DockLift, tier >= TechTier.T2);
            Show(DockSpine, tier >= TechTier.T3);
        }

        private static void Show(Transform part, bool value)
        {
            if (part != null && part.gameObject.activeSelf != value) part.gameObject.SetActive(value);
        }

        protected override void Articulate(UnitMotion motion)
        {
            // 挂件与其他建筑共用材质。首次摆姿时也标记隐藏挂件，以便切换形态时沿用。
            if (!finishApplied && gameObject.activeSelf)
            {
                var block = new MaterialPropertyBlock();
                foreach (var region in SeatRegions)
                {
                    region.GetPropertyBlock(block);
                    block.SetFloat("_RtsFactory", 1);
                    region.SetPropertyBlock(block);
                }
                finishApplied = true;
            }
            PreviewCycle(Retooling ? .5f - .5f * Mathf.Cos(2 * Mathf.PI * motion.Time) : 0);
        }

        internal override void SetPassage(Bounds? opening)
        {
            base.SetPassage(opening);
            if (!opening.HasValue) return;
            // 收起吊钩，把吊车停到装配台后侧，改装动作不能压回通道内。
            Rail.Offset(Vector3.back * .31f);
            Trolley.Offset(Vector3.left * .4f);
            Hoist.Offset(Vector3.up * .15f);
        }

        public override void PreviewCycle(float amount)
        {
            float t = Mathf.Clamp01(amount);
            Rail.Offset(Vector3.forward * (1.159f / 3 * t));
            Trolley.Offset(Vector3.right * (1.039f / 3 * t));
            Hoist.Offset(Vector3.down * (.073f * t));
        }
    }
}
