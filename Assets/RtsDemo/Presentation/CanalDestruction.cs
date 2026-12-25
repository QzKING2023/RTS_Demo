using RtsDemo.Core;
using RtsDemo.Units;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 只移动最后一次显示的实例。分件始终归原模型所有，失视、回收或切队时随它一起释放。
    internal sealed class CanalDestruction
    {
        internal const int Duration = 54, Brief = 6, Limit = 12;
        internal static bool Staged(ushort type) => UnitGeometryCatalog.TryGet(type, out var geometry)
            && geometry.Destruction == DestructionKind.Staged;

        internal static Quaternion Tilt(bool ship, float fall = 1, float shock = 0) =>
            Quaternion.Euler(-3 * shock + (ship ? 7 : 4) * fall, 0, (ship ? 32 : 13) * fall);

        readonly struct Module
        {
            readonly Transform part;
            readonly Vector3 position;
            readonly Quaternion rotation;

            public Module(Transform part)
            {
                this.part = part;
                position = part ? part.position : default;
                rotation = part ? part.rotation : default;
            }

            public void Throw(float t, Vector3 outward, float scale)
            {
                if (!part || t <= 0) return;
                if (t >= 1) { part.gameObject.SetActive(false); return; }
                part.SetPositionAndRotation(position + scale * (outward * (.95f * t) +
                    Vector3.up * (t * (1.9f - 2.7f * t))),
                    Quaternion.AngleAxis(220 * t, Vector3.Cross(outward, Vector3.up)) * rotation);
            }
        }

        readonly Module left, right;
        readonly Vector3 origin;
        readonly Quaternion heading;
        readonly float drop;
        readonly bool ship;
        readonly int duration;

        internal CanalDestruction(UnitAppearance model, in CombatEvent death, float? bedHeight = null)
        {
            duration = death.DeathTicks;
            origin = new Vector3(death.Point.x, model.transform.position.y, death.Point.z);
            heading = Quaternion.Euler(0, death.Pose.HeadingRadians * Mathf.Rad2Deg, 0);
            model.transform.SetPositionAndRotation(origin, heading);
            model.SetCasting(false);
            model.SetColors(Palette.ToFloat4(Palette.GetColor(PaletteToken.WreckageNeutral)), new Vector4(1, 0, 0, 0));
            if (model is AtlasColossusStudyAppearance giant)
            {
                drop = giant.Height * .23f;
                if (duration == Brief) return;
                left = new Module(giant.FrontLeft.Ring);
                right = new Module(giant.RearRight.Ring);
            }
            else if (model is AtlasVesselStudyAppearance vessel)
            {
                ship = true;
                drop = bedHeight.HasValue ? Mathf.Max(0, origin.y - bedHeight.Value) : vessel.Height + vessel.Beam * .4f;
                if (duration == Brief) return;
                var (a, b) = model.UnitId switch
                {
                    119 => ("MountA", "MountY"),
                    142 => ("Fore", "GuardR"),
                    143 => ("PointFore", "Radar"),
                    _ => ("ServiceL", "ServiceR")
                };
                foreach (var joint in vessel.Gestures)
                {
                    if (joint.Part.name == a) left = new Module(joint.Part);
                    if (joint.Part.name == b) right = new Module(joint.Part);
                }
            }
        }

        internal bool Draw(UnitAppearance model, float ticks)
        {
            float t = ticks / duration;
            if (t >= 1) return false;
            // 受冲击后两侧先后脱落，船体侧倾下沉，陆上巨像向一侧塌落。绝对时间避免暂停时累积位移。
            float shock = duration == Brief ? 0 : Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 5));
            float fall = duration == Brief ? t : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.34f, 1, t));
            model.transform.SetPositionAndRotation(origin - Vector3.up * (drop * fall),
                heading * Tilt(ship, fall, shock));
            var side = heading * Vector3.right;
            left.Throw((t - .13f) / .42f, -side, model.transform.localScale.x);
            right.Throw((t - .28f) / .42f, side, model.transform.localScale.x);
            return true;
        }
    }
}
