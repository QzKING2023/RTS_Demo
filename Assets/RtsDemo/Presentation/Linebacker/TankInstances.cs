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

    // Mid-distance tank parts share a single RenderMeshArray. The authored transform
    // hierarchy still owns articulation, attachment positions and passage bounds.
    internal sealed class TankInstances
    {
        readonly EntityManager manager;
        readonly Entity[] parts;
        bool visible;

        public static RenderMeshArray CreateMeshes(LinebackerAppearance prefab)
        {
            var meshes = new Mesh[prefab.Details.Length];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = prefab.Details[i].Simplified;
            return new RenderMeshArray(new[] { prefab.SeatRegions[0].sharedMaterial }, meshes);
        }

        public TankInstances(EntityManager manager, RenderMeshArray meshes, int count)
        {
            this.manager = manager;
            parts = new Entity[count];
            var description = new RenderMeshDescription(ShadowCastingMode.On, receiveShadows: true);
            try
            {
                for (int i = 0; i < count; ++i)
                {
                    var part = manager.CreateEntity(typeof(UnitSeatColor), typeof(UnitVisualParams), typeof(TankLightState));
                    parts[i] = part;
                    RenderMeshUtility.AddComponents(part, manager, description, meshes,
                        MaterialMeshInfo.FromRenderMeshArrayIndices(0, i));
                    manager.SetComponentEnabled<MaterialMeshInfo>(part, false);
                }
            }
            catch
            {
                Release();
                throw;
            }
        }

        public void Draw(LinebackerAppearance model, float4 tint, float4 visual, float boost, bool cast)
        {
            var state = new TankLightState { Value = new float4(model.Motion.Hit, boost, cast ? 1 : 0, 0) };
            for (int i = 0; i < parts.Length; ++i)
            {
                var part = parts[i];
                var transform = model.Details[i].Filter.transform;
                state.Value.w = model.Flash(transform);
                manager.SetComponentData(part, new LocalToWorld { Value = transform.localToWorldMatrix });
                manager.SetComponentData(part, new UnitSeatColor { Value = tint });
                manager.SetComponentData(part, new UnitVisualParams { Value = visual });
                manager.SetComponentData(part, state);
                if (!visible) manager.SetComponentEnabled<MaterialMeshInfo>(part, true);
            }
            visible = true;
        }

        public void Hide()
        {
            if (!visible) return;
            foreach (var part in parts)
                if (manager.Exists(part)) manager.SetComponentEnabled<MaterialMeshInfo>(part, false);
            visible = false;
        }

        public void Release()
        {
            foreach (var part in parts)
                if (part != Entity.Null && manager.Exists(part)) manager.DestroyEntity(part);
        }
    }
}
