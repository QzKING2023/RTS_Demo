using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    [MaterialProperty("_RtsTankState")]
    public struct TankLightState : IComponentData
    {
        // Hit, night emission, shadow permission, reflected muzzle flash.
        public float4 Value;
    }

    [MaterialProperty("_RtsArmyFlags")]
    public struct ArmyFlags : IComponentData
    {
        public float4 Value;
    }

    [MaterialProperty("_RtsCutterState")]
    internal struct CutterLightState : IComponentData
    {
        public float4 Value;
    }

    // 每种预制体只在有实例期间持有宿主，最后一个实例退出时同步丢弃句柄。
    internal sealed class ArmyBatch
    {
        readonly Material material;
        readonly Mesh[] meshes;
        RenderMeshArray host;
        int users;
        internal readonly float4 Flags;
        internal readonly string[] CutterParts;
        internal readonly int IndicatorIndex;

        ArmyBatch(UnitAppearance prefab, Material material)
        {
            Flags = prefab.ArmyLighting;
            IndicatorIndex = prefab is AtlasAircraftStudyAppearance plane && plane.Indicator
                ? System.Array.FindIndex(prefab.Details, d => d.Filter.transform == plane.Indicator.transform)
                : -1;
            if (prefab is AtlasVesselStudyAppearance { UnitId: 114 })
                CutterParts = System.Array.ConvertAll(prefab.Details, part => part.Filter.name);
            this.material = material;
            meshes = new Mesh[prefab.Details.Length];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = prefab.Details[i].Simplified;
        }

        public static ArmyBatch Register(UnitAppearance prefab)
        {
            // 巨像的履带及底板会随姿态变形。建筑按装配后的实际预制体另行登记。
            bool supported = prefab.UnitId switch
            {
                111 => prefab is LinebackerAppearance,
                106 or 113 or 123 or 124 => prefab is AtlasVehicleAppearance,
                102 or 115 or 116 or 118 or 125 or 126 or 127 or 168 or 169 => prefab is AtlasMobileStudyAppearance,
                _ => false
            };
            return supported ? RegisterParts(prefab) : null;
        }

        // 舰体关节仅改变矩阵。甲板机有独立的可见权限，不在舰体部件表中。
        internal static ArmyBatch RegisterVessel(AtlasVesselStudyAppearance prefab) =>
            prefab.UnitId is 104 or 114 or 117 or 119 or 120 or 142 or 143 or 144
                ? RegisterParts(prefab) : null;

        // 喷口、弹舱和装卸机构只改变关节矩阵。断电时单独撤下指示灯及其阴影。
        internal static ArmyBatch RegisterAircraft(AtlasAircraftStudyAppearance prefab)
        {
            if (prefab.UnitId is not (105 or 121 or >= 128 and <= 141)) return null;
            var batch = RegisterParts(prefab);
            return prefab.Indicator && batch?.IndicatorIndex == -1 ? null : batch;
        }

        internal static ArmyBatch RegisterStructure(AtlasStructureAppearance prefab)
        {
            // 通用母厂有两种材质，吊车、门洞和不裁切的车道共用原有渲染路径。
            bool supported = prefab.UnitId switch
            {
                107 => prefab is MassExtractorAppearance,
                109 => prefab is GeneratorAppearance,
                >= 145 and <= 159 => prefab is AtlasDefenseAppearance,
                >= 160 and <= 167 => prefab is AtlasStrategicAppearance,
                >= 170 and <= 174 => prefab is AtlasIndustryAppearance,
                175 => prefab is CoreBaseAppearance,
                _ => false
            };
            return supported ? RegisterParts(prefab) : null;
        }

        static ArmyBatch RegisterParts(UnitAppearance prefab)
        {
            if (!prefab.gameObject.activeSelf || prefab.Details == null || !prefab.HasDetails ||
                prefab.SeatRegions == null || prefab.SeatRegions.Length != prefab.Details.Length ||
                prefab.GetComponentsInChildren<Renderer>(true).Length != prefab.Details.Length) return null;
            Material shared = null;
            var regions = new System.Collections.Generic.HashSet<Renderer>(prefab.SeatRegions);
            foreach (var part in prefab.Details)
            {
                var renderer = part.Filter.GetComponent<MeshRenderer>();
                if (!renderer || !regions.Remove(renderer) || !renderer.enabled || renderer.forceRenderingOff ||
                    renderer.HasPropertyBlock() || part.Filter.sharedMesh.subMeshCount != 1 ||
                    part.Simplified.subMeshCount != 1 || part.Simplified.vertexCount == 0 ||
                    renderer.sharedMaterials.Length != 1 || !renderer.sharedMaterial) return null;
                for (var node = renderer.transform; node != prefab.transform; node = node.parent)
                    if (!node || !node.gameObject.activeSelf) return null;
                shared ??= renderer.sharedMaterial;
                if (shared != renderer.sharedMaterial) return null;
            }
            if (!shared || !shared.shader || shared.shader.name != "RtsDemo/Linebacker" || shared.renderQueue > 2500 ||
                shared.GetVector("_RtsConstruction").z != 0 || shared.GetVector("_PassageMin").w != 0) return null;
            return new ArmyBatch(prefab, shared);
        }

        public TankInstances Create(EntityManager manager)
        {
            if (users == 0)
            {
                host = new RenderMeshArray(new[] { material }, meshes);
                host.Retain();
            }
            ++users;
            try { return new TankInstances(manager, this, host, meshes.Length); }
            catch
            {
                Release();
                throw;
            }
        }

        internal void Release()
        {
            if (--users != 0) return;
            host.Release();
            host = default;
        }
    }

    internal sealed class TankInstances
    {
        readonly EntityManager manager;
        readonly Entity[] parts;
        ArmyBatch owner;
        bool visible;

        internal TankInstances(EntityManager manager, ArmyBatch batch, RenderMeshArray meshes, int count)
        {
            this.manager = manager;
            parts = new Entity[count];
            var description = new RenderMeshDescription(ShadowCastingMode.On, receiveShadows: true);
            try
            {
                for (int i = 0; i < count; ++i)
                {
                    var part = manager.CreateEntity(typeof(UnitSeatColor), typeof(UnitVisualParams),
                        typeof(TankLightState), typeof(ArmyFlags));
                    parts[i] = part;
                    if (batch.CutterParts != null) manager.AddComponent<CutterLightState>(part);
                    manager.SetComponentData(part, new ArmyFlags { Value = batch.Flags });
                    RenderMeshUtility.AddComponents(part, manager, description, meshes,
                        MaterialMeshInfo.FromRenderMeshArrayIndices(0, i));
                    manager.SetComponentEnabled<MaterialMeshInfo>(part, false);
                }
                owner = batch;
            }
            catch
            {
                Release();
                throw;
            }
        }

        public void Draw(UnitAppearance model, float4 tint, float4 visual, float boost, bool cast)
        {
            // 更新完所有部件才开放可见性。任何部件失败都撤下其余部件。
            try { UpdateParts(model, tint, visual, boost, cast); }
            catch
            {
                Hide();
                throw;
            }
        }

        void UpdateParts(UnitAppearance model, float4 tint, float4 visual, float boost, bool cast)
        {
            var cutter = owner.CutterParts;
            var lights = cutter != null ? ((AtlasVesselStudyAppearance)model).CutterLights : default;
            // 轻型驱逐舰由专用状态控制舰体受击，不叠加通用的整船闪光。
            var state = new TankLightState { Value = new float4(cutter == null ? model.Motion.Hit : 0, boost, cast ? 1 : 0, 0) };
            for (int i = 0; i < parts.Length; ++i)
            {
                var part = parts[i];
                var transform = model.Details[i].Filter.transform;
                state.Value.w = model is LinebackerAppearance tank ? tank.Flash(transform) : 0;
                manager.SetComponentData(part, new LocalToWorld { Value = transform.localToWorldMatrix });
                manager.SetComponentData(part, new UnitSeatColor { Value = tint });
                manager.SetComponentData(part, new UnitVisualParams { Value = visual });
                if (cutter != null)
                {
                    var reflection = AtlasVesselStudyAppearance.Reflection(cutter[i], lights);
                    manager.SetComponentData(part, new CutterLightState { Value = reflection });
                }
                manager.SetComponentData(part, state);
            }
            // 雷达、声呐和战略设施会独立收起灯塔。镜头不动时供电也可能变化。
            if (model is AtlasStructureAppearance structure)
            {
                visible = true;
                for (int i = 0; i < parts.Length; i++)
                {
                    var renderer = structure.DetailRenderer(i);
                    bool enabled = renderer.enabled && renderer.gameObject.activeInHierarchy;
                    if (manager.IsComponentEnabled<MaterialMeshInfo>(parts[i]) != enabled)
                        manager.SetComponentEnabled<MaterialMeshInfo>(parts[i], enabled);
                }
                return;
            }
            int indicator = owner.IndicatorIndex;
            if (!visible)
            {
                visible = true;
                for (int i = 0; i < parts.Length; ++i)
                    if (i != indicator) manager.SetComponentEnabled<MaterialMeshInfo>(parts[i], true);
            }
            if (indicator >= 0)
            {
                var part = parts[indicator];
                bool enabled = ((AtlasAircraftStudyAppearance)model).Indicator.enabled;
                if (manager.IsComponentEnabled<MaterialMeshInfo>(part) != enabled)
                    manager.SetComponentEnabled<MaterialMeshInfo>(part, enabled);
            }
        }

        public void Hide()
        {
            if (!visible) return;
            foreach (var part in parts)
                if (manager.HasComponent<MaterialMeshInfo>(part)) manager.SetComponentEnabled<MaterialMeshInfo>(part, false);
            visible = false;
        }

        public void Release()
        {
            foreach (var part in parts)
                if (part != Entity.Null && manager.Exists(part)) manager.DestroyEntity(part);
            visible = false;
            owner?.Release();
            owner = null;
        }
    }
}
