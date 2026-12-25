using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 预览与实战共用分件装配，实例不回写建筑身份、占地或生产状态。
    public sealed class AtlasBuildingStudy
    {
        public enum CoreForm { Base, Fortress, Radar }
        public enum Site { Ground, Water, Flight }

        public AtlasStructureAppearance Model { get; }
        internal AtlasStructureAppearance Prefab { get; }
        internal int PartCount { get; }
        public Site Location { get; }
        internal CoreForm Form { get; }
        public int Tier { get; }
        public float HeightOffset => Location switch
        {
            Site.Water => WaterOffset(Model) * Model.StudyRadius,
            Site.Flight => 3.033f,
            _ => 0
        };

        internal static float WaterOffset(AtlasStructureAppearance model) =>
            model is AtlasDefenseAppearance tower && tower.Waterline
                ? -(1 + tower.Waterline.localPosition.y) : UnitGeometryCatalog.FloatOffset;

        private readonly Transform turntable;
        private readonly float spin;
        private readonly bool work;

        public AtlasBuildingStudy(ushort id, int tier = 0, FactoryModuleKind module = FactoryModuleKind.Land,
            CoreForm form = CoreForm.Base, Site site = Site.Ground) : this(id, tier, module, form, site, null) { }

        internal AtlasBuildingStudy(ushort id, int tier, FactoryModuleKind module,
            CoreForm form, Site site, AtlasStructureAppearance source)
        {
            Form = form;
            int fixedTier = id switch
            {
                >= 145 and <= 159 => AtlasDefenseAppearance.FixedTier(id),
                >= 160 and <= 167 => AtlasStrategicAppearance.FixedTier(id),
                109 => 1, 170 => 2, 171 or 174 => 3, _ => 0
            };
            Tier = tier != 0 ? tier : fixedTier != 0 ? fixedTier : 1;
            if (Tier is < 1 or > 3 || fixedTier != 0 && Tier != fixedTier)
                throw new ArgumentOutOfRangeException(nameof(tier));
            bool marine = AtlasDefenseAppearance.IsMarine(id);
            if (id is >= 160 and <= 167 && site != Site.Ground ||
                marine && site != Site.Water || site == Site.Water && id == 107 || site == Site.Flight && id is not (175 or 108))
                throw new ArgumentException("Unsupported site for " + id);
            if (form != CoreForm.Base && id != 175 || module != FactoryModuleKind.Land && id != 108)
                throw new ArgumentException("Unsupported equipment for " + id);

            string path = id switch
            {
                107 or 108 or 109 => "UnitAppearances/" + id,
                172 or 173 when Tier > 1 => $"AtlasVariants/{id}-{Tier}",
                >= 145 and <= 167 or >= 170 and <= 175 => "UnitArtStudies/" + id,
                _ => throw new ArgumentOutOfRangeException(nameof(id))
            };
            var prefab = source != null && !((id is 172 or 173) && Tier > 1)
                ? source.gameObject : Resources.Load<GameObject>(path);
            var library = Resources.Load<AtlasRefitLibrary>("AtlasRefit");
            if (!prefab || !library) throw new InvalidOperationException("Missing Atlas study resources for " + path);
            Location = site;
            bool flying = site == Site.Flight;
            work = !flying && form == CoreForm.Base;
            Prefab = prefab.GetComponent<AtlasStructureAppearance>();
            Model = UnityEngine.Object.Instantiate(Prefab);
            Transform Fit(string name) => library.Mount(Model, name);
            switch (Model)
            {
                case MassExtractorAppearance:
                    if (Tier >= 2) Fit("MineLift");
                    if (Tier >= 3) Fit("MineCrown");
                    break;
                case UniversalFactoryAppearance factory:
                    factory.SetConfiguration(module, (TechTier)Tier);
                    if (flying)
                    {
                        factory.Rail.Part.gameObject.SetActive(false);
                        Fit("DockHull");
                    }
                    break;
                case CoreBaseAppearance core:
                    if (Tier >= 2) Fit("BridgeWings");
                    if (Tier >= 3) Fit("BridgeFins");
                    if (flying) Fit("CoreHull");
                    if (flying || form != CoreForm.Base) core.Mast.Part.gameObject.SetActive(false);
                    if (form != CoreForm.Base)
                    {
                        core.WestDoor.Part.gameObject.SetActive(false);
                        core.EastDoor.Part.gameObject.SetActive(false);
                        Fit("SealedBay");
                        if (form == CoreForm.Fortress)
                        {
                            Fit("Bastion");
                            turntable = Fit("Keep");
                            core.EffectOrigin = turntable.Find("Crest");
                            spin = 18;
                        }
                        else
                        {
                            Fit("Aerial");
                            turntable = Fit(flying ? "Parked" : "Scanner");
                            spin = 42;
                        }
                    }
                    break;
            }
            if (flying)
                Model.Foundation.GetComponent<Renderer>().enabled = false; // Keep its whole child hierarchy.
            if (site == Site.Water && !marine)
                Fit("Float").localPosition += Vector3.down * .2965f;
            PartCount = Model.Details.Length;
            var bounds = Model.VisualBounds;
            // The coarse silhouettes can be slightly taller than the bevelled close-up meshes.
            // At rest all authored axes align and the intact instance has unit scale.
            foreach (var part in Model.Details)
            {
                var filter = part.Filter;
                part.Original = filter.sharedMesh;
                if (!filter.gameObject.activeInHierarchy || !filter.GetComponent<Renderer>().enabled) continue;
                Include(filter.sharedMesh);
                Include(part.Simplified);
                Include(part.Silhouette);

                void Include(Mesh mesh)
                {
                    var box = mesh.bounds;
                    box.center += filter.transform.position;
                    bounds.Encapsulate(box);
                }
            }
            Model.VisualBounds = bounds;
        }

        internal void Aim(UnitMotion motion, bool powered)
        {
            if (!turntable || Location == Site.Flight) return;
            float yaw = Form == CoreForm.Fortress ? motion.AimDegrees :
                powered ? spin * motion.Time * Model.MotionAmplitude : 0;
            turntable.localRotation = Quaternion.Euler(0, yaw, 0);
        }

        // The presentation clock is independent of Tick. Keep non-operating fittings stowed during transfer.
        public void Pose(UnitMotion motion, float stroke, UnitDetail detail = UnitDetail.Lod0)
        {
            Model.SetDetail(detail);
            Model.Pose(motion);
            if (work) Model.PreviewCycle(stroke);
            if (turntable != null && Location != Site.Flight)
                turntable.localRotation = Quaternion.Euler(0, spin * motion.Time * Model.MotionAmplitude, 0);
        }

        // Find an all-water patch on the actual preview map, leaving room for the largest 5 × 5 foundation.
        public static Vector3 WaterSite(MapBlueprint map, float radius = 5)
        {
            int width = map.Size.x, depth = map.Size.y;
            int margin = Mathf.CeilToInt(radius / map.CellSize);
            float closest = float.MaxValue;
            Vector3 result = default;
            for (int z = margin; z < depth - margin; z++)
            for (int x = margin; x < width - margin; x++)
            {
                float d = Mathf.Abs(x - width / 2) + Mathf.Abs(z - depth / 2);
                if (d >= closest) continue;
                bool water = true;
                for (int j = z - margin; j <= z + margin && water; j++)
                for (int i = x - margin; i <= x + margin; i++)
                {
                    var cell = map.Cells[j * width + i];
                    if (cell.Tier == ElevationTier.Seabed || cell.Tier == ElevationTier.Shallows && cell.Ramp == RampDirection.None)
                        continue;
                    water = false;
                    break;
                }
                if (!water) continue;
                result = new Vector3((x + .5f) * map.CellSize, map.WaterY, (z + .5f) * map.CellSize);
                closest = d;
            }
            if (closest == float.MaxValue) throw new InvalidOperationException("No all-water site on preview map");
            return result;
        }
    }
}
