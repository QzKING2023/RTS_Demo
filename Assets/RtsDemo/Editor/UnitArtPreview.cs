using System;
using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Editor
{
    // One isolated, reusable scene. Each column sees exactly the same light, ground and camera.
    public sealed class UnitArtPreview : IDisposable
    {
        private readonly PreviewRenderUtility preview = new();
        private readonly BattlefieldRenderer field;
        private readonly Dictionary<ushort, UnitAppearance> models = new();
        private readonly Dictionary<ushort, Transform> contacts = new();
        private readonly Dictionary<ushort, UnitDefinitionAsset> definitions;
        private readonly List<Mesh> shadows = new();
        private readonly MapBlueprint map;
        private Vector3? water;
        // Keep one reusable assembly per comparison column instead of rebuilding it every repaint.
        private sealed class StudyColumn
        {
            public AtlasBuildingStudy Study;
            public Transform Contact;
            public (ushort, int, FactoryModuleKind, AtlasBuildingStudy.CoreForm, AtlasBuildingStudy.Site) Key;
        }
        private readonly StudyColumn[] columns = { new(), new(), new() };

        private void HideStudies()
        {
            foreach (var column in columns) column.Study?.Model.gameObject.SetActive(false);
        }
        internal readonly Vector3 Ground;
        internal Camera Camera => preview.camera;
        internal float Azimuth = 145, Elevation = 23, Distance = 3.5f;
        internal const int LastTick = 89;

        public UnitArtPreview()
        {
            try
            {
                const string path = "Assets/RtsDemo/Presentation/";
                definitions = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset")
                    .Definitions.ToDictionary(d => d.UnitId);
                field = new GameObject("Daylight coast").AddComponent<BattlefieldRenderer>();
                preview.AddSingleGO(field.gameObject);
                var overlay = AssetDatabase.LoadAssetAtPath<Material>(path + "BattlefieldUnlitOverlay.mat");
                field.SetMaterials(AssetDatabase.LoadAssetAtPath<Material>(path + "BattlefieldUnlitOpaque.mat"), overlay);
                map = MatchLaunchConfig.CreateDefault(4).BuildMap();
                field.Build(map);
                Ground = new Vector3(144, map.Elevations.PlainsY, 50);
                Camera.gameObject.AddComponent<Skybox>().material = AssetDatabase.LoadAssetAtPath<Material>(path + "CoastSky.mat");
                Camera.backgroundColor = Palette.GetColor(PaletteToken.TerrainSeabed);
                Camera.clearFlags = CameraClearFlags.Skybox;
                Camera.allowHDR = false;
                Camera.nearClipPlane = .05f;
                Camera.farClipPlane = 450;
                Camera.fieldOfView = 40;
                var shadowMaterial = AssetDatabase.LoadAssetAtPath<Material>(path + "UnitDotsUnlit.mat");
                foreach (var prefab in UnitAppearance.LoadDefaults())
                {
                    var model = UnityEngine.Object.Instantiate(prefab);
                    preview.AddSingleGO(model.gameObject);
                    models.Add(model.UnitId, model);
                    // The shipyard positions hulls at their own water datum and has no terrain contact mesh.
                    if (model is AtlasVesselStudyAppearance) continue;
                    var def = Definition(model.UnitId);
                    var shadow = prefab switch
                    {
                        LinebackerAppearance => UnitMeshLibrary.BuildTreadShadow(),
                        AtlasAircraftStudyAppearance aircraft => aircraft.BuildShadow(),
                        AtlasMobileStudyAppearance => UnitMeshLibrary.BuildTreadShadow(.91f, .97f),
                        AtlasColossusStudyAppearance => UnitMeshLibrary.BuildTreadShadow(.97f, 1.57f),
                        AtlasVehicleAppearance => UnitMeshLibrary.BuildTreadShadow(.851f, .92f),
                        AtlasStructureAppearance => UnitMeshLibrary.BuildStructureShadow(),
                        _ => UnitMeshLibrary.BuildShadow(def.Faction)
                    };
                    shadows.Add(shadow);
                    if (model is AtlasMobileStudyAppearance mobile)
                    {
                        contacts.Add(model.UnitId, mobile.CreateContact(shadow, overlay));
                        continue;
                    }
                    var contact = new GameObject("Contact");
                    contact.transform.SetParent(model.transform, false);
                    contacts.Add(model.UnitId, contact.transform);
                    contact.AddComponent<MeshFilter>().sharedMesh = shadow;
                    contact.AddComponent<MeshRenderer>().sharedMaterial = model is AtlasAircraftStudyAppearance or AtlasColossusStudyAppearance
                        ? overlay : shadowMaterial;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            preview.Cleanup();
            foreach (var mesh in shadows) UnityEngine.Object.DestroyImmediate(mesh);
        }

        // Art-only vehicles use 111 as their scale reference. Structures carry their own study footprint.
        internal UnitDefinitionAsset Definition(ushort id) => definitions.GetValueOrDefault(id);
        internal int SiteCells(ushort id) => models[id] is AtlasStructureAppearance building ? building.SiteCells : 0;
        private float Radius(UnitDefinitionAsset def) => (def ?? definitions[111]).Chassis.ChassisRadius;
        private float HalfHeight(UnitDefinitionAsset def) => (def ?? definitions[111]).Space.HalfHeight;

        public void Render(ushort id, RenderTexture target, int tick, byte seat, bool common, float motionScale = 1,
            bool simulationFit = false)
        {
            if (models[id] is AtlasColossusStudyAppearance)
            {
                RenderColossus(target, tick / (float)(LastTick + 1), seat, common, UnitDetail.Lod0,
                    AtlasColossusStudyAppearance.Study.Operation, motionScale);
                return;
            }
            if (models[id] is AtlasVesselStudyAppearance)
            {
                RenderVessel(id, target, tick, seat, common, UnitDetail.Lod0, motionScale, false);
                return;
            }
            if (models[id] is AtlasAircraftStudyAppearance)
            {
                RenderAircraft(id, null, target, tick, seat, common, UnitDetail.Lod0, motionScale);
                return;
            }
            if (models[id] is AtlasMobileStudyAppearance)
            {
                RenderMobile(id, id, target, tick, seat, common, false, UnitDetail.Lod0, motionScale);
                return;
            }
            HideStudies();
            var model = models[id];
            foreach (var instance in models.Values) instance.gameObject.SetActive(instance == model);
            Place(model, Ground, 0, tick, seat, common, motionScale, simulationFit);
            bool structure = model is AtlasStructureAppearance;
            float radius = model.transform.localScale.x;
            var center = structure ? model.transform.TransformPoint(model.VisualBounds.center) : model.transform.position;
            Frame(target, center, structure ? Distance * radius / Radius(definitions[111]) : Distance);
        }

        internal AtlasVesselStudyAppearance Vessel(ushort id) => (AtlasVesselStudyAppearance)models[id];

        public void RenderColossus(RenderTexture target, float phase, byte seat, bool common, UnitDetail detail,
            AtlasColossusStudyAppearance.Study study, float motionScale = 1)
        {
            HideStudies();
            var model = (AtlasColossusStudyAppearance)models[122];
            foreach (var instance in models.Values) instance.gameObject.SetActive(instance == model);
            model.Place(Ground, 0);
            contacts[122].position = Ground + new Vector3(.21f, .027f, -.21f);
            model.SetColors(UnitSeatColor.FromSeat(seat, common).Value, new Vector4(1, 0, 0, 0));
            model.Preview(phase, detail, study, motionScale);
            field.SetMatchTime(phase * 12);
            Frame(target, Ground + Vector3.up * 2.55f, Distance * 7.35f);
        }

        public void RenderVessel(ushort id, RenderTexture target, int tick, byte seat, bool common,
            UnitDetail detail, float motionScale = 1, bool embarked = true)
        {
            HideStudies();
            var ship = Vessel(id);
            var air = embarked && ship.ParkedAircraft > 0 ? Aircraft((ushort)ship.ParkedAircraft) : null;
            foreach (var instance in models.Values)
                instance.gameObject.SetActive(instance == ship || instance == air);
            var paint = UnitSeatColor.FromSeat(seat, common).Value;
            ship.SetColors(paint, new Vector4(1, 0, 0, 0));
            float phase = tick / (float)(LastTick + 1);
            ship.Preview(motionScale * (.5f - .5f * Mathf.Cos(2 * Mathf.PI * phase)), detail);
            var site = water ??= AtlasBuildingStudy.WaterSite(map);
            // Expose the full sub in this inspector. The acceptance camera uses the actual dive depths.
            ship.Place(site + Vector3.up * (ship.Depth > 0 ? ship.Depth + ship.Height : 0));
            var shadow = air ? contacts[air.UnitId] : null;
            bool wasActive = shadow && shadow.gameObject.activeSelf;
            try
            {
                if (air)
                {
                    if (shadow) shadow.gameObject.SetActive(false);
                    ship.Embark(air, detail);
                    air.SetColors(paint, new Vector4(1, 0, 0, 0));
                }
                field.SetMatchTime(phase * 8);
                Frame(target, ship.Center.position, Distance * ship.Length * .51f);
            }
            finally
            {
                if (shadow) shadow.gameObject.SetActive(wasActive);
            }
        }

        internal AtlasAircraftStudyAppearance Aircraft(ushort id) => (AtlasAircraftStudyAppearance)models[id];

        // A common distance and focal height per family make the silhouettes comparable.
        public void RenderAircraft(ushort id, IReadOnlyList<ushort> series, RenderTexture target, int tick,
            byte seat, bool common, UnitDetail detail, float motionScale = 1, bool powered = true, bool byBand = false)
        {
            HideStudies();
            var model = Aircraft(id);
            foreach (var instance in models.Values) instance.gameObject.SetActive(instance == model);
            model.SetColors(UnitSeatColor.FromSeat(seat, common).Value, new Vector4(1, 0, 0, 0));
            model.Preview(tick / (float)(LastTick + 1), detail, motionScale, powered);
            var flight = FlightProfile.Default;
            float height = byBand && model.High ? flight.HighY - Ground.y : flight.LowOffset;
            model.Place(contacts[id], Ground, 0, height);
            field.SetMatchTime(model.Motion.Time);

            float size = Span(model);
            if (series != null)
                foreach (var other in series) size = Mathf.Max(size, Span(Aircraft(other)));
            Frame(target, model.Center.position, Distance * size * .51f);

            float Span(AtlasAircraftStudyAppearance m)
            {
                var extent = m.VisualBounds.size * m.StudyRadius;
                return Mathf.Max(extent.x, Mathf.Max(extent.y, extent.z));
            }
        }

        internal AtlasMobileStudyAppearance Mobile(ushort id) => (AtlasMobileStudyAppearance)models[id];

        // Both columns use the same world-space framing, including the larger model's travel.
        public void RenderMobile(ushort id, ushort companion, RenderTexture target, int tick, byte seat, bool common,
            bool afloat, UnitDetail detail, float motionScale = 1)
        {
            HideStudies();
            var model = Mobile(id);
            var other = Mobile(companion);
            foreach (var instance in models.Values) instance.gameObject.SetActive(instance == model);
            var ground = afloat ? (water ??= AtlasBuildingStudy.WaterSite(map)) : Ground;
            model.Place(contacts[id], ground, 0, afloat);
            model.SetColors(UnitSeatColor.FromSeat(seat, common).Value, new Vector4(1, 0, 0, 0));
            model.Preview(tick / (float)(LastTick + 1), detail, motionScale);
            field.SetMatchTime(model.Motion.Time);
            float height = Mathf.Max(Height(model), Height(other));
            float size = Mathf.Max(Span(model), Span(other));
            Frame(target, ground + Vector3.up * (height * .46f), Distance * size * .51f);

            float Height(AtlasMobileStudyAppearance m) =>
                m.StudyRadius * (1 + m.VisualBounds.max.y - (afloat ? m.Draft : 0));
            float Span(AtlasMobileStudyAppearance m)
            {
                var extent = m.VisualBounds.size * m.StudyRadius;
                return Mathf.Max(extent.x, Mathf.Max(extent.y, extent.z));
            }
        }

        public void RenderStudy(ushort id, RenderTexture target, int tick, byte seat, bool common, int tier,
            FactoryModuleKind module, AtlasBuildingStudy.CoreForm form, AtlasBuildingStudy.Site location,
            UnitDetail detail, float motionScale = 1, bool powered = true)
        {
            foreach (var instance in models.Values) instance.gameObject.SetActive(false);
            HideStudies();
            var column = columns[id switch
            {
                >= 145 and <= 159 => AtlasDefenseAppearance.FixedTier(id) - 1,
                >= 160 and <= 167 => AtlasStrategicAppearance.FixedTier(id) - 2,
                _ => 0
            }];
            var key = (id, tier, module, form, location);
            if (column.Study == null || column.Key != key)
            {
                var next = new AtlasBuildingStudy(id, tier, module, form, location);
                if (column.Study != null) UnityEngine.Object.DestroyImmediate(column.Study.Model.gameObject);
                preview.AddSingleGO(next.Model.gameObject);
                column.Contact = UnityEngine.Object.Instantiate(contacts[id], next.Model.transform, false);
                column.Study = next;
                column.Key = key;
            }
            var study = column.Study;
            var studyContact = column.Contact;
            var model = study.Model;
            if (model is AtlasDefenseAppearance defense) defense.Powered = powered;
            if (model is AtlasStrategicAppearance strategic) strategic.Powered = powered;
            model.gameObject.SetActive(true);
            var ground = location == AtlasBuildingStudy.Site.Water
                ? (water ??= AtlasBuildingStudy.WaterSite(map)) : Ground;
            float radius = model.StudyRadius;
            model.transform.SetPositionAndRotation(ground + Vector3.up * (radius + study.HeightOffset), Quaternion.identity);
            model.transform.localScale = Vector3.one * radius;
            studyContact.position = ground + new Vector3(.18f * radius, .025f, -.18f * radius);
            studyContact.gameObject.SetActive(location != AtlasBuildingStudy.Site.Water);
            model.SetColors(UnitSeatColor.FromSeat(seat, common).Value, new Vector4(1, 0, 0, 0));
            var pose = Sample(tick);
            pose.Fire = pose.ShotTick = pose.ShotNumber = 0;
            model.MotionAmplitude = motionScale;
            study.Pose(pose, Stroke(tick, motionScale), detail);
            field.SetMatchTime(pose.Time);
            float framing = model is AtlasDefenseAppearance or AtlasStrategicAppearance
                ? Mathf.Max(1, model.VisualBounds.size.y / 2.45f) : 1;
            Frame(target, model.transform.TransformPoint(model.VisualBounds.center),
                Distance * radius * framing / Radius(definitions[111]));
        }

        private static float Stroke(int tick, float scale) => scale * Mathf.SmoothStep(0, 1, (tick - 9) / 22f) *
            Mathf.SmoothStep(1, 0, (tick - 41) / 16f);

        // Same orientation and 02B spacing as the linked Blender scene. No catalog or World changes.
        public void RenderSite(RenderTexture target, int tick, byte seat, bool common, float motionScale = 1,
            bool includeColossus = false)
        {
            HideStudies();
            const float cell = 4f / 3;
            var ground = Ground + Vector3.back * 16;
            foreach (var instance in models.Values)
                if (instance.UnitId is not (175 or 108 or 107 or 109 or 106 or 111))
                    instance.gameObject.SetActive(false);
            Show(175, -2 * cell, cell);
            Show(108, 3 * cell, cell);
            Show(107, 0, -3 * cell);
            Show(109, 2 * cell, -3 * cell);
            Show(106, -2 * cell, -3.65f, 23);
            Show(111, 3.25f * cell, -2.577f, 24);
            if (includeColossus)
            {
                var giant = (AtlasColossusStudyAppearance)models[122];
                giant.gameObject.SetActive(true);
                var sole = ground + Vector3.right * 13;
                giant.Place(sole, 0);
                contacts[122].position = sole + new Vector3(.21f, .027f, -.21f);
                giant.SetColors(UnitSeatColor.FromSeat(seat, common).Value, new Vector4(1, 0, 0, 0));
                giant.Preview(0, UnitDetail.Lod0, AtlasColossusStudyAppearance.Study.Formation, motionScale);
                Frame(target, ground + new Vector3(5, 2, 0), Distance * 9);
                return;
            }
            float fit = Mathf.Max(1, 1.48f * target.height / target.width);
            Frame(target, ground + Vector3.up * 1.1f, Distance * 5.14f * fit);

            void Show(ushort id, float x, float z, float yaw = 0)
            {
                var model = models[id];
                model.gameObject.SetActive(true);
                Place(model, ground - new Vector3(x, 0, z), yaw, tick, seat, common, motionScale, false, true);
            }
        }

        private void Place(UnitAppearance model, Vector3 ground, float yaw, int tick, byte seat, bool common,
            float motionScale, bool simulationFit, bool site = false)
        {
            ushort id = model.UnitId;
            var def = Definition(id);
            var building = model as AtlasStructureAppearance;
            bool useSite = building != null && (!simulationFit || def == null);
            float radius = useSite ? building.StudyRadius : Radius(def);
            float halfHeight = useSite ? radius : HalfHeight(def);
            var center = ground + Vector3.up * halfHeight;
            model.transform.SetPositionAndRotation(center, Quaternion.Euler(0, yaw, 0));
            model.transform.localScale = Vector3.one * radius;
            contacts[id].position = ground + new Vector3(.18f * radius, .025f, -.18f * radius);
            model.SetColors(UnitSeatColor.FromSeat(seat, common).Value, new Vector4(1, 0, 0, 0));
            float amplitude = model.MotionAmplitude;
            model.MotionAmplitude *= motionScale;
            var pose = site ? new UnitMotion { Tick = (uint)tick, Time = tick / (float)MatchState.TickRate,
                GroundNormal = Vector3.up } : Sample(tick);
            if (id == 106 || id == 113 || building != null) pose.Fire = pose.ShotTick = pose.ShotNumber = 0;
            model.Pose(pose);
            if (building != null) building.PreviewCycle(Stroke(tick, motionScale));
            if (!site && model is EngineerAppearance engineer && tick < 58)
                engineer.PreviewTool(motionScale * Mathf.SmoothStep(0, 1, (tick - 22) / 14f) *
                    Mathf.SmoothStep(1, 0, (tick - 45) / 12f));
            field.SetMatchTime(model.Motion.Time);
            model.MotionAmplitude = amplitude;
        }

        private void Frame(RenderTexture target, Vector3 center, float distance)
        {
            Camera.transform.rotation = Quaternion.Euler(Elevation, Azimuth, 0);
            Camera.transform.position = center - Camera.transform.forward * distance;
            Camera.aspect = (float)target.width / target.height;
            RenderPipeline.SubmitRenderRequest(Camera, new RenderPipeline.StandardRequest { destination = target });
        }

        private static float SpeedAt(int tick) =>
            Mathf.SmoothStep(0, 1, (tick - 10) / 8f) * Mathf.SmoothStep(1, 0, (tick - 60) / 10f);

        // Art study only. Scrub absolute poses without creating a World or advancing any match.
        private static UnitMotion Sample(int tick)
        {
            float travel = 0;
            for (int i = 1; i <= tick; i++)
                travel += SpeedAt(i) * 4 / MatchState.TickRate;
            int shot = tick >= 51 ? 51 : tick >= 33 ? 33 : 0;
            return new UnitMotion
            {
                Tick = (uint)tick, Time = tick / (float)MatchState.TickRate, GroundNormal = Vector3.up,
                Speed = SpeedAt(tick), Travel = travel,
                Turn = tick is >= 18 and < 33 ? Mathf.Sin((tick - 18) * Mathf.PI / 15) : 0,
                AimDegrees = tick is >= 18 and < 60 ? 18 * Mathf.Sin((tick - 18) * Mathf.PI / 42) : 0,
                ShotNumber = tick >= 51 ? 2u : tick >= 33 ? 1u : 0u,
                ShotTick = (uint)shot, Fire = shot == 0 ? 0 : Mathf.Clamp01(1 - (tick - shot) / 5f),
                HitTick = tick >= 58 ? 58u : 0u, Hit = tick < 58 ? 0 : Mathf.Clamp01(1 - (tick - 58) / 6f),
                Death = Mathf.Clamp01((tick - 83) / 6f)
            };
        }
    }
}
