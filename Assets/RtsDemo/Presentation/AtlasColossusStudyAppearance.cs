using System;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 造型预览与实战共用炮架、舱门和履带。实战分件只跟随已观察到的事件。
    public sealed class AtlasColossusStudyAppearance : UnitAppearance
    {
        public enum Study { Operation, Formation, Assembly, Launch, Sealed }

        [Serializable]
        public struct Mount
        {
            public Transform Ring, Trunnion, Slide, OtherSlide;
            public Vector3 Rest, OtherRest;
            public Transform[] Muzzles;
        }

        public readonly struct Aim
        {
            public readonly float Yaw, Elevation, Recoil, OtherRecoil;

            public Aim(float yaw, float elevation, float recoil = 0, float otherRecoil = 0)
            {
                Yaw = yaw;
                Elevation = elevation;
                Recoil = Mathf.Clamp01(recoil);
                OtherRecoil = Mathf.Clamp01(otherRecoil);
            }
        }

        public struct PoseInput
        {
            public Aim FL, FR, RL, RR, LeftAA, RightAA;
            // Distances in world units. Positive yaw turns right in Unity.
            public float Travel, TurnRadians, Door, Roof, Trolley, Tool;
            public bool Sealed;
        }

        public string DesignVersion, FinishVersion;
        public float StudyRadius, Height;
        public Mount FrontLeft, FrontRight, RearLeft, RearRight, LeftAA, RightAA;
        public Transform Ramp, Hatch, LeafL, LeafR, Crane, ToolL, ToolR, WristL, WristR;
        public Vector3 LeftClosed, RightClosed, Parked;
        public Transform Ground, Wreck, BayOrigin, Exit, Crown;
        public Transform[] Sockets;
        public MeshFilter[] Tracks;
        LinkMotion[] belts;
        static readonly int ColossusState = Shader.PropertyToID("_RtsColossusState");
        MaterialPropertyBlock lightBlock;
        string[] partNames;
        Vector4[] lastLights;
        bool lightsIdle;

        public void Place(Vector3 sole, float heading)
        {
            transform.localScale = Vector3.one * StudyRadius;
            transform.SetPositionAndRotation(sole + Vector3.up * StudyRadius, Quaternion.Euler(0, heading, 0));
        }

        // Artist's demonstration only. Phase can be paused or sampled in any order.
        public static PoseInput Sample(float phase, Study study, float amplitude = 1)
        {
            float t = Mathf.Clamp01(phase);
            float m = Mathf.Clamp01(amplitude);
            float cycle = 2 * Mathf.PI * t;
            float sine = Mathf.Sin(cycle);
            float swing = Mathf.Sin(2 * cycle);
            float Lift(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
            float Kick(float offset)
            {
                // Five volleys over the twelve-second showcase. All three bores share a slide.
                float u = Mathf.Repeat(t * 5 - offset, 1);
                return u < .032f ? u / .032f : 1 - Mathf.SmoothStep(0, 1, (u - .032f) / .138f);
            }

            float AutoKick(float offset)
            {
                float u = Mathf.Repeat(t * 15 - offset, 1);
                return m * (u < .07f ? u / .07f : 1 - Mathf.SmoothStep(0, 1, (u - .07f) / .25f));
            }

            var p = new PoseInput
            {
                FL = new Aim(18 + m * sine * 32, 9 + 5 * m * swing, m * Kick(.06f)),
                FR = new Aim(-9 - m * sine * 25, 5 - 6 * m * sine, m * Kick(.48f)),
                RL = new Aim(116 + m * sine * 49, 12 - 4 * m * sine, m * Kick(.24f)),
                RR = new Aim(-77 + m * swing * 31, 8 + 6 * m * sine, m * Kick(.69f)),
                LeftAA = new Aim(47 + 111 * m * swing, 38 + 25 * m * sine, AutoKick(0), AutoKick(.5f)),
                RightAA = new Aim(-111 - 110 * m * swing, 36 - 24 * m * sine, AutoKick(.25f), AutoKick(.75f)),
                Travel = study == Study.Formation ? m * t * 60 * ColossusBelt.Pitch : 0,
                TurnRadians = study == Study.Formation ? .34f * m * sine : 0
            };
            if (study == Study.Sealed)
            {
                p.Sealed = true;
                return p;
            }
            if (study == Study.Formation) return p;
            if (study == Study.Assembly)
            {
                p.Roof = 1;
                p.Tool = m * (.65f - .33f * swing);
                p.Trolley = .5f - .45f * m * sine;
                return p;
            }
            if (study == Study.Launch)
            {
                p.Roof = p.Door = 1;
                p.Trolley = .75f;
                return p;
            }
            p.Roof = Lift(.02f, .13f) - Lift(.83f, .95f);
            p.Trolley = (.5f - .45f * Mathf.Cos(3 * cycle)) * p.Roof;
            p.Tool = m * (Lift(.13f,.22f) - Lift(.30f,.398f)) * (.69f - .31f * Mathf.Sin(5 * cycle));
            p.Door = Lift(.4f, .52f) - Lift(.79f, .93f);
            return p;
        }

        public void Preview(float phase, UnitDetail detail, Study study = Study.Operation, float amplitude = 1)
        {
            Apply(Sample(phase, study, amplitude), detail);
        }

        protected override void OnMotion(UnitMotion motion)
        {
            var input = new PoseInput { Sealed = motion.TransportPose || motion.Death > 0 };
            if (motion.Battlefield)
            {
                input.Travel = motion.Travel;
                input.TurnRadians = motion.TurnRadians;
                if (!input.Sealed)
                {
                    input.Door = motion.BayDoor;
                    input.Roof = motion.BayRoof;
                    input.Trolley = motion.BayTrolley;
                    input.Tool = motion.BayTool;
                }
                input.FL = Turret(0);
                input.FR = Turret(1);
                input.RL = Turret(2);
                input.RR = Turret(3);
                input.LeftAA = Turret(4);
                input.RightAA = Turret(5);
            }
            Apply(input, Detail == UnitDetail.Legacy ? UnitDetail.Lod0 : Detail);
            ApplyLights(input, motion.Battlefield ? motion.Hit : 0);

            Aim Turret(int index)
            {
                var state = motion.Mount(index);
                bool antiAir = index >= 4;
                bool active = state.Tracking || state.Fire > 0;
                float yaw = !active && index is 2 or 3 ? 180 : state.AimDegrees;
                bool second = antiAir && (state.ShotNumber & 1) == 0;
                return new Aim(yaw, active ? antiAir ? 38 : 8 : 0, second ? 0 : state.Fire, second ? state.Fire : 0);
            }
        }

        // 只沿用可见的后坐和受击动作。车间、舱门和生产进度都不参与灯光计算。
        void ApplyLights(PoseInput p, float hit)
        {
            if (p.Sealed) p = default;
            float left = Mathf.Max(p.LeftAA.Recoil, p.LeftAA.OtherRecoil);
            float right = Mathf.Max(p.RightAA.Recoil, p.RightAA.OtherRecoil);
            float front = Mathf.Max(p.FL.Recoil, p.FR.Recoil);
            float rear = Mathf.Max(p.RL.Recoil, p.RR.Recoil);
            float pulse = Mathf.Max(Mathf.Clamp01(hit), Mathf.Max(Mathf.Max(front, rear), Mathf.Max(left, right)));
            if (lightsIdle && pulse == 0) return;
            lightsIdle = pulse == 0;
            lightBlock ??= new MaterialPropertyBlock();
            partNames ??= Array.ConvertAll(SeatRegions, part => part.name);
            lastLights ??= new Vector4[SeatRegions.Length];
            for (int i = 0; i < SeatRegions.Length; i++)
            {
                float flash = partNames[i] switch
                {
                    "BoreFL" => p.FL.Recoil,
                    "BoreFR" => p.FR.Recoil,
                    "BoreRL" => p.RL.Recoil,
                    "BoreRR" => p.RR.Recoil,
                    "RingFL" or "PitchFL" => .35f * p.FL.Recoil,
                    "RingFR" or "PitchFR" => .35f * p.FR.Recoil,
                    "RingRL" or "PitchRL" => .35f * p.RL.Recoil,
                    "RingRR" or "PitchRR" => .35f * p.RR.Recoil,
                    "AutoL1" => p.LeftAA.Recoil,
                    "AutoL2" => p.LeftAA.OtherRecoil,
                    "AutoR1" => p.RightAA.Recoil,
                    "AutoR2" => p.RightAA.OtherRecoil,
                    "AAL" or "FlakL" => .35f * left,
                    "AAR" or "FlakR" => .35f * right,
                    _ => 0
                };
                // 受击只照亮车体与动力舱，炮架保留各自的后坐反光。
                float impact = partNames[i] switch { "Hull" => hit, "Plant" => .65f * hit, _ => 0 };
                var state = new Vector4(1, pulse, flash, impact);
                if (lastLights[i].Equals(state)) continue;
                var part = SeatRegions[i];
                part.GetPropertyBlock(lightBlock);
                lightBlock.SetVector(ColossusState, state);
                part.SetPropertyBlock(lightBlock);
                lastLights[i] = state;
            }
        }

        public override Transform Muzzle(int mountIndex, uint shotId)
        {
            var mount = mountIndex switch
            {
                0 => FrontLeft, 1 => FrontRight, 2 => RearLeft, 3 => RearRight,
                4 => LeftAA, 5 => RightAA, _ => default
            };
            if (mount.Muzzles == null || mount.Muzzles.Length == 0) return null;
            // 主炮的三枚弹体连续编号，防空炮同一炮位的两管交替。
            uint index = mountIndex < 4 ? shotId : Motion.Mount(mountIndex).ShotNumber;
            return mount.Muzzles[index == 0 ? 0 : (int)((index - 1) % (uint)mount.Muzzles.Length)];
        }

        public void Apply(in PoseInput p, UnitDetail detail)
        {
            if (detail is not (UnitDetail.Lod0 or UnitDetail.Lod1 or UnitDetail.Lod2))
                throw new ArgumentOutOfRangeException(nameof(detail));
            SetDetail(detail);

            var aft = new Aim(180, 0);
            SetMount(FrontLeft, p.Sealed ? default : p.FL);
            SetMount(FrontRight, p.Sealed ? default : p.FR);
            SetMount(RearLeft, p.Sealed ? aft : p.RL);
            SetMount(RearRight, p.Sealed ? aft : p.RR);
            SetMount(LeftAA, p.Sealed ? default : p.LeftAA);
            SetMount(RightAA, p.Sealed ? default : p.RightAA);

            float door = p.Sealed ? 0 : Mathf.Clamp01(p.Door);
            float lid = p.Sealed ? 0 : Mathf.Clamp01(p.Roof);
            float tool = p.Sealed || door > 0 ? 0 : Mathf.Clamp01(p.Tool);
            float carriage = p.Sealed ? 0 : Mathf.Clamp01(p.Trolley);
            Ramp.localRotation = Quaternion.AngleAxis(-100.5f * Mathf.SmoothStep(0, 1, door / .82f), Vector3.right);
            Hatch.localRotation = Quaternion.AngleAxis(-90 * Mathf.SmoothStep(0, 1, (door - .26f) / .74f), Vector3.right);
            LeafL.localPosition = LeftClosed + Vector3.right * (.866f * lid / StudyRadius);
            LeafR.localPosition = RightClosed - Vector3.right * (.866f * lid / StudyRadius);
            Crane.localPosition = Parked + Vector3.back * (1.46f * carriage / StudyRadius);
            ToolL.localRotation = Quaternion.AngleAxis(56 * tool, Vector3.forward);
            ToolR.localRotation = Quaternion.AngleAxis(-56 * tool, Vector3.forward);
            WristL.localRotation = Quaternion.AngleAxis(28 * tool, Vector3.forward);
            WristR.localRotation = Quaternion.AngleAxis(-28 * tool, Vector3.forward);

            if (detail == UnitDetail.Lod2) return;
            if (belts == null)
            {
                if (p.Travel == 0 && p.TurnRadians == 0) return;
                belts = new LinkMotion[Tracks.Length];
                for (int i = 0; i < belts.Length; i++)
                    belts[i] = new LinkMotion(Tracks[i], StudyRadius);
            }
            for (int i = 0; i < belts.Length; i++)
                belts[i].Travel(p.Travel + ((i & 1) == 0 ? -3.02f : 3.02f) * p.TurnRadians);
        }

        void SetMount(Mount mount, Aim aim)
        {
            bool twin = mount.OtherSlide != null;
            float angle = twin ? Mathf.Clamp(aim.Elevation, 0, 65) : Mathf.Clamp(aim.Elevation, -3, 17);
            mount.Ring.localRotation = Quaternion.AngleAxis(aim.Yaw, Vector3.up);
            mount.Trunnion.localRotation = Quaternion.AngleAxis(-angle, Vector3.right);
            float stroke = (twin ? .05f : .135f) / StudyRadius;
            mount.Slide.localPosition = mount.Rest + Vector3.back * (stroke * aim.Recoil);
            if (twin) mount.OtherSlide.localPosition = mount.OtherRest + Vector3.back * (stroke * aim.OtherRecoil);
        }

        protected override void BeforeDetailChange() => ReleaseBelts();
        void OnDestroy() => ReleaseBelts();

        void ReleaseBelts()
        {
            if (belts == null) return;
            foreach (var belt in belts) belt?.Release();
            belts = null;
        }

        // Each independently indexed shoe moves rigidly along two straights and two arcs.
        // The original, shared FBX is never modified. Rigid normals follow each link.
        sealed class LinkMotion
        {
            readonly MeshFilter filter;
            readonly Mesh source, display;
            readonly Vector3[] vertices, normals, displaced, tilted;
            readonly int[] links;
            readonly Vector3[] home = new Vector3[ColossusBelt.Count];
            readonly float[] start = new float[ColossusBelt.Count];
            readonly Matrix4x4[] poses = new Matrix4x4[ColossusBelt.Count];
            readonly float radius;
            float priorDistance = float.NaN;

            public LinkMotion(MeshFilter filter, float radius)
            {
                this.filter = filter;
                this.radius = radius;
                source = filter.sharedMesh;
                var channel = source.uv3;
                if (channel.Length != source.vertexCount)
                    throw new InvalidOperationException("Lost track indices on " + source.name);
                vertices = source.vertices;
                normals = source.normals;
                displaced = new Vector3[vertices.Length];
                tilted = new Vector3[vertices.Length];
                links = new int[channel.Length];
                for (int i = 0; i < channel.Length; i++)
                {
                    links[i] = Mathf.FloorToInt(channel[i].x * 64);
                    if ((uint)links[i] >= ColossusBelt.Count)
                        throw new InvalidOperationException("Invalid track index on " + source.name);
                }
                for (int i = 0; i < home.Length; i++)
                    ColossusBelt.At(i, 0, radius, out home[i], out start[i]);
                display = Instantiate(source);
                display.name = source.name + " (animated study)";
                display.hideFlags = HideFlags.HideAndDontSave;
                display.MarkDynamic();
                filter.sharedMesh = display;
            }

            public void Travel(float distance)
            {
                if (distance == priorDistance) return;
                priorDistance = distance;
                // All shoes have identical geometry. Use one pitch to avoid accumulating rotations.
                float phase = Mathf.Repeat(distance, ColossusBelt.Pitch);
                for (int i = 0; i < poses.Length; i++)
                {
                    ColossusBelt.At(i, phase, radius, out var center, out float angle);
                    var rot = Quaternion.AngleAxis(angle - start[i], Vector3.right);
                    poses[i] = Matrix4x4.TRS(center - rot * home[i], rot, Vector3.one);
                }
                for (int i = 0; i < vertices.Length; i++)
                {
                    var pose = poses[links[i]];
                    displaced[i] = pose.MultiplyPoint3x4(vertices[i]);
                    tilted[i] = pose.MultiplyVector(normals[i]);
                }
                display.vertices = displaced;
                display.normals = tilted;
                display.RecalculateBounds();
            }

            public void Release()
            {
                if (filter && filter.sharedMesh == display) filter.sharedMesh = source;
                if (!display) return;
                if (Application.isPlaying) Destroy(display);
                else DestroyImmediate(display);
            }
        }

        // Geometry contract shared with ArtSource/Atlas/Batch4/layout.py in world units.
        static class ColossusBelt
        {
            public const int Count = 44;
            const float Straight = 4.08f, Radius = .575f;
            const float Perimeter = 2 * Straight + 2 * Mathf.PI * Radius;
            public const float Pitch = Perimeter / Count;

            public static void At(int index, float travel, float scale, out Vector3 center, out float degrees)
            {
                float u = Mathf.Repeat(index * Pitch + travel, Perimeter);
                float a, y, z;
                if (u <= Straight) { a = 0; y = u - Straight / 2; z = -.623f; }
                else if (u <= Straight + Mathf.PI * Radius)
                {
                    a = (u - Straight) / Radius;
                    y = Straight / 2 + Radius * Mathf.Sin(a);
                    z = -.623f + Radius * (1 - Mathf.Cos(a));
                }
                else if (u <= 2 * Straight + Mathf.PI * Radius)
                {
                    a = Mathf.PI;
                    y = Straight / 2 - (u - Straight - Mathf.PI * Radius);
                    z = -.623f + 2 * Radius;
                }
                else
                {
                    a = Mathf.PI + (u - 2 * Straight - Mathf.PI * Radius) / Radius;
                    y = -Straight / 2 + Radius * Mathf.Sin(a);
                    z = -.623f + Radius * (1 - Mathf.Cos(a));
                }
                center = new Vector3(0, z / scale, -y / scale);
                degrees = a * Mathf.Rad2Deg;
            }
        }
    }
}
