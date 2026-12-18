using System;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // Independent shipyard review only. The datum is the waterline for a ship, the hull axis for a sub.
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
            float t = Mathf.Clamp01(motion.Time);
            foreach (var g in Gestures)
                g.Part.SetLocalPositionAndRotation(g.Rest + g.Offset * t, Quaternion.Euler(g.Rotation * t));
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
    }
}
