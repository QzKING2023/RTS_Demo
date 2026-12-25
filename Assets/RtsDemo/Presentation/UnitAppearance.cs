using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public enum UnitDetail : byte { Legacy, Lod0, Lod1, Lod2, Symbol }

    public struct MountMotion
    {
        public uint ShotTick, ShotNumber;
        public float AimDegrees, Fire;
        public bool Tracking;
    }

    public struct UnitMotion
    {
        public uint Tick, ShotTick, HitTick, ShotNumber;
        public float Time, Speed, Acceleration, Travel, Turn, AimDegrees, Fire, Hit, Death;
        public Vector3 GroundNormal;
        public bool Battlefield, Tracking, Missile, Working, Offline, RadarPaused, TransportPose, ShieldActive;
        public bool ColossusMountsIndependent;
        public float Deployment, TurnRadians;
        public float BayRoof, BayDoor, BayTrolley, BayTool;
        public float BayShutter, BayTransfer, BayLower, TransportLanding;
        public float CarrierArmLift, CarrierArmReach, CarrierArmTool, CarrierRunwayProgress;
        public byte CarrierDeckActivity;
        public float StrategicAperture;
        public uint MissileNumber;
        public FixedList128Bytes<MountMotion> Additional;

        public readonly MountMotion Mount(int index) => index == 0 ? new MountMotion
        {
            ShotTick = ShotTick, ShotNumber = ShotNumber, AimDegrees = AimDegrees, Fire = Fire, Tracking = Tracking
        } : index > 0 && index <= Additional.Length ? Additional[index - 1] : default;
    }

    // The prefab owns all meshes, materials and pivots. Author +Z forward, with the
    // committed body center at the origin and one local unit per chassis radius.
    [DisallowMultipleComponent]
    public class UnitAppearance : MonoBehaviour
    {
        public ushort UnitId;
        public Bounds VisualBounds;
        public Renderer[] SeatRegions = Array.Empty<Renderer>();
        public Transform EffectOrigin;
        public Transform[] MovingParts = Array.Empty<Transform>();
        public float MotionAmplitude;

        [Serializable]
        public class DetailPart
        {
            public MeshFilter Filter;
            public Mesh Simplified, Silhouette;
            public bool OmitSilhouette;
            [NonSerialized] internal Mesh Original;
            [NonSerialized] internal bool HiddenByDetail;
        }

        public DetailPart[] Details = Array.Empty<DetailPart>();
        public UnitDetail Detail { get; private set; }

        internal bool HasDetails
        {
            get
            {
                bool visible = false;
                foreach (var part in Details)
                {
                    if (part?.Filter == null || part.Filter.sharedMesh == null || part.Simplified == null ||
                        (!part.OmitSilhouette && part.Silhouette == null)) return false;
                    visible |= !part.OmitSilhouette;
                }
                return visible;
            }
        }

        internal void SetDetail(UnitDetail next)
        {
            if (Detail == next) return;
            BeforeDetailChange();
            foreach (var part in Details)
            {
                part.Original ??= part.Filter.sharedMesh;
                if (part.OmitSilhouette)
                {
                    var renderer = part.Filter.GetComponent<Renderer>();
                    // 仅记录这次切换实际隐藏的分件。已关闭的挂件不能因阵亡后拉近镜头而复现。
                    part.HiddenByDetail = next == UnitDetail.Lod2 && renderer.enabled;
                    renderer.enabled = next != UnitDetail.Lod2;
                }
                part.Filter.sharedMesh = next switch
                {
                    UnitDetail.Lod1 => part.Simplified,
                    UnitDetail.Lod2 => part.OmitSilhouette ? part.Simplified : part.Silhouette,
                    _ => part.Original
                };
            }
            Detail = next;
        }

        protected virtual void BeforeDetailChange() { }

        public UnitMotion Motion { get; private set; }

        public void Pose(UnitMotion motion)
        {
            Motion = motion;
            OnMotion(motion);
            if (!Instanced && this is (LinebackerAppearance or AtlasVehicleAppearance or AtlasMobileStudyAppearance
                or AtlasAircraftStudyAppearance or AtlasVesselStudyAppearance { UnitId: not 114 }))
                ApplyDamage(motion);
        }

        internal bool Instanced { get; private set; }

        internal void SetInstanced(bool value)
        {
            if (Instanced == value) return;
            // 地基裙边按地形生成，不属于预制体网格，始终由原渲染器绘制。
            var skirt = (this as AtlasStructureAppearance)?.Skirt;
            foreach (var part in SeatRegions)
                if (part != skirt) part.forceRenderingOff = value;
            Instanced = value;
        }

        private static readonly int Damage = Shader.PropertyToID("_Damage");
        private static readonly int ArmyFlagsId = Shader.PropertyToID("_RtsArmyFlags");
        internal Vector4 ArmyLighting => new(UnitId == 111 && this is LinebackerAppearance ? 1 : 0, 1, 0, 0);
        private Vector4 damage;
        private bool damageApplied;

        private void ApplyDamage(UnitMotion motion)
        {
            var flags = ArmyLighting;
            var tank = flags.x > 0 ? this as LinebackerAppearance : null;
            var next = new Vector4(motion.Hit, motion.Death, flags.x, tank ? motion.Fire : 0);
            if (damageApplied && damage == next) return;
            damageApplied = true;
            damage = next;
            properties ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(properties);
                next.w = tank ? tank.Flash(region.transform) : 0;
                properties.SetVector(ArmyFlagsId, flags);
                properties.SetVector(Damage, next);
                region.SetPropertyBlock(properties);
            }
        }

        internal void ResetArmyModel()
        {
            // 关节按绝对姿态驱动。在失活时复位，避免下次启用前仍指向旧炮口或工作姿势。
            if (this is AtlasColossusStudyAppearance giant)
            {
                giant.Apply(default, UnitDetail.Lod0);
                giant.ResetLights();
            }
            else
            {
                if (this is AtlasStructureAppearance structure) structure.ResetStructure();
                OnMotion(new UnitMotion { Battlefield = true });
            }
            if (this is AtlasVesselStudyAppearance vessel) vessel.ResetCutterLights();
            SetInstanced(false);
            SetCasting(false);
            SetDetail(UnitDetail.Legacy);
            foreach (var region in SeatRegions) region.SetPropertyBlock(null);
            damageApplied = false;
            damage = construction = lastTint = lastVisual = default;
            lastLampBoost = 0;
            properties = null;
            Motion = default;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
        }

        // 一次齐射可从同一炮位的不同炮口发出。没有已制作的挂点时使用仿真发射坐标。
        public virtual Transform Muzzle(int mountIndex, uint shotId) => mountIndex == 0 ? EffectOrigin : null;

        // Absolute local poses also support a paused view and editor scrubbing.
        protected virtual void OnMotion(UnitMotion motion)
        {
            if (motion.Death > 0) gameObject.SetActive(false);
            if (MovingParts.Length > 0)
            {
                MovingParts[0].localRotation = Quaternion.Euler(0, 0, -motion.Turn * MotionAmplitude * 90);
                MovingParts[0].localPosition = new Vector3(0, motion.Hit, -motion.Fire) * MotionAmplitude;
            }
        }

        // 保留原有资源路径，实战和美术预览共用同一份预制体。后续试做模型仍须明确接入。
        public static IEnumerable<UnitAppearance> LoadDefaults()
        {
            foreach (var model in LoadFolder("UnitAppearances")) yield return model;
            foreach (var model in LoadStudies())
                if (model.UnitId is 102 or 104 or 105 or >= 114 and <= 175)
                    yield return model;
        }

        public static IEnumerable<UnitAppearance> LoadStudies() => LoadFolder("UnitArtStudies");

        private static IEnumerable<UnitAppearance> LoadFolder(string folder)
        {
            foreach (var prefab in Resources.LoadAll<GameObject>(folder))
                if (prefab.TryGetComponent<UnitAppearance>(out var appearance))
                    yield return appearance;
        }

        private static readonly int SeatColor = Shader.PropertyToID("_SeatColor");
        private static readonly int VisualParams = Shader.PropertyToID("_VisualParams");
        private MaterialPropertyBlock properties;
        private Vector4 lastTint, lastVisual;
        private static readonly int LampBoost = Shader.PropertyToID("_RtsLampBoost");
        private float lastLampBoost;
        private Renderer[] shadowParts;
        private bool casting;

        private static readonly int Construction = Shader.PropertyToID("_RtsConstruction");
        private Vector4 construction;

        internal void SetConstruction(Vector4 plane)
        {
            if (construction.Equals(plane)) return;
            construction = plane;
            properties ??= new MaterialPropertyBlock();
            foreach (var part in SeatRegions)
            {
                part.GetPropertyBlock(properties);
                properties.SetVector(Construction, plane);
                part.SetPropertyBlock(properties);
            }
        }

        internal void SetCasting(bool enabled)
        {
            if (casting == enabled && shadowParts != null) return;
            shadowParts ??= GetComponentsInChildren<MeshRenderer>(true);
            var skirt = (this as AtlasStructureAppearance)?.Skirt;
            foreach (var part in shadowParts)
                if (part && part != skirt && part.sharedMaterial && part.sharedMaterial.shader.name == "RtsDemo/Linebacker")
                    part.shadowCastingMode = enabled ? UnityEngine.Rendering.ShadowCastingMode.On :
                        UnityEngine.Rendering.ShadowCastingMode.Off;
            casting = enabled;
        }

        public void SetColors(Vector4 tint, Vector4 visual, float lampBoost = 0)
        {
            if (properties != null && lastTint == tint && lastVisual == visual && lastLampBoost == lampBoost) return;
            lastLampBoost = lampBoost;
            lastTint = tint;
            lastVisual = visual;
            properties ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(properties);
                properties.SetVector(SeatColor, tint);
                properties.SetVector(VisualParams, visual);
                properties.SetFloat(LampBoost, lampBoost);
                if (this is AtlasStructureAppearance) properties.SetVector(ArmyFlagsId, ArmyLighting);
                region.SetPropertyBlock(properties);
            }
        }
    }
}
