using System;
using RtsDemo.Presentation;
using UnityEngine;

namespace RtsDemo.Editor
{
    // 取景方固定机位与水面，在同一 SpectatorDaylight 作用域内切换新旧受光。
    public static class Phase2DestroyerSample
    {
        public static void Apply(AtlasVesselStudyAppearance ship, UnitDetail detail, float pixels,
            Daylight daylight, byte seat, UnitMotion pose, bool silhouette = false)
        {
            if (!ship || ship.UnitId != 114)
                throw new ArgumentException("样板仅适用于 T1 轻型驱逐舰（114）。", nameof(ship));
            if (daylight < Daylight.Dawn || daylight > Daylight.Night)
                throw new ArgumentOutOfRangeException(nameof(daylight));
            if (seat >= 8) throw new ArgumentOutOfRangeException(nameof(seat));

            Phase2ShadowCapture.ApplyModel(ship, detail, silhouette ? 0 : pixels);
            var ink = silhouette ? Vector2.zero : StrategicZoomController.OutlineFor(detail, pixels);
            float boost = SpectatorDaylight.LampBoost(!silhouette && daylight == Daylight.Night,
                false, Mathf.Max(pose.Fire, pose.Hit));
            ship.SetColors(UnitSeatColor.FromSeat(seat).Value, new Vector4(1, 0, ink.x, ink.y), boost);
            ship.Pose(pose);
            var block = new MaterialPropertyBlock();
            foreach (var part in ship.SeatRegions)
            {
                part.GetPropertyBlock(block);
                block.SetFloat("_RtsCutterSilhouette", silhouette ? 1 : 0);
                part.SetPropertyBlock(block);
            }
        }
    }
}
