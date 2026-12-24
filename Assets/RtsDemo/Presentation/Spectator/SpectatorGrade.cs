using System;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RtsDemo.Presentation
{
    public static class SpectatorGrade
    {
        // Volume.profile clones the scene asset. Comparisons never change the authored default.
        public static void Select(Volume volume, TonemappingMode mode)
        {
            if (mode is not (TonemappingMode.AgX or TonemappingMode.Neutral or TonemappingMode.ACES))
                throw new ArgumentOutOfRangeException(nameof(mode));
            if (!volume.profile.TryGet<Tonemapping>(out var tone))
                throw new InvalidOperationException("观战配置缺少色调映射。");
            tone.mode.Override(mode);
        }
    }
}
