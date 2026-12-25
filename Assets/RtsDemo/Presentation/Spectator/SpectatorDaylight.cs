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
        static readonly int SkyLight = Shader.PropertyToID("_RtsSkyLight");
        static readonly int SkySource = Shader.PropertyToID("_RtsSkySource");
        readonly Vector4 originalLight, originalSource;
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

        public SpectatorDaylight(Light light, Daylight preset, MapPreset? map = null)
        {
            sun = light;
            scene = SceneManager.GetActiveScene();
            rotation = sun.transform.rotation;
            temperature = sun.colorTemperature;
            intensity = sun.intensity;
            ambient = RenderSettings.ambientLight;
            grade = Shader.GetGlobalVector(Grade);
            originalLight = Shader.GetGlobalVector(SkyLight);
            originalSource = Shader.GetGlobalVector(SkySource);
            originalLegacy = Shader.GetGlobalFloat(LegacyLight);
            var (pitch, yaw, kelvin, power, tint, fogLimit, cloudThreshold) = preset switch
            {
                Daylight.Dawn => (21, -62, 4300, 1.02f, Palette.DawnTint, .56f, .39f),
                Daylight.Noon => (50, -30, 5600, 1.25f, Palette.NoonTint, .36f, .54f),
                Daylight.Afternoon => (37, 32, 4850, 1.12f, Palette.AfternoonTint, .43f, .46f),
                Daylight.Dusk => (15, 65, 3500, .86f, Palette.DuskTint, .50f, .42f),
                Daylight.Night => (34, 128, 9800, .56f, Palette.NightTint, .24f, .58f),
                _ => throw new ArgumentOutOfRangeException(nameof(preset))
            };
            sun.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            sun.colorTemperature = kelvin;
            sun.intensity = power;
            RenderSettings.ambientLight = preset == Daylight.Night
                ? Palette.NightAmbient : ambient * tint;
            Shader.SetGlobalVector(Grade, tint);
            if (MapPresetSpec.UsesCompetitiveEnvironment(map))
            {
                Vector4 direction = -sun.transform.forward;
                direction.w = fogLimit;
                Vector4 source = BattlefieldRenderer.Geometry.Tint(
                    preset == Daylight.Night ? PaletteToken.CoastHaze : PaletteToken.CoastSun);
                if (preset == Daylight.Night) source *= 1.25f;
                source.w = cloudThreshold;
                Shader.SetGlobalVector(SkyLight, direction);
                Shader.SetGlobalVector(SkySource, source);
            }
            else
            {
                Shader.SetGlobalVector(SkyLight, Vector4.zero);
                Shader.SetGlobalVector(SkySource, Vector4.zero);
            }
            UseLegacyUnitLight = false;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Grade, grade);
            Shader.SetGlobalVector(SkyLight, originalLight);
            Shader.SetGlobalVector(SkySource, originalSource);
            Shader.SetGlobalFloat(LegacyLight, originalLegacy);
            if (scene == SceneManager.GetActiveScene()) RenderSettings.ambientLight = ambient;
            if (!sun) return;
            sun.transform.rotation = rotation;
            sun.colorTemperature = temperature;
            sun.intensity = intensity;
        }
    }
}
