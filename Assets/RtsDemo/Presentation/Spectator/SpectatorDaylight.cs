using System;
using RtsDemo.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RtsDemo.Presentation
{
    public enum Daylight { MapDefault, Dawn, Noon, Afternoon, Dusk, Night }

    // All values are presentation inputs. The simulation receives neither the preset nor a clock.
    public sealed class SpectatorDaylight : IDisposable
    {
        static readonly int Grade = Shader.PropertyToID("_RtsDaylight");
        static readonly int LegacyLight = Shader.PropertyToID("_RtsLegacyUnitLight");
        readonly float originalLegacy;

        public bool UseLegacyUnitLight
        {
            get => Shader.GetGlobalFloat(LegacyLight) > .5f;
            set => Shader.SetGlobalFloat(LegacyLight, value ? 1f : 0f);
        }
        readonly Light sun;
        readonly Scene scene;
        readonly Quaternion rotation;
        readonly float temperature, intensity;
        readonly Color ambient;
        readonly Vector4 grade;

        public static Daylight Resolve(MapPreset map, Daylight selected) => selected != Daylight.MapDefault
            ? selected : map switch
            {
                MapPreset.CanisFjord => Daylight.Dawn,
                MapPreset.IsisCaldera => Daylight.Afternoon,
                MapPreset.SetonsIsthmus => Daylight.Dusk,
                _ => Daylight.Noon
            };

        public static float LampBoost(bool night, bool structure, float flash) =>
            night ? (structure ? 1.25f : .65f) + 2.4f * Mathf.Clamp01(flash) : 0;

        public SpectatorDaylight(Light light, Daylight preset)
        {
            sun = light;
            scene = SceneManager.GetActiveScene();
            rotation = sun.transform.rotation;
            temperature = sun.colorTemperature;
            intensity = sun.intensity;
            ambient = RenderSettings.ambientLight;
            grade = Shader.GetGlobalVector(Grade);
            originalLegacy = Shader.GetGlobalFloat(LegacyLight);
            var (pitch, yaw, kelvin, power, tint) = preset switch
            {
                Daylight.Dawn => (21, -62, 4300, 1.02f, Palette.DawnTint),
                Daylight.Noon => (50, -30, 5600, 1.25f, Palette.NoonTint),
                Daylight.Afternoon => (37, 32, 4850, 1.12f, Palette.AfternoonTint),
                Daylight.Dusk => (15, 65, 3500, .86f, Palette.DuskTint),
                Daylight.Night => (34, 128, 9800, .56f, Palette.NightTint),
                _ => throw new ArgumentOutOfRangeException(nameof(preset))
            };
            sun.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            sun.colorTemperature = kelvin;
            sun.intensity = power;
            RenderSettings.ambientLight = preset == Daylight.Night
                ? Palette.NightAmbient : ambient * tint;
            Shader.SetGlobalVector(Grade, tint);
            UseLegacyUnitLight = false;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Grade, grade);
            Shader.SetGlobalFloat(LegacyLight, originalLegacy);
            if (scene == SceneManager.GetActiveScene()) RenderSettings.ambientLight = ambient;
            if (!sun) return;
            sun.transform.rotation = rotation;
            sun.colorTemperature = temperature;
            sun.intensity = intensity;
        }
    }
}
