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

        // Both matrices project the same rectangle at the focus distance. Normalize
        // perspective w to 1 there so each row interpolates in the same units.
        internal static Matrix4x4 Projection(float size, float aspect, float distance,
            float near, float far, float blend)
        {
            float fov = 2 * Mathf.Atan(size / distance) * Mathf.Rad2Deg;
            var perspective = Matrix4x4.Perspective(fov, aspect, near, far);
            var orthographic = Matrix4x4.Ortho(-size * aspect, size * aspect, -size, size, near, far);
            var result = new Matrix4x4();
            for (int i = 0; i < 4; i++)
                result.SetRow(i, Vector4.Lerp(perspective.GetRow(i) / distance, orthographic.GetRow(i), blend));
            return result;
        }

        public static float ComputeIconWorldScale(float orthoSize, int viewportHeightPx, float targetPixels) =>
            2f * orthoSize * targetPixels / Mathf.Max(1, viewportHeightPx);

        internal static float ProjectHalfExtent(Vector3 extent, Vector3 axis) =>
            extent.x * Mathf.Abs(axis.x) + extent.y * Mathf.Abs(axis.y) + extent.z * Mathf.Abs(axis.z);
    }
}
