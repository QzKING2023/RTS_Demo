using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    // 只存本帧获权的订单和绘制指令。预览没有实体、场景对象、碰撞体或独立时钟。
    internal sealed class CanalProduction
    {
        private readonly Dictionary<uint, WorkOrder> orders = new();
        private readonly Dictionary<(uint Producer, byte Seat), uint> invested = new();
        private readonly List<(WorkOrder Order, UnitAppearance Product, Vector3 Center, Quaternion Rotation, float Radius)> visible = new();
        internal int Count => visible.Count;
        internal (WorkOrder Order, UnitAppearance Product, Vector3 Center, Quaternion Rotation, float Radius)
            Preview(int index) => visible[index];
        private Material material;
        private Mesh disc;
        private Camera pending;
        private SpectatorDisplay display;
        private readonly MaterialPropertyBlock properties = new();
        private static readonly int Scan = Shader.PropertyToID("_Scan");
        private static readonly int ScanAxis = Shader.PropertyToID("_ScanAxis");
        private static readonly int Tint = Shader.PropertyToID("_Tint");

        internal void Clear()
        {
            Withdraw();
            orders.Clear();
            invested.Clear();
            visible.Clear();
        }

        // 调用方已经核对本帧席位表。与模拟占线规则一致，暂停和足额等待交付都保留投入。
        internal void Admit(in WorkOrder order)
        {
            if (!order.IsAtlasLineWork || order.Status > WorkStatus.Paused || order.DeliveredSimId != 0 ||
                order.DeliveredTick != 0 || order.Id == 0) return;
            if (order.HasInvestment) invested.TryAdd((order.ProducerId, order.SeatIndex), order.Id);
            if (order.Kind == WorkKind.Production) orders[order.Id] = order;
        }

        internal bool TryOrder(uint producer, byte seat, uint assigned, out WorkOrder order) =>
            orders.TryGetValue(invested.GetValueOrDefault((producer, seat), assigned), out order) &&
            order.ProducerId == producer && order.SeatIndex == seat;

        internal void FixedLine(EntityManager manager, Entity unit, uint producer, UnitIdentity line,
            AtlasBuilding building, UnitAppearance model, ref UnitCatalogBlob catalog,
            Dictionary<ushort, UnitAppearance> definitions)
        {
            var owner = manager.GetComponentData<UnitSeatTeam>(unit);
            bool core = line.UnitId == 175;
            uint assigned;
            FactoryModuleKind module = default;
            if (core)
            {
                if (!line.IsCommandCore || building.CoreForm != AtlasCoreForm.Ordinary ||
                    !manager.HasComponent<WorkAssignment>(unit)) return;
                assigned = manager.GetComponentData<WorkAssignment>(unit).OrderId;
            }
            else
            {
                if (!line.IsUniversalFactory || !manager.HasComponent<UniversalFactoryState>(unit)) return;
                var factory = manager.GetComponentData<UniversalFactoryState>(unit);
                if (factory.Retooling || factory.ActiveModule == FactoryModuleKind.None) return;
                assigned = factory.ActiveOrderId;
                module = factory.ActiveModule;
            }
            if (!TryOrder(producer, owner.SeatIndex, assigned, out var order) ||
                !catalog.TryGetById(order.UnitId, out var target)) return;
            var product = target.Identity;
            if (product.Faction != Faction.Atlas || product.IsStructure || product.IsCommandCore ||
                product.Tier > TechTier.T3 || product.Tier > line.Tier ||
                !AtlasBuilding.IsEngineer(product.UnitId) && (core || !UniversalFactoryMath.ModuleMatchesDomain(module, product.Domain)) ||
                !definitions.TryGetValue(order.UnitId, out var prefab)) return;

            var bounds = model.VisualBounds;
            float radius = .34f * Mathf.Min(bounds.size.x, bounds.size.z) * model.transform.lossyScale.x;
            var center = model.transform.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
            Project(order, prefab, center + Vector3.up * (.12f * radius), model.transform.rotation, radius, model.Detail);
        }

        internal void MobileLine(EntityManager manager, Entity unit, uint producer, AtlasColossusStudyAppearance model,
            Dictionary<ushort, UnitAppearance> definitions)
        {
            if (model.Detail is UnitDetail.Lod2 or UnitDetail.Symbol ||
                !manager.HasComponent<AtlasColossusBayState>(unit) || !manager.HasComponent<WorkAssignment>(unit)) return;
            var owner = manager.GetComponentData<UnitSeatTeam>(unit);
            var assigned = manager.GetComponentData<WorkAssignment>(unit).OrderId;
            if (!TryOrder(producer, owner.SeatIndex, assigned, out var order) ||
                order.UpgradeTier != 0 || order.InitialModule != FactoryModuleKind.None ||
                !AtlasColossusFactory.CanProduce(order.UnitId) || !definitions.TryGetValue(order.UnitId, out var prefab)) return;

            // 沿尾舱出车方向投影。以车间滑盖为基准，暂停或等待出舱时合盖也不会遮住预览。
            var rear = model.Exit.position - model.BayOrigin.position;
            var up = model.transform.up;
            float radius = rear.magnitude * .65f;
            var center = model.BayOrigin.position + rear * .5f;
            center += up * (Vector3.Dot(model.LeafL.position - center, up) + .12f * radius);
            Project(order, prefab, center, Quaternion.LookRotation(rear, up), radius, model.Detail);
        }

        // 固定产线远景和超过本帧模型预算的产线只画进度环。
        internal void Project(in WorkOrder order, UnitAppearance prefab, Vector3 center, Quaternion rotation,
            float radius, UnitDetail detail)
        {
            if (radius <= 0 || detail == UnitDetail.Symbol) return;
            visible.Add((order, detail == UnitDetail.Lod2 ? null : prefab, center, rotation, radius));
        }

        // RenderMesh 提交后无法撤回。等待观战相机开始绘制，允许暂停切队在此之前撤销整批指令。
        internal void Schedule(Camera camera, SpectatorDisplay current)
        {
            if (!camera || visible.Count == 0) return;
            pending = camera;
            display = current;
            RenderPipelineManager.beginCameraRendering += Draw;
        }

        private void Withdraw()
        {
            if (ReferenceEquals(pending, null)) return;
            RenderPipelineManager.beginCameraRendering -= Draw;
            pending = null;
        }

        private void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (camera != pending) return;
            Withdraw();
            if (!material)
            {
                material = new Material(Resources.Load<Shader>("CanalProduction")) { hideFlags = HideFlags.HideAndDontSave };
                disc = new Mesh { name = "Production ring", hideFlags = HideFlags.HideAndDontSave };
                disc.vertices = new[] { new Vector3(-1,0,-1), new Vector3(-1,0,1), new Vector3(1,0,1), new Vector3(1,0,-1) };
                disc.triangles = new[] { 0,1,2,0,2,3 };
            }
            var render = new RenderParams(material)
            {
                camera = camera, matProps = properties, shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, lightProbeUsage = LightProbeUsage.Off
            };
            int remaining = 12;
            foreach (var (order, product, center, rotation, radius) in visible)
            {
                var point = camera.WorldToViewportPoint(center);
                if (point.z <= 0 || point.x < -.1f || point.x > 1.1f || point.y < -.1f || point.y > 1.1f) continue;
                var token = order.ExitBlocked ? PaletteToken.AlertDanger :
                    order.Status == WorkStatus.Paused ? PaletteToken.EnergyAccent : display.Tint(order.SeatIndex);
                properties.SetColor(Tint, Palette.GetColor(token));
                float progress = Mathf.Clamp01(order.Progress);
                var root = Matrix4x4.TRS(center, rotation, Vector3.one * radius);
                properties.SetVector(Scan, new Vector4(progress, 0, 0, 1));
                Graphics.RenderMesh(render, disc, 0, root);
                if (!product || remaining <= 0) continue;
                remaining--;
                var bounds = product.VisualBounds;
                float scale = 1.56f / Mathf.Max(.01f, Mathf.Max(bounds.size.x, bounds.size.z));
                var origin = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                var frame = root * Matrix4x4.Translate(Vector3.up * .06f) * Matrix4x4.Scale(Vector3.one * scale) *
                    Matrix4x4.Translate(-origin) * product.transform.worldToLocalMatrix;
                var axis = rotation * Vector3.up;
                properties.SetVector(ScanAxis, axis);
                properties.SetVector(Scan, new Vector4(progress, Vector3.Dot(center, axis) + .06f * radius,
                    1 / Mathf.Max(.01f, bounds.size.y * radius * scale), 0));
                // 只借用静态分件。不开启预制体的灯光、特效、描边、阴影或运动脚本。
                foreach (var part in product.Details)
                {
                    if (!part.Filter || !part.Simplified) continue;
                    var matrix = frame * part.Filter.transform.localToWorldMatrix;
                    for (int i = 0; i < part.Simplified.subMeshCount; i++)
                        Graphics.RenderMesh(render, part.Simplified, i, matrix);
                }
            }
        }

        internal void Dispose()
        {
            Clear();
            Release(disc);
            Release(material);
            static void Release(Object value)
            {
                if (!value) return;
                if (Application.isPlaying) Object.Destroy(value);
                else Object.DestroyImmediate(value);
            }
        }
    }
}
