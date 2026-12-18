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
    }

    public sealed class UniversalFactoryAppearance : AtlasStructureAppearance
    {
        public Transform Gantry, Delivery, Exit, HoistTip;
        public Transform AirDeck, Slipway, DockLift, DockSpine;
        public Slide Rail, Trolley, Hoist;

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

        protected override void Articulate(UnitMotion motion) => PreviewCycle(0);

        public override void PreviewCycle(float amount)
        {
            float t = Mathf.Clamp01(amount);
            Rail.Offset(Vector3.forward * (1.159f / 3 * t));
            Trolley.Offset(Vector3.right * (1.039f / 3 * t));
            Hoist.Offset(Vector3.down * (.073f * t));
        }
    }
}
