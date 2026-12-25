using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 只保留当前画面有权使用的施工订单和两端。光束不入场景、不跨帧续播。
    internal sealed class CanalConstruction
    {
        private readonly EconomyVisualMeshLibrary meshes;
        private readonly Camera camera;
        internal readonly CanalProduction Production = new();
        private readonly Dictionary<uint, (uint SiteId, byte SeatIndex, WorkStatus Status, float Progress)> orders = new();
        private readonly Dictionary<uint, ConstructionOutput> paid = new();
        private readonly Dictionary<uint, (uint Order, Vector3 Center, float Radius)> planes = new();
        private readonly Dictionary<uint, Vector3> tools = new();

        internal CanalConstruction(EconomyVisualMeshLibrary meshes, Camera camera)
        {
            this.meshes = meshes;
            this.camera = camera;
        }

        internal void Begin(EntityManager manager, Entity match, int team, uint tick)
        {
            orders.Clear();
            paid.Clear();
            planes.Clear();
            tools.Clear();
            Production.Clear();
            if (match == Entity.Null || !manager.HasBuffer<ConstructionOutput>(match)) return;
            int seats = 0;
            foreach (var seat in manager.GetBuffer<SeatState>(match, true))
                if (team < 0 || team == seat.TeamIndex) seats |= 1 << seat.SeatIndex;
            // 工程兵可能仍指向已结束的施工订单。保留其类型，避免按维修等其他任务播放动作。
            bool finished = manager.GetComponentData<MatchState>(match).Finished;
            foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
            {
                if (order.SeatIndex >= 32 || (seats & (1 << order.SeatIndex)) == 0) continue;
                if (order.Kind == WorkKind.Construction)
                    orders[order.Id] = (order.SiteId, order.SeatIndex, order.Status, order.Progress);
                else if (!finished) Production.Admit(order);
            }
            if (finished) return;
            foreach (var sample in manager.GetBuffer<ConstructionOutput>(match, true))
            {
                // 结算时的所有者和当前订单均须授权，随后还要验证本帧两端都可见。
                if (sample.Tick != tick || sample.Power <= 0 || team >= 0 && sample.TeamIndex != team ||
                    !orders.TryGetValue(sample.OrderId, out var order) || order.Status != WorkStatus.Active ||
                    order.SeatIndex != sample.SeatIndex || order.SiteId != sample.SiteId) continue;
                paid[sample.EngineerId] = sample;
            }
        }

        internal Vector4 Site(UnitAppearance model, uint id, byte seat, uint orderId, bool authorized)
        {
            var bounds = model.VisualBounds;
            float height = Mathf.Max(.01f, bounds.size.y * model.transform.lossyScale.y);
            if (!authorized || !orders.TryGetValue(orderId, out var order) ||
                order.Status > WorkStatus.Paused || order.SiteId != id || order.SeatIndex != seat)
                return new Vector4(0, 1 / height, 2, 0);

            var point = model.transform.TransformPoint(bounds.center);
            point.y += (Mathf.Clamp01(order.Progress) - .5f) * height;
            planes[id] = (orderId, point, .36f * Mathf.Min(bounds.size.x, bounds.size.z) * model.transform.lossyScale.x);
            return new Vector4(point.y, 1 / height, 1, 0);
        }

        internal bool Working(uint id, byte seat, WorkAssignment work)
        {
            if (work.WreckId != 0 || !orders.ContainsKey(work.OrderId))
                return work.WreckId != 0 || work.OrderId != 0;
            return paid.TryGetValue(id, out var sample) && sample.SeatIndex == seat && sample.OrderId == work.OrderId;
        }

        internal void Tool(uint id, UnitAppearance model, WorkAssignment work)
        {
            if (work.WreckId != 0 || !paid.TryGetValue(id, out var sample) || sample.OrderId != work.OrderId) return;
            var origin = model is EngineerAppearance engineer ? engineer.Tool : model.EffectOrigin;
            tools[id] = origin ? origin.position : model.transform.position;
        }

        internal bool TryBeam(uint engineer, out Vector3 start, out Vector3 end)
        {
            end = default;
            if (!tools.TryGetValue(engineer, out start) || !paid.TryGetValue(engineer, out var sample) ||
                !planes.TryGetValue(sample.SiteId, out var plane) || plane.Order != sample.OrderId) return false;
            // 落点放在工程兵这一侧，避免光束和焊点全部埋在实体内部。
            var offset = start - plane.Center;
            offset.y = 0;
            end = plane.Center + offset.normalized * plane.Radius;
            return true;
        }

        internal void Draw(SpectatorDisplay display)
        {
            Production.Schedule(camera, display);
            if (!camera || meshes == null) return;
            var projection = camera.projectionMatrix;
            foreach (var sample in paid.Values)
            {
                if (!TryBeam(sample.EngineerId, out var start, out var end)) continue;
                float depth = Mathf.Max(camera.nearClipPlane, camera.WorldToViewportPoint(end).z);
                float pixel = 2 * (projection.m33 - projection.m32 * depth) /
                    (projection.m11 * Mathf.Max(1, camera.pixelHeight));
                float width = Mathf.Clamp(pixel, .026f, .09f) * Mathf.Lerp(1, 2, Mathf.Clamp01(sample.Power / 10));
                meshes.DrawStrip(camera, start, end, width * 2, .44f, display.Tint(sample.SeatIndex));
                meshes.DrawStrip(camera, start, end, width, 1, PaletteToken.EnergyAccent);
                var side = camera.transform.right * width * 1.7f;
                meshes.DrawStrip(camera, end - side, end + side, width * 2, 1, PaletteToken.UiTextPrimary);
            }
        }
    }
}
