using UnityEngine;

namespace RtsDemo.Presentation
{
    public static class StrategicZoomMath
    {
        public const float MaxZoom = 1f;
        public const float MinZoom = .15f;
        public const float BlendStartZoom = .62f;
        public const float BlendEndZoom = .46f;
        public const float DiegeticBadgeThreshold = .42f;
        public const float DefaultFramingMargin = .5f;

        public static (float World25DAlpha, float TacticalIconAlpha, bool DiegeticBadgesVisible)
            ComputeWeights(float zoomPercent)
        {
            if (zoomPercent >= BlendStartZoom)
                return (1f, 0f, true);
            if (zoomPercent <= BlendEndZoom)
                return (0f, 1f, zoomPercent > DiegeticBadgeThreshold);

            float iconAlpha = Mathf.Clamp01((BlendStartZoom - zoomPercent) / (BlendStartZoom - BlendEndZoom));
            return (1f - iconAlpha, iconAlpha, true);
        }

        // Camera basis vectors are unit length. Projecting the AABB extents gives the exact corner extrema.
        public static float ComputeFitOrthographicSize(Bounds battlefield, Vector3 cameraRight, Vector3 cameraUp,
            float aspect, float margin = DefaultFramingMargin)
        {
            float halfWidth = ProjectHalfExtent(battlefield.extents, cameraRight);
            float halfHeight = ProjectHalfExtent(battlefield.extents, cameraUp);
            return Mathf.Max((halfWidth + margin) / aspect, halfHeight + margin);
        }

        public static float ComputeOrthographicSize(float zoomPercent, float fitSize) =>
            fitSize * MinZoom / Mathf.Clamp(zoomPercent, MinZoom, MaxZoom);

        public static Vector3 ClampFocusPoint(Vector3 focus, float zoomPercent, Bounds battlefield,
            Vector3 cameraRight, Vector3 cameraUp, float aspect, float orthoSize)
        {
            Vector3 center = battlefield.center;
            if (zoomPercent <= MinZoom)
                return center;

            Vector3 delta = focus - center;
            float xLimit = Mathf.Max(0f, ProjectHalfExtent(battlefield.extents, cameraRight) - orthoSize * aspect);
            float yLimit = Mathf.Max(0f, ProjectHalfExtent(battlefield.extents, cameraUp) - orthoSize);
            float x = Mathf.Clamp(Vector3.Dot(delta, cameraRight), -xLimit, xLimit);
            float y = Mathf.Clamp(Vector3.Dot(delta, cameraUp), -yLimit, yLimit);
            return center + cameraRight * x + cameraUp * y;
        }

        public static float ComputeIconWorldScale(float orthoSize, int viewportHeightPx, float targetPixels) =>
            2f * orthoSize * targetPixels / Mathf.Max(1, viewportHeightPx);

        internal static float ProjectHalfExtent(Vector3 extent, Vector3 axis) =>
            extent.x * Mathf.Abs(axis.x) + extent.y * Mathf.Abs(axis.y) + extent.z * Mathf.Abs(axis.z);
    }
}
