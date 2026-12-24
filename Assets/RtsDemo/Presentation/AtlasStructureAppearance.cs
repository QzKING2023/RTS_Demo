using System;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 每个实例保留共用的分件、席位配色和三档网格。
    public abstract class AtlasStructureAppearance : UnitAppearance
    {
        [Serializable]
        public struct Slide
        {
            public Transform Part;
            public Vector3 Rest;
            public Slide(Transform part) { Part = part; Rest = part.localPosition; }
            public void Offset(Vector3 delta) => Part.localPosition = Rest + delta;
        }

        public Transform Foundation, Upper;
        public int SiteCells;
        public float StudyRadius => SiteCells * (2f / 3f);

        private static readonly int Damage = Shader.PropertyToID("_Damage");
        private static readonly int PassageMin = Shader.PropertyToID("_PassageMin");
        private static readonly int PassageMax = Shader.PropertyToID("_PassageMax");
        private Bounds? passage;
        private Vector2 damage;
        private MaterialPropertyBlock block;

        // 起降、失视和拆除时外观实例随建筑回收。只在已经授权显示的部署实例上装配一次。
        private bool fitted;

        internal void FitSkirt(ref MapBlueprintBlob map, float2 position, ushort id, float radius, bool water)
        {
            if (fitted || radius <= 0) return;
            fitted = true;
            var box = BuildingGrid.At(id, position, map.CellSize);
            if (!BuildingGrid.TryFoundation(ref map, box, id, out var range, out _) || range.y <= range.x) return;
            // 局部底面为 -1。向下多埋入两厘米，跨岸浮台还要补偿模型的水线偏移。
            float depth = (range.y - range.x + .02f) / radius + (water ? AtlasBuildingStudy.WaterOffset(this) : 0);
            var skirt = new GameObject("Foundation skirt") { layer = gameObject.layer };
            skirt.transform.SetParent(transform, false);
            skirt.transform.localScale = new Vector3(1.92f, depth, 1.92f);
            skirt.transform.localPosition = Vector3.down * (1 + depth * .5f);
            skirt.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var renderer = skirt.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Foundation.GetComponent<Renderer>().sharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Array.Resize(ref SeatRegions, SeatRegions.Length + 1);
            SeatRegions[^1] = renderer;
        }

        protected sealed override void OnMotion(UnitMotion motion)
        {
            var normal = motion.GroundNormal == default ? Vector3.up : motion.GroundNormal;
            Foundation.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
            Foundation.localPosition = normal * (1 - normal.y);
            Upper.localPosition = Vector3.down * (.009f * motion.Hit + .083f * motion.Death);
            Upper.localRotation = Quaternion.Euler(0, 0, 3 * motion.Death);
            Articulate(motion);
            var next = new Vector2(motion.Hit, motion.Death);
            if (next == damage) return;
            damage = next;
            block ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(block);
                block.SetVector(Damage, damage);
                region.SetPropertyBlock(block);
            }
        }

        protected abstract void Articulate(UnitMotion motion);

        // 某些墙板与地基共用网格，无法单独旋转。实际出厂时只剖开当前可见车体占用的部分。
        internal virtual void SetPassage(Bounds? opening)
        {
            if (opening.Equals(passage)) return;
            passage = opening;
            var bounds = opening.GetValueOrDefault();
            var min = bounds.min;
            block ??= new MaterialPropertyBlock();
            foreach (var region in SeatRegions)
            {
                region.GetPropertyBlock(block);
                // 通用母厂的地基单独承载整条装配台、门槛和坡板，通行框不能切穿车道。
                bool cut = opening.HasValue && !(this is UniversalFactoryAppearance && region.transform == Foundation);
                block.SetVector(PassageMin, new Vector4(min.x, min.y, min.z, cut ? 1 : 0));
                block.SetVector(PassageMax, bounds.max);
                region.SetPropertyBlock(block);
            }
        }

        public virtual void PreviewCycle(float amount) { }
    }
}
