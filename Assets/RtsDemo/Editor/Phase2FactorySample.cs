using System;
using RtsDemo.Presentation;
using UnityEngine;

namespace RtsDemo.Editor
{
    // 取景方固定相机、设置外露挂件，并在同一 SpectatorDaylight 作用域内切换新旧受光。
    public static class Phase2FactorySample
    {
        public static void Apply(UniversalFactoryAppearance factory, UnitDetail detail, float pixels,
            Daylight daylight, byte seat, UnitMotion pose, bool silhouette = false, bool openGate = false)
        {
            if (daylight < Daylight.Dawn || daylight > Daylight.Night)
                throw new ArgumentOutOfRangeException(nameof(daylight));
            if (seat >= 8) throw new ArgumentOutOfRangeException(nameof(seat));

            Phase2ShadowCapture.ApplyModel(factory, detail, silhouette ? 0 : pixels);
            var ink = silhouette ? Vector2.zero : StrategicZoomController.OutlineFor(detail, pixels);
            float boost = silhouette ? 0 : SpectatorDaylight.LampBoost(daylight == Daylight.Night,
                true, Mathf.Max(pose.Fire, pose.Hit));
            factory.SetColors(UnitSeatColor.FromSeat(seat).Value, new Vector4(1, 0, ink.x, ink.y), boost);
            factory.Pose(pose);
            // 与实战顺序一致，吊钩在改装动作之后避让出口。
            Phase2ShadowCapture.OpenGate(factory, openGate);
            var block = new MaterialPropertyBlock();
            foreach (var part in factory.SeatRegions)
            {
                part.GetPropertyBlock(block);
                block.SetFloat("_RtsFactorySilhouette", silhouette ? 1 : 0);
                part.SetPropertyBlock(block);
            }
        }
    }
}
