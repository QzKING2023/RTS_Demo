using System;
using RtsDemo.Presentation;
using UnityEngine;

namespace RtsDemo.Editor
{
    // 仅设置独立样板实例。取景方持有相机和 SpectatorDaylight，以便原位切换新旧受光。
    public static class Phase2TankSample
    {
        public static void Apply(LinebackerAppearance tank, UnitDetail detail, float pixels,
            Daylight daylight, byte seat, UnitMotion pose, bool silhouette = false)
        {
            if (daylight == Daylight.MapDefault) throw new ArgumentException("请先解析地图天光。", nameof(daylight));
            if (seat >= 8) throw new ArgumentOutOfRangeException(nameof(seat));
            Phase2ShadowCapture.ApplyModel(tank, detail, pixels);
            var ink = silhouette ? Vector2.zero : StrategicZoomController.OutlineFor(detail, pixels);
            float boost = SpectatorDaylight.LampBoost(daylight == Daylight.Night, false, Mathf.Max(pose.Fire, pose.Hit));
            tank.SetColors(UnitSeatColor.FromSeat(seat).Value, new Vector4(1, 0, ink.x, ink.y), boost);
            tank.Pose(pose);
            var block = new MaterialPropertyBlock();
            foreach (var part in tank.SeatRegions)
            {
                part.GetPropertyBlock(block);
                block.SetFloat("_RtsTankSilhouette", silhouette ? 1 : 0);
                part.SetPropertyBlock(block);
            }
        }
    }
}
