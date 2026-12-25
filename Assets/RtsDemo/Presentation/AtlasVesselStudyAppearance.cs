using System;
using System.Collections.Generic;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 舰艇的基准面是水线，潜艇的基准面是艇身轴线。
    public sealed class AtlasVesselStudyAppearance : UnitAppearance
    {
        [Serializable]
        public struct Gesture
        {
            public Transform Part;
            public Vector3 Rest, Rotation, Offset;
        }

        public string ModelName, DesignVersion, FinishVersion;
        public int Tier;
        public float StudyRadius, Height, Length, Beam, Draft, Datum, Depth;
        public int ParkedAircraft;
        public float ParkScale;
        public Transform Bow, Stern, Center, Keel, Wreck, BridgeEye, Approach, Stop, Launch;
        public Transform[] Sockets;
        public Gesture[] Gestures;
        private string[] parts;
        private List<Transform>[] ports;

        // 驱逐舰留主武器给反潜，各级航母以防空为主，战列舰以舰炮为主。
        private int Gun => UnitId == 119 ? 0 : 1;
        private int AirDefense => UnitId switch { 143 or 144 => 0, 119 => 1, _ => 2 };
        private int Missile => UnitId == 142 ? 3 : 1;

        private void BindPorts()
        {
            if (ports != null) return;
            parts = Array.ConvertAll(Gestures, g => g.Part.name);
            ports = new List<Transform>[4];
            foreach (var socket in Sockets)
            {
                string key = socket.name;
                int slot = key switch
                {
                    _ when key.StartsWith("Tube.", StringComparison.Ordinal) => 0,
                    _ when key.Contains("Muzzle") => Gun,
                    _ when key.StartsWith("AA.", StringComparison.Ordinal) ||
                        key.StartsWith("Guard", StringComparison.Ordinal) ||
                        key.StartsWith("Point", StringComparison.Ordinal) => AirDefense,
                    _ when key.StartsWith("VLS.", StringComparison.Ordinal) ||
                        key.StartsWith("Support.", StringComparison.Ordinal) => Missile,
                    _ => -1
                };
                if (slot >= 0) (ports[slot] ??= new List<Transform>()).Add(socket);
            }
        }

        public override Transform Muzzle(int mountIndex, uint shotId)
        {
            BindPorts();
            if ((uint)mountIndex >= (uint)ports.Length || ports[mountIndex] == null) return null;
            var group = ports[mountIndex];
            var number = Motion.Mount(mountIndex).ShotNumber;
            return group[number == 0 ? 0 : (int)((number - 1) % (uint)group.Count)];
        }

        // One absolute control along the reviewed joint path, including recoil and the carrier arms.
        public void Preview(float stroke, UnitDetail detail)
        {
            if (detail is not (UnitDetail.Lod0 or UnitDetail.Lod1 or UnitDetail.Lod2))
                throw new ArgumentOutOfRangeException(nameof(detail));
            SetDetail(detail);
            Pose(new UnitMotion { Time = Mathf.Clamp01(stroke), GroundNormal = Vector3.up });
        }

        protected override void OnMotion(UnitMotion motion)
        {
            if (UnitId == 114)
            {
                CutterLights = SampleCutterLights(motion);
                if (!Instanced) ApplyCutterLights(CutterLights);
            }
            if (motion.Battlefield)
            {
                BattlePose(motion);
                return;
            }
            float t = Mathf.Clamp01(motion.Time);
            foreach (var g in Gestures)
                g.Part.SetLocalPositionAndRotation(g.Rest + g.Offset * t, Quaternion.Euler(g.Rotation * t));
        }

        private static readonly int CutterState = Shader.PropertyToID("_RtsCutterState");
        private MaterialPropertyBlock cutterBlock;
        private string[] cutterParts;
        private Vector4 lastCutterState;

        internal Vector4 CutterLights { get; private set; }

        internal void ResetCutterLights()
        {
            cutterParts = null;
            CutterLights = lastCutterState = default;
        }

        private Vector4 SampleCutterLights(UnitMotion motion)
        {
            // 舰尾发射管与弹道共用同一个出口。正负号标记舷侧，受击可与发射同时发生。
            float gun = motion.Mount(Gun).Fire;
            float aa = motion.Mount(AirDefense).Fire;
            var tube = motion.Fire > 0 ? Muzzle(0, 0) : null;
            float launch = tube ? Mathf.Sign(tube.localPosition.x) * motion.Fire : 0;
            return new Vector4(motion.Hit, launch, gun, aa);
        }

        internal static Vector4 Reflection(string part, Vector4 state)
        {
            float flash = part switch
            {
                "Barrel" => state.z,
                "Slide" => .6f * state.z,
                "Main" => .3f * state.z,
                "AAElev" => state.w,
                "AA" => .35f * state.w,
                _ => 0
            };
            return part == "Hull" ? new Vector4(1, state.x, 0, state.y) : new Vector4(1, 0, flash, 0);
        }

        private void ApplyCutterLights(Vector4 state)
        {
            if (cutterParts != null && lastCutterState == state) return;
            lastCutterState = state;
            cutterBlock ??= new MaterialPropertyBlock();
            cutterParts ??= Array.ConvertAll(SeatRegions, region => region.name);
            for (int i = 0; i < SeatRegions.Length; ++i)
            {
                var part = SeatRegions[i];
                part.GetPropertyBlock(cutterBlock);
                cutterBlock.SetVector(CutterState, Reflection(cutterParts[i], state));
                part.SetPropertyBlock(cutterBlock);
            }
        }

        private void BattlePose(UnitMotion motion)
        {
            BindPorts();
            var guns = motion.Mount(Gun);
            var defense = motion.Mount(AirDefense);
            var missiles = motion.Mount(Missile);
            EffectOrigin = Muzzle(0, 0);
            for (int i = 0; i < Gestures.Length; ++i)
            {
                var g = Gestures[i];
                string part = parts[i];
                float drive = 0;
                Vector3 rotation = g.Rotation;
                switch (part)
                {
                    case "JetC": case "JetL": case "JetR":
                        drive = motion.Travel / StudyRadius;
                        break;
                    case "Rudder":
                        drive = motion.Turn;
                        break;
                    case "PlaneL": case "PlaneR":
                        drive = motion.Speed * .4f;
                        break;
                    case "ShutterL": case "ShutterR":
                        drive = motion.Fire;
                        break;
                    case "Radar":
                        drive = motion.Offline || motion.RadarPaused ? 0 : motion.Time;
                        break;
                    case "Main": case "Fore": case "Upper": case "Optic":
                    case "MountA": case "MountB": case "MountY":
                        float angle = part == "MountY" ? Mathf.DeltaAngle(180, guns.AimDegrees) : guns.AimDegrees;
                        float limit = part switch { "MountB" => 107, "MountA" or "MountY" => 119, _ => 180 };
                        rotation = Vector3.up * Mathf.Clamp(angle, -limit, limit);
                        drive = guns.Tracking || guns.Fire > 0 ? 1 : 0;
                        break;
                    case "Slide": case "MainPitch": case "ForePitch": case "UpperPitch":
                    case "MountAPitch": case "MountBPitch": case "MountYPitch":
                        drive = guns.Tracking || guns.Fire > 0 ? 1 : 0;
                        break;
                    case "Barrel": case "MainRecoil": case "ForeRecoil": case "UpperRecoil":
                    case "MountASlide": case "MountBSlide": case "MountYSlide":
                        drive = guns.Fire;
                        break;
                    case "AA": case "GuardL": case "GuardR": case "PointFore": case "PointAft":
                        // 各舰的防空炮口都沿模型局部 -Z 安装。
                        rotation = Vector3.up * Mathf.DeltaAngle(180, defense.AimDegrees);
                        drive = defense.Tracking || defense.Fire > 0 ? 1 : 0;
                        break;
                    case "AAElev": case "AAPitch": case "GuardLPitch": case "GuardRPitch":
                    case "PointForePitch": case "PointAftPitch":
                        drive = defense.Tracking || defense.Fire > 0 ? .85f + .15f * defense.Fire : 0;
                        break;
                    case "AftBayL": case "AftBayR":
                        drive = missiles.Fire;
                        break;
                    case "BayL1": case "BayL2": case "BayL3": case "BayR1": case "BayR2": case "BayR3":
                        var launch = Muzzle(Missile, 0);
                        if (missiles.Fire > 0 && launch && launch.name.EndsWith(part.Substring(3), StringComparison.Ordinal))
                        {
                            rotation = Vector3.forward * (part[3] == 'L' ? 85 : -85);
                            drive = missiles.Fire;
                        }
                        break;
                    case "ServiceL": case "ServiceR":
                        drive = motion.CarrierArmLift;
                        break;
                    case "ServiceLSlew": case "ServiceRSlew":
                    case "ServiceLLift": case "ServiceRLift":
                    case "ServiceLElbow": case "ServiceRElbow":
                        drive = motion.CarrierArmReach;
                        break;
                    case "ServiceLWrist": case "ServiceRWrist":
                        drive = motion.CarrierArmTool;
                        break;
                    case "Hatch":
                        drive = Mathf.Clamp01(motion.StrategicAperture);
                        break;
                }
                g.Part.SetLocalPositionAndRotation(g.Rest + g.Offset * drive, Quaternion.Euler(rotation * drive));
            }
        }

        public void Place(Vector3 surface, float heading = 0)
        {
            transform.localScale = Vector3.one * StudyRadius;
            transform.SetPositionAndRotation(surface - Vector3.up * (Depth + Datum * StudyRadius),
                Quaternion.Euler(0, heading, 0));
        }

        // Deck-only display. The aircraft prefab and its independent flight scale stay unchanged.
        public void Embark(AtlasAircraftStudyAppearance aircraft, UnitDetail detail, float transit = 0)
        {
            if (!Stop || !Approach || !Launch || ParkedAircraft == 0 || aircraft.UnitId != ParkedAircraft)
                throw new ArgumentException("Aircraft does not match this deck.");
            aircraft.Preview(0, detail, 0);
            float radius = aircraft.StudyRadius * ParkScale;
            var target = Vector3.Lerp(Stop.position, Launch.position, Mathf.Clamp01(transit));
            float clearance = Mathf.Approximately(transit, 0) ? .022f : .040f;
            aircraft.transform.localScale = Vector3.one * radius;
            aircraft.transform.SetPositionAndRotation(target + Vector3.up * (radius + clearance),
                Quaternion.LookRotation(Launch.position - Approach.position, Vector3.up));
        }

        public void PositionOnDeck(AtlasAircraftStudyAppearance aircraft, UnitDetail detail, float transit, bool landing = false)
        {
            if (aircraft == null || !Stop || !Approach || !Launch || ParkScale <= 0 ||
                aircraft.UnitId is 129 or 133 or 139)
                throw new ArgumentException("Aircraft cannot be positioned on this deck.");
            aircraft.Preview(0, detail, 0);
            float clamped = Mathf.Clamp01(transit);
            Vector3 start = landing ? Approach.position : Stop.position;
            Vector3 end = landing ? Stop.position : Launch.position;
            var target = Vector3.Lerp(start, end, clamped);
            float radius = aircraft.StudyRadius * ParkScale;
            float clearance = Mathf.Approximately(clamped, 0f) && !landing ? .022f : .040f;
            aircraft.transform.localScale = Vector3.one * radius;
            aircraft.transform.SetPositionAndRotation(target + Vector3.up * (radius + clearance),
                Quaternion.LookRotation(Launch.position - Approach.position, Vector3.up));
        }
    }
}
