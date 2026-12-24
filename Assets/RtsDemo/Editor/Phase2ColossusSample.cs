using System;
using RtsDemo.Presentation;
using UnityEngine;

namespace RtsDemo.Editor
{
    // 取景方固定机位与车身落点，在同一 SpectatorDaylight 作用域内切换新旧受光。
    public static class Phase2ColossusSample
    {
        public static void Apply(AtlasColossusStudyAppearance unit, UnitDetail detail, float pixels,
            Daylight daylight, byte seat, UnitMotion pose, bool silhouette = false)
        {
            if (!unit || unit.UnitId != 122)
                throw new ArgumentException("样板仅适用于实验级巨像（122）。", nameof(unit));
            if (daylight < Daylight.Dawn || daylight > Daylight.Night)
                throw new ArgumentOutOfRangeException(nameof(daylight));
            if (seat >= 8) throw new ArgumentOutOfRangeException(nameof(seat));

            Phase2ShadowCapture.ApplyModel(unit, detail, silhouette ? 0 : pixels);
            var ink = silhouette ? Vector2.zero : StrategicZoomController.OutlineFor(detail, pixels);
            float boost = SpectatorDaylight.LampBoost(!silhouette && daylight == Daylight.Night,
                false, Mathf.Max(pose.Fire, pose.Hit));
            unit.SetColors(UnitSeatColor.FromSeat(seat).Value, new Vector4(1, 0, ink.x, ink.y), boost);
            unit.Pose(pose);
            var block = new MaterialPropertyBlock();
            foreach (var part in unit.SeatRegions)
            {
                part.GetPropertyBlock(block);
                block.SetFloat("_RtsColossusSilhouette", silhouette ? 1 : 0);
                part.SetPropertyBlock(block);
            }
        }
    }
}
