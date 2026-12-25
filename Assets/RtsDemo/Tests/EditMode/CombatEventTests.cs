using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using TrackKind = RtsDemo.Presentation.ProjectileVisualSystem.TrackKind;

namespace RtsDemo.Tests
{
    public sealed class CombatEventTests
    {
        sealed class Viewer : System.IDisposable
        {
            readonly GameObject go = new("Combat event test");
            readonly Material material = new(Shader.Find(SpectatorBootstrap.UnitShaderName));
            readonly UnitMotionSystem motion;
            public readonly ProjectileVisualSystem Visual;

            public Viewer(CombatTestWorld game, int team = -1)
            {
                var m = game.Manager;
                if (!m.HasComponent<IntelObserverSingleton>(game.Match))
                    m.AddComponentData(game.Match, new IntelObserverSingleton { TeamIndex = team });
                m.World.GetOrCreateSystemManaged<UnitAppearanceSystem>();
                motion = m.World.GetOrCreateSystemManaged<UnitMotionSystem>();
                Visual = m.World.GetOrCreateSystemManaged<ProjectileVisualSystem>();
                var camera = go.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 64;
                camera.transform.SetPositionAndRotation(new Vector3(32, 80, 16), Quaternion.Euler(90, 0, 0));
                Visual.Bind(game.Match, MatchLaunchConfig.CreateDefault(3, MapPreset.CrossfireCanal), camera, material);
                Observe();
            }

            public void Observe() => motion.Update();

            public void ImpactFrame()
            {
                go.GetComponent<Camera>().pixelRect = new Rect(0, 0, 512, 512);
                Frame(32, 64);
            }

            public void Frame(float x, float size)
            {
                go.transform.position = new Vector3(x, 80, 14);
                go.GetComponent<Camera>().orthographicSize = size;
            }

            public Camera ObliqueFrame(float x)
            {
                var camera = go.GetComponent<Camera>();
                camera.pixelRect = new Rect(0, 0, 512, 512);
                camera.aspect = 1;
                camera.orthographicSize = 4;
                var rotation = Quaternion.Euler(50, 0, 0);
                go.transform.SetPositionAndRotation(new Vector3(x, 4, 14) - rotation * Vector3.forward * 60, rotation);
                return camera;
            }

            public void Dispose()
            {
                Visual.Unbind();
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(go);
            }
        }

        static CombatTestWorld ShieldScenario()
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 166), CombatTestWorld.Funded(4, 12, 3)
            }, configure: a =>
            {
                if (a.UnitId != 166) return;
                a.Economy.ShieldRadius = 8;
                a.Economy.ShieldHealth = 30;
            });
            game.Place(game.Units[0], 22, 14);
            game.Place(game.Units[1], 22, 18);
            return game;
        }

        [Test]
        public void SameTickShieldAndSplashHaveOneEndpointEachAcrossTwoStepsAndPreserveDigest()
        {
            using var headless = ShieldScenario();
            using var game = ShieldScenario();
            using var view = new Viewer(game);
            foreach (var world in new[] { headless, game })
            {
                EnergyShieldTests.Shoot(world, 2, 10);
                EnergyShieldTests.Shoot(world, 1, 50);
            }
            for (int i = 0; i < 2; i++)
            {
                headless.StepEconomy();
                game.StepEconomy();
                view.Observe();
                Assert.IsFalse(headless.Manager.HasBuffer<CombatSample>(headless.Match));
                Assert.AreEqual(TickDigest.Capture(headless.Manager, headless.Match).CsvRow(),
                    TickDigest.Capture(game.Manager, game.Match).CsvRow());
            }
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            Assert.AreEqual(2, events.Count(e => e.Kind == CombatEventKind.Launch));
            Assert.AreEqual(2, events.Count(e => e.Kind == CombatEventKind.Impact));
            Assert.AreEqual(ProjectileImpact.Shield, events.Single(e => e.Id == 1 && e.Kind == CombatEventKind.Impact).Collision);
            Assert.AreEqual(ProjectileImpact.Body, events.Single(e => e.Id == 2 && e.Kind == CombatEventKind.Impact).Collision);
            Assert.IsTrue(events.All(e => e.Tick == 1));
        }

        [Test]
        public void TerrainAndWaterResolveOnceWithoutReplayBuffers()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            }, terrain: (_, z) => new MapCell(z >= 6 ? ElevationTier.Seabed : ElevationTier.Plains));
            using var view = new Viewer(game);
            Assert.IsFalse(game.Manager.HasBuffer<ProjectileEnd>(game.Match));
            var shots = game.Manager.GetBuffer<Projectile>(game.Match);
            foreach (uint id in new uint[] { 7, 8 })
                shots.Add(new Projectile { ShotId = id, LaunchTick = 1, Lifetime = 1,
                    Origin = new float3(30, 5, id == 7 ? 14 : 26), Velocity = new float3(1, -90, 0) });
            game.Step();
            view.Observe();
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            Assert.AreEqual(7u, events.Single(e => e.Kind == CombatEventKind.Impact).Id);
            var water = events.Single(e => e.Kind == CombatEventKind.WaterEntry);
            Assert.AreEqual(8u, water.Id);
            Assert.AreEqual(game.Map.WaterY, water.Point.y, .001f);
            Assert.AreEqual(2, events.Count(e => e.Kind == CombatEventKind.Launch));
        }

        [Test]
        public void LethalHitsKeepBothShotIdsAndOneFinalPoseBeforeConversion()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 111), CombatTestWorld.Funded(4, 20, 1, 101, 111)
            }, width: 22);
            using var view = new Viewer(game);
            var m = game.Manager;
            game.Place(game.Units[3], 44, 18);
            var victim = m.GetComponentData<SimId>(game.Units[3]).Value;
            var shots = m.GetBuffer<Projectile>(game.Match);
            foreach (uint id in new uint[] { 102, 101 })
                shots.Add(new Projectile { ShotId = id, LaunchTick = 1, Origin = new float3(40, 4.6f, 18),
                    Velocity = new float3(240, 0, 0), Lifetime = 1, Damage = 150 });
            game.Step();
            view.Observe();
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            CollectionAssert.AreEqual(new uint[] { 101, 102 }, events.Where(e =>
                e.Kind == CombatEventKind.Impact && e.Id >= 101).Select(e => e.Id));
            var death = events.Single(e => e.Kind == CombatEventKind.Death && e.Id == victim);
            Assert.AreEqual(game.Pose(3), death.Pose);
            Assert.AreEqual(111, death.UnitType);
            Assert.IsFalse(m.HasComponent<UnitTurretYaw>(game.Units[3]));
        }

        [Test]
        public void LastCoreStopsUnresolvedShieldAndTerrainWithOrWithoutReplay()
        {
            string digest = null;
            foreach (bool replay in new[] { false, true })
            {
                using var game = ShieldScenario();
                var m = game.Manager;
                m.AddBuffer<CombatSample>(game.Match);
                if (replay) m.AddBuffer<ProjectileEnd>(game.Match);
                var shots = m.GetBuffer<Projectile>(game.Match);
                // 后一发本应先撞盾、再落地，但第一发在本刻开始时已经结束战斗。
                shots.Add(new Projectile { ShotId = 2, LaunchTick = 1, Lifetime = 1, Team = 1,
                    Origin = new float3(12, 6, 18), Velocity = new float3(450, -80, 0), Damage = 10 });
                shots.Add(new Projectile { ShotId = 1, LaunchTick = 1, Lifetime = 1,
                    Origin = game.Pose(2).Center, Damage = 1000000 });
                game.StepEconomy();
                Assert.IsTrue(game.State.Finished);
                var rows = m.GetBuffer<CombatSample>(game.Match, true).AsNativeArray().ToArray();
                Assert.AreEqual(ProjectileImpact.Body, rows.Single(r => r.Round.ShotId == 1).Collision);
                Assert.AreEqual(ProjectileImpact.None, rows.Single(r => r.Round.ShotId == 2).Collision);
                if (replay) Assert.Zero(m.GetBuffer<ProjectileEnd>(game.Match).Length);
                var current = TickDigest.Capture(m, game.Match).CsvRow();
                if (digest != null) Assert.AreEqual(digest, current);
                digest = current;
            }
        }

        [Test]
        public void StrategicAimJustAboveWaterUsesWetSurfaceWithoutMovingReplayPoint()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            }, terrain: (_, z) => new MapCell(z >= 6 ? ElevationTier.Seabed : ElevationTier.Plains));
            using var view = new Viewer(game);
            var m = game.Manager;
            m.AddBuffer<ProjectileEnd>(game.Match);
            const float duration = .03125f;
            m.GetBuffer<Projectile>(game.Match).Add(new Projectile
            {
                ShotId = 5, LaunchTick = 1, Gravity = 2, Lifetime = 1 + duration,
                StrategicTier = StrategicMissileTier.Strategic, AimPosition = new float2(30, 26),
                Origin = new float3(30, 4, 26), Velocity = new float3(0, (-1 + .0001f) / duration + duration, 0)
            });
            game.Step();
            view.Observe();
            view.Visual.Update();
            var end = m.GetBuffer<ProjectileEnd>(game.Match)[0];
            Assert.AreEqual(ProjectileImpact.Terrain, end.Impact);
            Assert.Greater(end.Point.y, game.Map.WaterY);
            var water = view.Visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.WaterEntry);
            Assert.AreEqual(game.Map.WaterY, water.Point.y);
        }

        static CombatTestWorld Scene() => new(new[]
        {
            CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
        }, configure: asset => asset.Combat.OpticalRange = 8);

        static DynamicBuffer<CombatSample> At(CombatTestWorld game, uint tick)
        {
            var state = game.State;
            state.Tick = tick;
            game.Manager.SetComponentData(game.Match, state);
            var samples = game.Manager.GetBuffer<CombatSample>(game.Match);
            samples.Clear();
            return samples;
        }

        [Test]
        public void MidrangeEngineerRestoresVisiblePartsBeforeWreckCapture() => CheckMidrangeWreck(106);

        [Test]
        public void MidrangeGeneratorRestoresVisiblePartsBeforeWreckCapture() => CheckMidrangeWreck(109);

        [Test]
        public void MidrangeBattleshipRestoresVisiblePartsBeforeWreckCapture() => CheckMidrangeWreck(119);

        [Test]
        public void MidrangeGunshipRestoresVisiblePartsBeforeWreckCapture() => CheckMidrangeWreck(140);

        static void CheckMidrangeWreck(ushort type)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, type), CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 10, (x, z) => new MapCell(type == 119 && x >= 6 && x <= 13 ?
                ElevationTier.Seabed : ElevationTier.Plains));
            var unit = game.Units[1];
            game.Place(unit, 32, 14);
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game);
            models.Attach(unit);
            using var view = new Viewer(game);
            view.ImpactFrame();
            StrategicZoomController.PublishDetail(game.Manager, unit, 128, true, false, true);
            models.Draw();
            var model = models.Model(unit);
            Assert.IsTrue(model.SeatRegions.All(r => r.forceRenderingOff));
            game.Kill(1);
            game.Step();
            view.Observe();
            models.Draw();
            Assert.AreSame(model, models.Model(unit));
            Assert.IsTrue(model.SeatRegions.All(r => !r.forceRenderingOff && r.enabled &&
                r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off));
            Assert.NotNull(view.Visual.Wrecks.Single().Close);
            using var parts = game.Manager.CreateEntityQuery(typeof(ArmyFlags));
            Assert.Zero(parts.CalculateEntityCount());
        }

        [TestCase(119, false)]
        [TestCase(122, false)]
        [TestCase(122, true)]
        [TestCase(111, false)]
        public void CanalDeathUsesCommittedPoseAndRetiresWithWreck(int type, bool switchTeam)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, (ushort)type), CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 10, (x, z) => new MapCell(type == 119 && x >= 6 && x <= 13 ?
                ElevationTier.Seabed : ElevationTier.Plains));
            var m = game.Manager;
            var unit = game.Units[1];
            game.Place(unit, 32, 14);
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game);
            models.Attach(unit);
            using var view = new Viewer(game);
            view.ImpactFrame();
            models.Draw();
            var model = models.Model(unit);
            Assert.IsNotNull(model);
            game.Kill(1);
            game.Step();
            Assert.IsFalse(m.HasComponent<Health>(unit));
            var mass = m.GetComponentData<Wreckage>(unit).MassValue;
            var pose = game.Pose(1);
            var digest = TickDigest.Capture(m, game.Match).CsvRow();
            view.Observe();
            models.Draw();
            view.Visual.Update();
            var death = view.Visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.Death);
            Assert.AreEqual(game.State.Tick, death.Tick);
            Assert.AreEqual(pose, death.Pose);
            Assert.AreSame(model, models.Model(unit));
            Assert.AreEqual(digest, TickDigest.Capture(m, game.Match).CsvRow());
            float start = model.transform.position.y;
            for (uint tick = 2; tick <= 34; tick++)
            {
                At(game, tick);
                view.Observe();
                if (tick == 7 || tick == 34) models.Draw();
                if (tick == 7 && type == 111)
                {
                    Assert.IsNull(models.Model(unit));
                    return;
                }
            }
            Assert.AreSame(model, models.Model(unit));
            Assert.Less(model.transform.position.y, start);
            Assert.AreEqual(pose, game.Pose(1));
            Assert.AreEqual(mass, m.GetComponentData<Wreckage>(unit).MassValue);
            var matrix = model.transform.localToWorldMatrix;
            models.Draw();
            Assert.AreEqual(matrix, model.transform.localToWorldMatrix);
            if (switchTeam)
            {
                m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = 0 });
                view.Observe();
                Assert.IsTrue(m.HasComponent<Wreckage>(unit));
            }
            else m.DestroyEntity(unit);
            models.Draw();
            view.Visual.Update();
            Assert.IsTrue(model == null || !model.gameObject.activeInHierarchy);
            Assert.IsFalse(view.Visual.TryDeath(unit, out _));
            Assert.IsFalse(view.Visual.ActiveImpacts.Any(e => e.Kind == CombatEventKind.Death));
        }

        [Test]
        public void CanalWreckRestoresOnlyPartsOmittedBySilhouette()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            var prefab = Resources.Load<GameObject>("UnitAppearances/214").GetComponent<UnitAppearance>();
            var model = Object.Instantiate(prefab);
            try
            {
                var omitted = model.Details.Where(p => p.OmitSilhouette).ToArray();
                var lens = omitted[0].Filter;
                var orbit = omitted[1].Filter;
                lens.transform.position = Vector3.right * 12;
                orbit.transform.position = Vector3.left * 12;
                orbit.GetComponent<Renderer>().enabled = false;
                model.SetDetail(UnitDetail.Lod2);
                Assert.IsFalse(lens.GetComponent<Renderer>().enabled);
                var unit = game.Manager.CreateEntity(typeof(Wreckage), typeof(UnitSeatTeam));
                view.Visual.CaptureWreck(model, prefab, new CombatEvent { Subject = unit });
                var wreck = view.Visual.Wrecks.Single();
                foreach (var mesh in new[] { wreck.Close, wreck.Middle })
                {
                    Assert.Greater(mesh.bounds.max.x, 9, "仅因远景省略的分件应恢复");
                    Assert.Greater(mesh.bounds.min.x, -9, "原本关闭的分件不应恢复");
                }
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void CanalWreckBakesOnlyEquippedBuildingPartsForEachVariant()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            Check(new AtlasBuildingStudy(175));
            Check(new AtlasBuildingStudy(175, 3, form: AtlasBuildingStudy.CoreForm.Radar,
                site: AtlasBuildingStudy.Site.Flight));
            Check(new AtlasBuildingStudy(108, 3, FactoryModuleKind.Naval, site: AtlasBuildingStudy.Site.Water));
            Check(new AtlasBuildingStudy(172, 2));
            Check(new AtlasBuildingStudy(173, 3));

            void Check(AtlasBuildingStudy building)
            {
                var model = building.Model;
                try
                {
                    var path = model.UnitId == 108 ? "UnitAppearances/" : "UnitArtStudies/";
                    var prefab = Resources.Load<GameObject>(path + model.UnitId).GetComponent<UnitAppearance>();
                    var unit = game.Manager.CreateEntity(typeof(Wreckage), typeof(UnitSeatTeam));
                    view.Visual.CaptureWreck(model, prefab, new CombatEvent { Subject = unit });
                    var wreck = view.Visual.Wrecks.Last();
                    long indices = 0;
                    foreach (var part in model.Details)
                    {
                        if (!part.Filter.gameObject.activeInHierarchy || !part.Filter.GetComponent<Renderer>().enabled) continue;
                        for (int i = 0; i < part.Simplified.subMeshCount; i++) indices += part.Simplified.GetIndexCount(i);
                    }
                    Assert.AreEqual(indices, wreck.Middle.GetIndexCount(0), model.name);
                    game.Manager.DestroyEntity(unit);
                    view.Visual.Update();
                    Assert.IsTrue(wreck.Middle == null);
                }
                finally { Object.DestroyImmediate(model.gameObject); }
            }
        }

        [TestCase(104)]
        [TestCase(120)]
        [TestCase(122)]
        public void CanalSubmarinesSinkContinuouslyAndSeabedWrecksStayCold(int type)
        {
            var cells = Enumerable.Range(0, 24 * 12).Select(i => new MapCell(i % 24 is >= 6 and <= 17
                ? ElevationTier.Seabed : ElevationTier.Plains)).ToArray();
            var map = new MapBlueprint(new int2(24, 12), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, (ushort)type), CombatTestWorld.Funded(4, 21, 3, 175)
            } });
            var unit = game.Units[1];
            game.Place(unit, 40, 14);
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game);
            models.Attach(unit);
            using var view = new Viewer(game);
            view.ImpactFrame();
            models.Draw();
            var live = models.Model(unit);
            game.Kill(1);
            game.Step();
            var pose = game.Pose(1);
            view.Observe();
            models.Draw();
            var wreck = view.Visual.Wrecks.Single();
            float start = live.transform.position.y;
            Assert.IsTrue(wreck.Death.UnderwaterDeath);
            view.Visual.Update();
            Assert.AreEqual(1, view.Visual.ImpactParticleCount, "水下阵亡只显示闪光");
            if (type != 122)
            {
                Assert.AreEqual(CanalDestruction.Brief, wreck.Death.DeathTicks);
                Assert.Less(wreck.Root.m13, start);
            }
            for (int age = 1; age <= wreck.Death.DeathTicks; age++)
            {
                At(game, wreck.Death.Tick + (uint)age);
                view.Observe();
                models.Draw();
                if (type == 122 || age == wreck.Death.DeathTicks) continue;
                float t = age / (float)CanalDestruction.Brief;
                Assert.That(live.transform.position.y, Is.EqualTo(Mathf.Lerp(start, wreck.Root.m13, t)).Within(.001f));
                var rotation = Quaternion.Euler(0, pose.HeadingRadians * Mathf.Rad2Deg, 0) * CanalDestruction.Tilt(true, t);
                Assert.Less(Quaternion.Angle(live.transform.rotation, rotation), .1f);
            }
            view.Frame(40, wreck.Extent);
            view.Visual.Update();
            Assert.IsTrue(wreck.Drawn);
            Assert.IsTrue(wreck.Submerged);
            Assert.Zero(wreck.SmokeFade);
            Assert.Zero(view.Visual.WreckPlumes);
            Assert.AreEqual(pose, game.Pose(1));
        }

        [TestCase(111)]
        [TestCase(119)]
        public void CanalWreckFreezesBeforeBreakupAndReturnsToNeutralChassis(int type)
        {
            bool ship = type == 119;
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, (ushort)type), CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 10, (x, z) => new MapCell(ship && x >= 6 && x <= 13 ?
                ElevationTier.Seabed : ElevationTier.Plains));
            var m = game.Manager;
            var unit = game.Units[1];
            game.Place(unit, 32, 14);
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game);
            models.Attach(unit);
            using var view = new Viewer(game);
            view.ImpactFrame();
            models.Draw();
            var live = models.Model(unit);
            // 放大一个会被毁灭演出重设的偏移，区分最后目视姿态、预制体与演出首帧。
            if (live is LinebackerAppearance tank) tank.Turret.localPosition = Vector3.right * 10;
            game.Kill(1);
            game.Step();
            var pose = game.Pose(1);
            var mass = m.GetComponentData<Wreckage>(unit).MassValue;
            view.Observe();
            models.Draw();
            var wreck = view.Visual.Wrecks.Single();
            Assert.IsNotNull(wreck.Close);
            Assert.IsNotNull(wreck.Middle);
            Assert.IsFalse(wreck.Drawn);
            if (!ship)
            {
                Assert.Greater(wreck.Close.bounds.max.x, 8);
                Assert.Less(wreck.Middle.bounds.max.x, 8);
                Assert.Less(((LinebackerAppearance)live).Turret.localPosition.x, 1);
            }
            uint end = wreck.Death.Tick + (uint)wreck.Death.DeathTicks;
            for (uint tick = 2; tick < end; tick++) { At(game, tick); view.Observe(); }
            models.Draw();
            float lastY = live.transform.position.y;
            var bounds = live.VisualBounds;
            At(game, end);
            view.Observe();
            models.Draw();
            Assert.IsNull(models.Model(unit));
            var digest = TickDigest.Capture(m, game.Match).CsvRow();
            models.AttachWreck(unit);
            float Alpha() => m.GetComponentData<UnitVisualParams>(unit).Value.x;
            void Zoom(float pixels)
            {
                view.Frame(32, 256 * wreck.Extent / pixels);
                view.Visual.Update();
            }
            Zoom(240);
            Assert.AreEqual(UnitDetail.Lod0, wreck.Detail);
            Assert.Zero(Alpha());
            Assert.AreEqual(ship ? 0 : 1, view.Visual.WreckPlumes);
            var matte = view.Visual.WreckMaterial;
            Assert.IsFalse(matte.HasProperty("_Heat"));
            Assert.IsFalse(matte.HasProperty("_Fire"));
            float grey = matte.GetFloat("_Reflectance");
            Assert.That(grey, Is.InRange(.04f, .10f));
            if (ship)
            {
                Assert.LessOrEqual(wreck.Root.m13, lastY + .001f);
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                    Assert.Less(wreck.Root.MultiplyPoint3x4(corner).y, game.Map.WaterY);
                }
                Assert.IsTrue(ProjectileVisualSystem.TryBed(ref game.Map, pose.Position, out float bed));
                Assert.That(m.GetComponentData<Unity.Transforms.LocalTransform>(unit).Position.y,
                    Is.EqualTo(bed + .02f).Within(.001f));
                Assert.Zero(wreck.SmokeFade);
            }
            Zoom(135);
            Assert.AreEqual(UnitDetail.Lod1, wreck.Detail);
            Assert.Zero(Alpha());
            Assert.AreSame(matte, view.Visual.WreckMaterial);
            Zoom(32);
            Assert.AreEqual(UnitDetail.Lod2, wreck.Detail);
            Assert.AreEqual(1, Alpha());
            Assert.Zero(view.Visual.WreckPlumes);
            Assert.AreEqual(1, m.GetComponentData<UnitVisualParams>(unit).Value.y);
            Assert.AreEqual(new float4(grey, grey, grey, 1), m.GetComponentData<UnitSeatColor>(unit).Value);
            Zoom(240);
            Assert.Zero(Alpha());
            Assert.AreEqual(pose, game.Pose(1));
            Assert.AreEqual(mass, m.GetComponentData<Wreckage>(unit).MassValue);
            Assert.AreEqual(digest, TickDigest.Capture(m, game.Match).CsvRow());
            m.DestroyEntity(unit);
            view.Visual.Update();
            Assert.IsEmpty(view.Visual.Wrecks);
            Assert.Zero(view.Visual.WreckPlumes);
            Assert.IsTrue(wreck.Close == null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CanalWreckLosesDetailsAndSmokeOnBlindStepOrPausedSwitch(bool switchTeam)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 111), CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 10, configure: asset => asset.Combat.OpticalRange = 16);
            var m = game.Manager;
            var unit = game.Units[1];
            game.Place(game.Units[0], 22, 14);
            game.Place(unit, 32, 14);
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game, 0);
            models.Attach(unit);
            using var view = new Viewer(game, 0);
            view.ImpactFrame();
            models.Draw();
            game.Kill(1);
            game.Step();
            view.Observe();
            models.Draw();
            for (uint tick = 2; tick <= 7; tick++) { At(game, tick); view.Observe(); }
            models.Draw();
            models.AttachWreck(unit);
            view.Frame(32, view.Visual.Wrecks.Single().Extent);
            view.Visual.Update();
            Assert.AreEqual(1, view.Visual.WreckPlumes);
            if (switchTeam)
            {
                m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = 1 });
                view.Observe();
            }
            else
            {
                game.Place(game.Units[0], 64, 14);
                At(game, 8);
                view.Observe();
                game.Place(game.Units[0], 22, 14);
                At(game, 9);
                view.Observe();
            }
            Assert.Zero(view.Visual.WreckPlumes);
            Assert.IsEmpty(view.Visual.Wrecks);
            models.Draw();
            view.Visual.Update();
            Assert.AreEqual(switchTeam ? 0 : 1, m.GetComponentData<UnitVisualParams>(unit).Value.x);
            Assert.Zero(view.Visual.ImpactParticleCount);
            Assert.IsTrue(m.HasComponent<Wreckage>(unit));
        }

        [Test]
        public void CanalWreckSmokeSharesImpactBudgetAndExpiresWhileMetalRemains()
        {
            var seat = CombatTestWorld.Funded(0, 2, 3, 175, 111);
            seat.Loadout[1].Count = 9;
            using var game = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 20, 3, 175) }, 24, 10);
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game);
            for (int i = 1; i <= 9; i++)
            {
                game.Place(game.Units[i], 29 + (i - 1) % 3 * 3, 11 + (i - 1) / 3 * 3);
                models.Attach(game.Units[i]);
            }
            using var view = new Viewer(game);
            view.ImpactFrame();
            models.Draw();
            for (int i = 1; i <= 9; i++) game.Kill(i);
            game.Step();
            view.Observe();
            models.Draw();
            Assert.AreEqual(9, view.Visual.Wrecks.Count);
            Assert.IsTrue(view.Visual.Wrecks.All(w => w.Middle == view.Visual.Wrecks[0].Middle));
            view.Frame(32, 256 * view.Visual.Wrecks[0].Extent / 120);
            for (uint tick = 2; tick <= 7 + ProjectileVisualSystem.SmokeTicks; tick++)
            {
                At(game, tick);
                view.Observe();
                if (tick != 7 && tick != 52 && tick != 97) continue;
                models.Draw();
                view.Visual.Update();
                Assert.IsTrue(view.Visual.Wrecks.All(w => w.Drawn));
                if (tick == 97) continue;
                Assert.That(view.Visual.WreckPlumes, Is.InRange(1, ProjectileVisualSystem.SmokeLimit));
                Assert.That(view.Visual.ImpactPixels, Is.InRange(1, 512 * 512 * 15 / 100));
                if (tick == 52) Assert.That(view.Visual.Wrecks[0].SmokeFade, Is.InRange(.48f, .51f));
            }
            Assert.IsTrue(view.Visual.Wrecks.All(w => w.SmokeFade == 0));
            Assert.Zero(view.Visual.WreckPlumes);
            Assert.Zero(view.Visual.ImpactParticleCount);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void CanalObservedEnemyShipSinksUntilSightLossOrPausedSwitch(bool switchTeam, bool missingDeath)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 114), CombatTestWorld.Funded(4, 21, 3, 175, 119)
            }, 24, 10, (x, z) => new MapCell(x >= 6 && x <= 17 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: asset => asset.Combat.OpticalRange = 16);
            var m = game.Manager;
            var scout = game.Units[1];
            var ship = game.Units[3];
            game.Place(scout, 32, 14);
            game.Place(ship, 44, 14);
            m.SetComponentData(ship, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Optical } });
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game, 0);
            models.Attach(ship);
            using var view = new Viewer(game, 0);
            view.ImpactFrame();
            models.Draw();
            var original = models.Model(ship);
            Assert.IsNotNull(original);
            // 用目视结算后的真实命中击沉敌舰，直接清空生命会使本刻目标失去光学识别。
            m.GetBuffer<Projectile>(game.Match).Add(new Projectile { ShotId = 900, LaunchTick = 1,
                Origin = game.Pose(3).Center, Team = 0, Lifetime = 1, Damage = 1000000 });
            game.Step();
            Assert.IsTrue(m.HasComponent<Wreckage>(ship));
            if (missingDeath) m.GetBuffer<CombatSample>(game.Match).Clear();
            view.Observe();
            models.Draw();
            view.Visual.Update();
            if (missingDeath)
            {
                Assert.IsNull(models.Model(ship), "仅有旧目视和残骸不能授权毁灭演出");
                Assert.IsFalse(view.Visual.TryDeath(ship, out _));
                return;
            }
            Assert.IsTrue(view.Visual.VisibleEvents.Any(e => e.Kind == CombatEventKind.Death && e.UnitType == 119));
            Assert.AreSame(original, models.Model(ship));
            Assert.IsEmpty(view.Visual.Wrecks, "目视敌舰沉没不授予长期残骸权限");
            float start = original.transform.position.y;
            for (uint tick = 2; tick <= 26; tick++) { At(game, tick); view.Observe(); }
            models.Draw();
            Assert.AreSame(original, models.Model(ship));
            Assert.Less(original.transform.position.y, start);
            if (switchTeam)
            {
                m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
                view.Observe();
            }
            else
            {
                game.Place(scout, 64, 14);
                At(game, 27);
                view.Observe();
                game.Place(scout, 32, 14);
                At(game, 28);
                view.Observe();
            }
            models.Draw();
            view.Visual.Update();
            Assert.IsNull(models.Model(ship));
            Assert.IsFalse(view.Visual.TryDeath(ship, out _));
            Assert.IsFalse(view.Visual.ActiveImpacts.Any(e => e.Kind == CombatEventKind.Death));
        }

        [Test]
        public void CanalNewDeathsCannotPreemptOrRestartSinkingWhenSlotsChange()
        {
            var fleet = CombatTestWorld.Funded(0, 2, 3, 175, 119);
            fleet.Loadout[1].Count = 13;
            using var game = new CombatTestWorld(new[] { fleet, CombatTestWorld.Funded(4, 29, 3, 175) },
                32, 16, (x, z) => new MapCell(x >= 6 && x <= 25 ? ElevationTier.Seabed : ElevationTier.Plains));
            using var models = new EditMode.AtlasBattlefieldAppearanceTests.View(game);
            for (int i = 1; i <= 13; i++)
            {
                game.Place(game.Units[i], 32 + (i - 1) % 4 * 8, 10 + (i - 1) / 4 * 12);
                models.Attach(game.Units[i]);
            }
            using var view = new Viewer(game);
            view.ImpactFrame();
            models.Draw();
            for (int i = 1; i <= 12; i++) game.Kill(i);
            game.Step();
            view.Observe();
            models.Draw();
            int Duration(int index)
            {
                Assert.IsTrue(view.Visual.TryDeath(game.Units[index], out var death));
                return death.DeathTicks;
            }
            Assert.AreEqual(54, Duration(1));
            Assert.AreEqual(27, Duration(7));
            game.Kill(13);
            game.Step();
            view.Observe();
            models.Draw();
            var last = game.Units[13];
            var overflow = models.Model(last);
            var block = new MaterialPropertyBlock();
            overflow.SeatRegions[0].GetPropertyBlock(block);
            Vector4 neutral = Palette.ToFloat4(Palette.GetColor(PaletteToken.WreckageNeutral));
            Assert.AreEqual(neutral, block.GetVector("_SeatColor"));
            float waterline = overflow.transform.position.y;
            Assert.AreEqual(6, Duration(13));
            Assert.AreEqual(54, Duration(1));
            Assert.AreEqual(27, Duration(7));
            game.Manager.DestroyEntity(game.Units[2]);
            for (uint tick = 3; tick <= 28; tick++)
            {
                At(game, tick);
                view.Observe();
                if (tick > 8 && tick < 28) continue;
                models.Draw();
                if (tick < 8)
                {
                    Assert.AreEqual(6, Duration(13));
                    Assert.Less(overflow.transform.position.y, waterline);
                    waterline = overflow.transform.position.y;
                }
                else Assert.IsNull(models.Model(last));
            }
            Assert.IsNull(models.Model(game.Units[7]));
            Assert.IsNotNull(models.Model(game.Units[1]));
        }

        [TestCase(119, "MountA", "MountY")]
        [TestCase(142, "Fore", "GuardR")]
        [TestCase(143, "PointFore", "Radar")]
        [TestCase(144, "ServiceL", "ServiceR")]
        [TestCase(122, null, null)]
        public void CanalBreakupThrowsOnlyTwoAuthoredModulesAndShortensUnderLoad(int type, string a, string b)
        {
            var go = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/" + type));
            try
            {
                var model = go.GetComponent<UnitAppearance>();
                var giant = model as AtlasColossusStudyAppearance;
                var vessel = model as AtlasVesselStudyAppearance;
                Transform Joint(string name) => vessel.Gestures.Single(g => g.Part.name == name).Part;
                var first = giant ? giant.FrontLeft.Ring : Joint(a);
                var second = giant ? giant.RearRight.Ring : Joint(b);
                var parts = go.GetComponentsInChildren<Transform>(true);
                var active = parts.Where(p => p.gameObject.activeSelf).ToArray();
                var breakup = new CanalDestruction(model, new CombatEvent { UnitType = (ushort)type, DeathTicks = 27 });
                var initial = first.localPosition;
                var other = second.localPosition;
                Assert.IsTrue(breakup.Draw(model, 6));
                Assert.AreNotEqual(initial, first.localPosition);
                Assert.AreEqual(other, second.localPosition);
                Assert.IsTrue(breakup.Draw(model, 23));
                CollectionAssert.AreEquivalent(new[] { first, second }, active.Where(p => !p.gameObject.activeSelf));
                Assert.IsFalse(breakup.Draw(model, 27));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void CanalDeathForgetsUnseenStepsAndPausedTeamSwitchBeforeSpendingPixels()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            view.ImpactFrame();
            game.Place(game.Units[0], 10, 14);
            void Death(uint tick, float x)
            {
                At(game, tick).Add(new CombatSample { Tick = tick, Unit = 99,
                    Owner = new UnitSeatTeam { TeamIndex = 1, SeatIndex = 4 },
                    Identity = new UnitIdentity { UnitId = 119 },
                    Intel = new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Optical } },
                    Pose = new UnitPose { Position = new float2(x, 14), Elevation = 7 } });
                view.Observe();
            }
            Death(1, 40);
            view.Visual.Update();
            Assert.Zero(view.Visual.ImpactPixels);
            Death(2, 12);
            game.Place(game.Units[0], 40, 14);
            At(game, 3);
            view.Observe();
            game.Place(game.Units[0], 10, 14);
            At(game, 4);
            view.Observe();
            view.Visual.Update();
            Assert.Zero(view.Visual.ImpactPixels);
            Assert.IsFalse(view.Visual.VisibleEvents.Any(e => e.Kind == CombatEventKind.Death));
            Death(5, 12);
            view.Visual.Update();
            Assert.Greater(view.Visual.ImpactPixels, 0);
            game.Manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
            view.Observe();
            Assert.Zero(view.Visual.ImpactPixels);
            Assert.Zero(view.Visual.ActiveImpacts.Count);
        }

        [Test]
        public void CanalGrassRepeatsWithDensePatchesAndOpenGround()
        {
            var size = new float2(64, 32);
            var grass = ProjectileVisualSystem.GrassCandidates(size).ToArray();
            CollectionAssert.AreEqual(grass, ProjectileVisualSystem.GrassCandidates(size).ToArray());
            var bins = new int[32];
            foreach (var tuft in grass)
            {
                Assert.IsTrue(math.all(tuft.Root >= 0 & tuft.Root < size));
                int2 cell = (int2)(tuft.Root / 8);
                bins[cell.x + cell.y * 8]++;
            }
            // 旧布局在每块 8 米见方的地上固定种 16 株，每个两米格只有一株。
            Assert.GreaterOrEqual(bins.Count(n => n == 0), 4);
            Assert.Greater(bins.Max(), 16);
            Assert.IsTrue(grass.GroupBy(t => (int2)(t.Root / 2)).Any(group => group.Count() >= 4));
            Assert.Greater(grass.Select(t => t.Yaw).Distinct().Count(), 16);
            Assert.IsTrue(grass.Any(t => t.Scale.y > t.Scale.x * 1.4f));
            Assert.IsTrue(grass.Any(t => t.Scale.x > t.Scale.y * 1.4f));
        }

        [Test]
        public void CanalGrassCoversTracksImpactButLeavesGapsInFireView()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Unity.Collections.Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            var impact = new float2(139, 114);
            Assert.IsTrue(field.TryHeight(impact, out float y));
            int nearby = 0, occupied = 0;
            foreach (var tuft in ProjectileVisualSystem.GrassCandidates((float2)field.Size))
            {
                float2 delta = tuft.Root - impact;
                if (math.any(math.abs(delta) >= 4)) continue;
                if (!UnitLayerPose.TryFace(ref field, tuft.Root, out float h, out float3 normal) ||
                    h < blob.Value.WaterY + .75f || normal.y < .92f) continue;
                if (math.lengthsq(delta) <= 1.62f * 1.62f && math.abs(h - y) < .7f) nearby++;
                int2 cell = (int2)((delta + 4) / 2);
                occupied |= 1 << (cell.x + 4 * cell.y);
            }
            Assert.GreaterOrEqual(nearby, 2);
            Assert.LessOrEqual(math.countbits(occupied), 12);
        }

        [Test]
        public void CanalScarsPersistBurnNearbyGrassAndLeaveTerrainIntact()
        {
            var cells = Enumerable.Repeat(new MapCell(ElevationTier.Plains), 16 * 8).ToArray();
            var map = new MapBlueprint(new int2(16, 8), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            } });
            using var view = new Viewer(game);
            view.ImpactFrame();
            var visual = view.Visual;
            visual.Update();
            int initial = visual.GreenTufts;
            Assert.Greater(initial, 4);
            Assert.Zero(visual.BurntTufts);
            var point = new float3(24, 0, 14);
            Assert.IsTrue(game.Map.HeightField.TryHeight(point.xz, out point.y));
            At(game, 1).Add(new CombatSample { Tick = 1, Round = Round(1, 10),
                Collision = ProjectileImpact.Terrain, Point = point });
            var before = TickDigest.Capture(game.Manager, game.Match).CsvRow();
            view.Observe();
            visual.Update();
            Assert.AreEqual(before, TickDigest.Capture(game.Manager, game.Match).CsvRow());
            Assert.AreEqual(1, visual.DrawnScars);
            int damaged = ProjectileVisualSystem.GrassCandidates(new float2(64, 32))
                .Count(t => math.distancesq(t.Root, point.xz) <= 1.62f * 1.62f);
            Assert.Greater(damaged, 0);
            Assert.AreEqual(damaged, visual.BurntTufts);
            Assert.AreEqual(initial - damaged, visual.GreenTufts);
            At(game, 1 + 120 * MatchState.TickRate);
            view.Frame(60, 4);
            visual.Update();
            Assert.Zero(visual.DrawnScars);
            Assert.Zero(visual.BurntTufts);
            view.ImpactFrame();
            visual.Update();
            Assert.Zero(visual.ImpactParticleCount);
            Assert.AreEqual(1, visual.DrawnScars);
            Assert.AreEqual(damaged, visual.BurntTufts);
            Assert.IsTrue(game.Map.HeightField.TryHeight(point.xz, out float after));
            Assert.AreEqual(point.y, after);
            for (int i = 0; i < cells.Length; i++) Assert.AreEqual(cells[i], game.Map.Cells[i]);
        }

        [Test]
        public void CanalScarsRejectBeamMissesAirAndCliffFaces()
        {
            var cells = Enumerable.Range(0, 16 * 8).Select(i =>
                new MapCell(i % 16 < 8 ? ElevationTier.Plains : ElevationTier.Plateau)).ToArray();
            var map = new MapBlueprint(new int2(16, 8), 4, MapElevations.Default, MapSymmetry.MirrorZ,
                cells, System.Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            } });
            using var view = new Viewer(game);
            view.ImpactFrame();
            Assert.IsTrue(game.Map.HeightField.TryHeightRange(new float2(32, 14), out var range));
            Assert.AreEqual(new float2(4, 6), range);
            var samples = At(game, 1);
            void Hit(float x, float y, bool beam = false) =>
                samples.Add(new CombatSample { Tick = 1, Round = Round((uint)samples.Length + 1, 10),
                    Collision = ProjectileImpact.Terrain, Point = new float3(x, y, 14), Beam = beam });
            Hit(16, 8, true);
            Hit(18, 4, true);
            Hit(22, 7);
            Hit(32, 5);
            Hit(36, 6.001f);
            view.Observe();
            view.Visual.Update();
            Assert.AreEqual(5, view.Visual.VisibleEvents.Count(e => e.Kind == CombatEventKind.Impact));
            Assert.AreEqual(1, view.Visual.ScarCount);
            Assert.AreEqual(1, view.Visual.DrawnScars);
        }

        [Test]
        public void CanalScarsKeepVisibleRimAndBurntGrassWhenCenterLeavesObliqueView()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            var center = new float3(22.5f, 4, 14);
            At(game, 1).Add(new CombatSample { Tick = 1, Round = Round(1, 10),
                Collision = ProjectileImpact.Terrain, Point = center });
            view.Observe();
            view.ObliqueFrame(center.x);
            view.Visual.Update();
            int burnt = view.Visual.BurntTufts;
            Assert.Greater(burnt, 0);
            var camera = view.ObliqueFrame(center.x + 4.5f);
            Assert.Less(camera.WorldToViewportPoint(center).x, 0);
            Assert.Greater(camera.WorldToViewportPoint(center + new float3(1, 0, 0)).x, 0);
            view.Visual.Update();
            Assert.AreEqual(1, view.Visual.DrawnScars);
            Assert.AreEqual(burnt, view.Visual.BurntTufts);
            view.ObliqueFrame(center.x + 7);
            view.Visual.Update();
            Assert.Zero(view.Visual.DrawnScars);
            Assert.Zero(view.Visual.BurntTufts);
        }

        [Test]
        public void CanalScarsLimitRegionsAndExcludeWaterShieldsAndBodies()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.ImpactFrame();
            var samples = At(game, 1);
            void Hit(float x, float z, ProjectileImpact collision = ProjectileImpact.Terrain, bool water = false)
            {
                samples.Add(new CombatSample { Tick = 1, Round = Round((uint)samples.Length + 1, 10),
                    Point = new float3(x, 4, z), Collision = collision, Water = water });
            }
            for (int i = 0; i < ProjectileVisualSystem.ScarsPerRegion + 2; i++)
                Hit(2 + i % 5 * 2, 2 + i / 5 * 2);
            Hit(22, 10);
            Hit(24, 10, ProjectileImpact.Body);
            Hit(26, 10, ProjectileImpact.Shield);
            Hit(28, 10, water: true);
            view.Observe();
            view.Visual.Update();
            Assert.AreEqual(ProjectileVisualSystem.ScarsPerRegion + 1, view.Visual.ScarCount);
            Assert.AreEqual(view.Visual.ScarCount, view.Visual.DrawnScars);
        }

        [Test]
        public void CanalScarsCheckWholeFootprintMergeAnonymousTwinsAndClearOnPausedSwitch()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            view.ImpactFrame();
            var visual = view.Visual;
            game.Place(game.Units[0], 10, 14);
            var samples = At(game, 1);
            void Incoming(float x, float z = 14, bool beam = false)
            {
                var shot = Round((uint)samples.Length + 1, 50);
                shot.Team = 1;
                shot.SourceSeat = 4;
                samples.Add(new CombatSample { Tick = 1, Round = shot, Beam = beam, Collision = ProjectileImpact.Terrain,
                    Point = new float3(x, 4, z) });
            }
            // 同一处草簇受击两次，观察者后退时焦边越出视野。
            Incoming(12, 11);
            Incoming(12, 11);
            Incoming(13, beam: true);
            Incoming(17); // 中心可见，外缘超出光学视野。
            // 同一区域内的不可见齐射不能挤掉已获准的弹坑。
            for (int i = 0; i < 24; i++) Incoming(3 + i % 8, 2 + i / 8);
            view.Observe();
            visual.Update();
            var endpoint = visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.Impact && e.Point.x == 13);
            Assert.Zero(endpoint.Id);
            Assert.IsFalse(endpoint.Beam);
            Assert.AreEqual(1, visual.ScarCount);
            Assert.AreEqual(2, visual.ScarStrength);
            Assert.Greater(visual.BurntTufts, 0);
            game.Place(game.Units[0], 5, 14);
            visual.Update();
            Assert.Zero(visual.DrawnScars);
            Assert.Zero(visual.BurntTufts);
            game.Place(game.Units[0], 10, 14);
            visual.Update();
            Assert.AreEqual(2, visual.ScarStrength);
            game.Manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
            view.Observe();
            Assert.Zero(visual.ScarCount);
            Assert.Zero(visual.BurntTufts);
            visual.Update();
            Assert.Zero(visual.DrawnScars);
        }

        [Test]
        public void CanalTracksMergeConvoysFadeWakesAndLeaveTerrainIntact()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 111, 111, 113, 118, 114), CombatTestWorld.Funded(4, 13, 3)
            }, terrain: (_, z) => new MapCell(z >= 6 ? ElevationTier.Seabed : ElevationTier.Plains));
            using var view = new Viewer(game);
            view.ImpactFrame();
            var visual = view.Visual;
            var cells = Enumerable.Range(0, game.Map.Cells.Length).Select(i => game.Map.Cells[i]).ToArray();
            void Move(uint tick, float x)
            {
                game.Place(game.Units[1], x, 10);
                game.Place(game.Units[2], x, 10.1f);
                game.Place(game.Units[3], x, 13);
                game.Place(game.Units[4], x, 18);
                game.Place(game.Units[5], x, 26);
                At(game, tick);
                view.Observe();
            }
            Move(1, 20);
            Move(2, 21);
            var before = TickDigest.Capture(game.Manager, game.Match).CsvRow();
            visual.Update();
            Assert.AreEqual(before, TickDigest.Capture(game.Manager, game.Match).CsvRow());
            Assert.AreEqual(4, visual.TrackCount);
            Assert.AreEqual(2, visual.TrackStrength);
            foreach (var kind in new[] { TrackKind.Tread, TrackKind.Tire, TrackKind.Foot, TrackKind.Wake })
                Assert.AreEqual(1, visual.DrawnTracks(kind), kind.ToString());
            At(game, 2 + 2 * MatchState.TickRate);
            visual.Update();
            Assert.AreEqual(0, visual.DrawnTracks(TrackKind.Wake));
            Assert.AreEqual(3, visual.TrackCount);
            At(game, 2 + 45 * MatchState.TickRate);
            visual.Update();
            Assert.Zero(visual.TrackCount);
            for (int i = 0; i < cells.Length; i++) Assert.AreEqual(cells[i], game.Map.Cells[i]);
        }

        [Test]
        public void CanalTracksLimitEachRegionIndependently()
        {
            using var game = Coast();
            using var view = new Viewer(game);
            view.ImpactFrame();
            var tank = game.Units[1];
            uint tick = 0;
            void Move(float x, float z)
            {
                game.Place(tank, x, z);
                At(game, ++tick);
                view.Observe();
            }
            for (int row = 0; row < 6; row++)
            for (int col = 0; col < 13; col++)
                Move(17 + (row % 2 == 0 ? col : 12 - col), 4 + row);
            Assert.AreEqual(ProjectileVisualSystem.TracksPerRegion, view.Visual.TrackCount);
            Move(34, 9);
            Move(35, 9);
            view.Visual.Update();
            Assert.AreEqual(ProjectileVisualSystem.TracksPerRegion + 1, view.Visual.DrawnTracks(TrackKind.Tread));
        }

        [Test]
        public void CanalTracksRequireOpticalContactAndVisibleGroundAndResetOnPausedSwitch()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 111), CombatTestWorld.Funded(4, 13, 3, 175, 113)
            }, configure: a => a.Combat.OpticalRange = 8);
            using var view = new Viewer(game, 0);
            view.ImpactFrame();
            var sensor = game.Units[1];
            var enemy = game.Units[3];
            var m = game.Manager;
            game.Place(sensor, 24, 14);
            void Observe(uint tick, float x, IntelMask mask)
            {
                m.SetComponentData(enemy, new TeamIntel { Team0 = new IntelEcho { Mask = mask } });
                game.Place(enemy, x, 14);
                At(game, tick);
                view.Observe();
            }
            Observe(1, 25, IntelMask.Optical);
            Observe(2, 25.5f, IntelMask.Radar);
            Observe(3, 26, IntelMask.Optical);
            Assert.Zero(view.Visual.TrackCount);
            Observe(4, 27, IntelMask.Optical);
            view.Visual.Update();
            Assert.AreEqual(1, view.Visual.DrawnTracks(TrackKind.Tire));
            game.Place(sensor, 48, 14);
            view.Visual.Update();
            Assert.Zero(view.Visual.DrawnTracks(TrackKind.Tire));
            Observe(5, 28, IntelMask.Optical);
            Observe(6, 29, IntelMask.Optical);
            Assert.AreEqual(1, view.Visual.TrackCount);
            game.Place(sensor, 24, 14);
            view.Visual.Update();
            Assert.AreEqual(1, view.Visual.DrawnTracks(TrackKind.Tire));
            // 印迹中心仍在八米视野内，外缘越界时整条跳过。
            Observe(7, 30.5f, IntelMask.Optical);
            Observe(8, 31.5f, IntelMask.Optical);
            Assert.AreEqual(1, view.Visual.TrackCount);
            m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = 1 });
            view.Observe();
            Assert.Zero(view.Visual.TrackCount);
            Assert.Zero(view.Visual.DrawnTracks(TrackKind.Tire));
        }

        [Test]
        public void CanalTracksNeverProjectSubmergedMovementOntoWater()
        {
            using var game = Coast();
            using var view = new Viewer(game);
            var unit = game.Units[1];
            Assert.IsTrue(game.Catalog.TryGetById(104, out var sub));
            game.Manager.SetComponentData(unit, sub.Identity);
            for (uint tick = 1; tick <= 3; tick++)
            {
                game.Manager.SetComponentData(unit, new UnitPose
                    { Position = new float2(24 + tick, 26), Elevation = game.Map.WaterY - 1 });
                At(game, tick);
                view.Observe();
            }
            Assert.Zero(view.Visual.TrackCount);
        }

        static Projectile Round(uint id, float x, uint launch = 1) => new()
        {
            ShotId = id, LaunchTick = launch, Origin = new float3(x, 8, 14),
            Velocity = new float3(6, 0, 0), Lifetime = 2
        };

        [Test]
        public void ImpactBudgetClipsAcrossTilesRollsBackAndCountsOverdraw()
        {
            var budget = new ProjectileVisualSystem.ImpactBudget();
            budget.Reset(256, 512);
            bool Reserve(params RectInt[] areas) => budget.TryReserve(areas, areas.Length);
            var half = new RectInt(0, 0, 128, 64);
            var pixel = new RectInt(0, 0, 1, 1);
            Assert.IsTrue(Reserve(half));
            Assert.IsFalse(Reserve(new RectInt(128, 0, 4, 4), pixel));
            Assert.AreEqual(8192, budget.Pixels);
            Assert.IsTrue(Reserve(new RectInt(128, 0, 128, 64)));
            Assert.IsFalse(Reserve(new RectInt(0, 128, 128, 26)));
            Assert.AreEqual(16384, budget.Pixels);
            budget.Reset(260, 256);
            Assert.IsTrue(Reserve(new RectInt(254, 0, 20, 64)));
            Assert.AreEqual(384, budget.Pixels);
            Assert.IsFalse(Reserve(new RectInt(256, 0, 1, 1)));
            budget.Reset(0, 0);
            budget.Reset(256, 256);
            Assert.IsTrue(Reserve(half));
        }

        [Test]
        public void ImpactPoolDrawsFourMediaOnceAndExpiresWithoutNewShots()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.ImpactFrame();
            var samples = At(game, 1);
            void Add(uint id, ProjectileImpact collision, bool water = false) =>
                samples.Add(new CombatSample { Tick = 1, Round = Round(id, 10), Collision = collision,
                    Water = water, Point = new float3(10 + id * 8, 8, 14) });
            Add(1, ProjectileImpact.Body);
            Add(2, ProjectileImpact.Terrain);
            Add(3, ProjectileImpact.Terrain, true);
            Add(4, ProjectileImpact.Shield);
            view.Observe();
            view.Visual.Update();
            Assert.AreEqual(4, view.Visual.ActiveImpacts.Count);
            Assert.AreEqual(8 + 5 + 7 + 1, view.Visual.ImpactParticleCount);
            int area = view.Visual.ImpactPixels;
            Assert.Positive(area);
            view.Visual.Update();
            Assert.AreEqual(area, view.Visual.ImpactPixels);
            Assert.AreEqual(21, view.Visual.ImpactParticleCount);
            At(game, 32);
            view.Observe();
            view.Visual.Update();
            Assert.Zero(view.Visual.ImpactParticleCount);
            Assert.Zero(view.Visual.ImpactPixels);
        }

        [Test]
        public void ImpactPoolKeepsAnonymousTwinsAndClearsOnSightLossAndPausedSwitch()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            view.ImpactFrame();
            game.Place(game.Units[0], 10, 14);
            void Volley(uint tick)
            {
                var samples = At(game, tick);
                for (uint i = 1; i <= ProjectileVisualSystem.EffectLimit + 2; i++)
                {
                    var incoming = Round(i, 50, tick);
                    incoming.Team = 1;
                    incoming.SourceSeat = 4;
                    samples.Add(new CombatSample { Tick = tick, Round = incoming, Collision = ProjectileImpact.Terrain,
                        Point = new float3(i <= ProjectileVisualSystem.EffectLimit ? 40 : 12, 4, 14) });
                }
                view.Observe();
                view.Visual.Update();
                Assert.AreEqual(2, view.Visual.ActiveImpacts.Count);
                Assert.IsTrue(view.Visual.ActiveImpacts.All(e => e.Id == 0));
                Assert.AreEqual(10, view.Visual.ImpactParticleCount);
            }
            Volley(1);
            view.Visual.Update();
            Assert.AreEqual(10, view.Visual.ImpactParticleCount);
            game.Place(game.Units[0], 40, 14);
            view.Visual.Update();
            Assert.Zero(view.Visual.ImpactParticleCount);
            Assert.Zero(view.Visual.ImpactPixels);
            game.Place(game.Units[0], 10, 14);
            view.Visual.Update();
            Assert.Zero(view.Visual.ImpactParticleCount);
            Volley(2);
            game.Manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
            view.Observe();
            Assert.Zero(view.Visual.ImpactParticleCount);
            Assert.Zero(view.Visual.ImpactPixels);
        }

        [Test]
        public void ImpactPoolPrioritizesNewStrategicAndCriticalHitsOverLingeringDust()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.ImpactFrame();
            var point = new float3(20, 4, 14);
            var samples = At(game, 1);
            for (uint id = 1; id <= 200; id++)
                samples.Add(new CombatSample { Tick = 1, Point = point, Round = Round(id, 20),
                    Collision = ProjectileImpact.Terrain });
            view.Observe();
            view.Visual.Update();
            Assert.That(view.Visual.ActiveImpacts.Count, Is.InRange(1, 199));
            samples = At(game, 2);
            var missile = Round(201, 20, 2);
            missile.StrategicTier = StrategicMissileTier.Strategic;
            samples.Add(new CombatSample { Tick = 2, Point = point, Round = missile, Collision = ProjectileImpact.Terrain });
            samples.Add(new CombatSample { Tick = 2, Point = point, Round = Round(202, 20, 2),
                Identity = new UnitIdentity { Tier = TechTier.T3 }, Collision = ProjectileImpact.Body });
            view.Observe();
            view.Visual.Update();
            CollectionAssert.AreEquivalent(new uint[] { 201, 202 }, view.Visual.ActiveImpacts.Take(2).Select(e => e.Id));
        }

        [Test]
        public void TracerInterpolatesOnlyWithinPublishedSegmentAndScalesAcrossThreeDistances()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            var shot = Round(1, 30);
            shot.Velocity.x = 120;
            At(game, 1).Add(new CombatSample { Tick = 1, Round = shot });
            view.Frame(30, 5);
            view.Observe();
            var visual = view.Visual;
            visual.Update();
            Assert.AreEqual(30, visual.BodyMatrix(0, 0).m03, .001f);
            Assert.Zero(visual.TrailCount);
            var world = game.Manager.World;
            world.SetTime(new Unity.Core.TimeData(world.Time.ElapsedTime + .5 / MatchState.TickRate, 0));
            float previous = 0;
            foreach (float size in new[] { 5f, 10f, 24f })
            {
                view.Frame(30, size);
                visual.Update();
                var body = visual.BodyMatrix(0, 0);
                Assert.AreEqual(32, body.m03, .001f);
                Assert.Greater(body.lossyScale.x, previous);
                previous = body.lossyScale.x;
                Assert.AreEqual(1, visual.TrailCount);
                var trail = visual.TrailMatrix(0);
                Assert.AreEqual(32, trail.m03, .001f);
                Assert.That(trail.MultiplyPoint3x4(Vector3.back).x, Is.InRange(29.999f, 31f));
                Assert.AreEqual(1, visual.FlashCount);
                Assert.AreEqual(size == 5 ? 1 : 0, visual.PatchCount);
            }
        }

        [Test]
        public void TickBoundaryKeepsAuthorizedBendsAtProductionSpeeds()
        {
            foreach (float speed in new[] { 24f, 28f, 40f })
            {
                using var game = Scene();
                using var view = new Viewer(game);
                var shot = Round(1, 30);
                shot.Velocity.x = speed;
                shot.Gravity = 90;
                var visual = view.Visual;
                for (uint tick = 1; tick <= 3; tick++)
                {
                    At(game, tick).Add(new CombatSample { Tick = tick, Round = shot });
                    view.Observe();
                    foreach (float size in new[] { 10f, 24f })
                    {
                        view.Frame(30, size);
                        visual.Update();
                        Assert.AreEqual((int)tick - 1, visual.TrailCount);
                        for (int i = 0; i < visual.TrailCount; i++)
                        {
                            float age = ((int)tick - 1 - i) / (float)MatchState.TickRate;
                            var trail = visual.TrailMatrix(i);
                            Vector3 end = shot.PositionAt(age);
                            Vector3 start = shot.PositionAt(age - 1f / MatchState.TickRate);
                            Assert.Less(Vector3.Distance(end, trail.MultiplyPoint3x4(Vector3.zero)), .001f);
                            // 长度上限可截短最老的一段，但不能把折线替换成弦。
                            Vector3 tail = trail.MultiplyPoint3x4(Vector3.back);
                            Assert.Greater(Vector3.Dot((end - start).normalized, (end - tail).normalized), .99999f);
                            Assert.LessOrEqual(Vector3.Distance(end, tail), Vector3.Distance(end, start) + .001f);
                        }
                    }
                }
            }
        }

        [Test]
        public void RevokedTailCannotReturnAfterSightLossPointOnlyFlightOrSkippedTick()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            view.Frame(30, 24);
            var visual = view.Visual;
            var shot = Round(1, 30);
            shot.Velocity.x = 24;
            game.Place(game.Units[0], 26, 14);
            At(game, 1).Add(new CombatSample { Tick = 1, Round = shot });
            view.Observe();
            visual.Update();
            void Advance(uint tick)
            {
                At(game, tick);
                view.Observe();
                visual.Update();
            }
            Advance(2);
            Assert.AreEqual(1, visual.TrailCount);
            // 本刻 30.8 至 31.6 米仍可见，前一段起点已失视。
            game.Place(game.Units[0], 38.5f, 14);
            visual.Update();
            Assert.AreEqual(1, visual.TracerCount);
            Assert.Zero(visual.TrailCount);
            game.Place(game.Units[0], 26, 14);
            visual.Update();
            Assert.Zero(visual.TrailCount);
            game.Place(game.Units[0], 24, 14);
            Advance(3);
            var point = visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.Flight);
            Assert.AreEqual(point.Point, point.SegmentEnd);
            Assert.Zero(visual.TrailCount);
            game.Place(game.Units[0], 30, 14);
            Advance(4);
            Assert.Zero(visual.TrailCount);
            Advance(5);
            Assert.AreEqual(1, visual.TrailCount);
            Advance(7);
            Assert.Zero(visual.TrailCount);
            Advance(8);
            Assert.AreEqual(1, visual.TrailCount);
            game.Manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
            view.Observe();
            Assert.Zero(visual.TrailCount);
        }

        [Test]
        public void CoincidentEndpointsCannotJoinDifferentOrZeroShotIds()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            for (uint tick = 1; tick <= 2; tick++)
            {
                var samples = At(game, tick);
                foreach (uint id in new[] { 0u, tick })
                {
                    var shot = Round(id, 30);
                    shot.Velocity.x = 28;
                    samples.Add(new CombatSample { Tick = tick, Round = shot });
                }
                view.Observe();
                view.Visual.Update();
                Assert.AreEqual(2, view.Visual.TracerCount);
                Assert.Zero(view.Visual.TrailCount);
            }
        }

        [Test]
        public void TrailInstancesStayBoundedAtBodyCapacity()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.Frame(30, 24);
            var world = game.Manager.World;
            for (uint tick = 1; tick <= 5; tick++)
            {
                var samples = At(game, tick);
                for (uint id = 1; id <= ProjectileVisualSystem.BodyLimit + 1; id++)
                {
                    var shot = Round(id, 30);
                    shot.Velocity.x = 24;
                    shot.Damage = 80;
                    samples.Add(new CombatSample { Tick = tick, Round = shot });
                }
                view.Observe();
                world.SetTime(new Unity.Core.TimeData(world.Time.ElapsedTime + .5 / MatchState.TickRate, 0));
                view.Visual.Update();
                Assert.AreEqual(ProjectileVisualSystem.BodyLimit, view.Visual.TracerCount);
                Assert.AreEqual(ProjectileVisualSystem.BodyLimit * math.min(4, (int)tick), view.Visual.TrailCount);
            }
        }

        [Test]
        public void DenseFireShortensOnlySmallTracersAndShrinksTheirPatches()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.Frame(30, 5);
            var samples = At(game, 1);
            for (uint i = 1; i <= ProjectileVisualSystem.FlashLimit; i++)
            {
                var shot = Round(i, 30);
                shot.Velocity.x = 120;
                if (i == 2) shot.SplashRadius = 2;
                samples.Add(new CombatSample { Tick = 1, Round = shot });
            }
            view.Observe();
            var world = game.Manager.World;
            world.SetTime(new Unity.Core.TimeData(world.Time.ElapsedTime + .5 / MatchState.TickRate, 0));
            var visual = view.Visual;
            visual.Update();
            Assert.AreEqual(ProjectileVisualSystem.FlashLimit, visual.PatchCount);
            Assert.AreEqual(visual.FlashCount, visual.TrailCount);
            Assert.Less(visual.TrailMatrix(0).lossyScale.z, visual.TrailMatrix(1).lossyScale.z);
            Assert.Less(visual.PatchMatrix(0).lossyScale.x, visual.PatchMatrix(1).lossyScale.x);
        }

        [Test]
        public void GroundDiskRequiresFullSightTwiceAndPausedSwitchClearsAllInstances()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            view.Frame(30, 5);
            var visual = view.Visual;
            var m = game.Manager;
            void ObserveAt(uint tick, float x)
            {
                game.Place(game.Units[0], x, 14);
                var shot = Round(tick, 30, tick);
                shot.Velocity.x = 60;
                At(game, tick).Add(new CombatSample { Tick = tick, Round = shot });
                view.Observe();
                m.World.SetTime(new Unity.Core.TimeData(m.World.Time.ElapsedTime + .5 / MatchState.TickRate, 0));
            }
            ObserveAt(1, 23);
            game.Place(game.Units[0], 26, 14);
            visual.Update();
            Assert.AreEqual(1, visual.FlashCount);
            Assert.Zero(visual.PatchCount);
            Assert.Zero(visual.TrailCount);
            Assert.AreEqual(30, visual.BodyMatrix(0, 0).m03, .001f);
            At(game, 2);
            view.Observe();
            ObserveAt(3, 26);
            game.Place(game.Units[0], 23, 14);
            visual.Update();
            Assert.AreEqual(1, visual.FlashCount);
            Assert.Zero(visual.PatchCount);
            Assert.Zero(visual.TrailCount);
            game.Place(game.Units[0], 26, 14);
            visual.Update();
            Assert.AreEqual(1, visual.PatchCount);
            Assert.AreEqual(1, visual.TrailCount);
            m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = 1 });
            view.Observe();
            Assert.IsEmpty(visual.VisibleEvents);
            Assert.Zero(visual.TracerCount);
            Assert.Zero(visual.FlashCount);
            Assert.Zero(visual.TrailCount);
            Assert.Zero(visual.PatchCount);
        }

        [Test]
        public void CanalQualitySwitchChangesDrawCountsWithoutChangingTickDigest()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.ImpactFrame();
            var budget = view.Visual.Budget;
            Assert.AreEqual(CanalQuality.Balanced, budget.Requested);
            var samples = At(game, 1);
            for (uint i = 1; i <= 400; i++)
                samples.Add(new CombatSample { Tick = 1, Round = Round(i, 12) });
            view.Observe();
            var digest = TickDigest.Capture(game.Manager, game.Match).CsvRow();
            foreach (var (quality, count) in new[] { (CanalQuality.Performance, 128), (CanalQuality.Balanced, 256),
                (CanalQuality.High, 320), (CanalQuality.Showcase, 384) })
            {
                budget.Select(quality);
                view.Visual.Update();
                Assert.AreEqual(count, view.Visual.TracerCount);
                Assert.AreEqual(count / 8, view.Visual.FlashCount);
                Assert.AreEqual(400 - count, budget.LastFrame.BodiesSkipped);
                Assert.AreEqual(400 - count / 8, budget.LastFrame.FlashesSkipped);
                Assert.AreEqual(digest, TickDigest.Capture(game.Manager, game.Match).CsvRow());
            }
        }

        [Test]
        public void CanalPerformanceReservesStrategicAndCoreFeedbackBeforeDenseFire()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.ImpactFrame();
            var visual = view.Visual;
            visual.Budget.Select(CanalQuality.Performance);
            var samples = At(game, 1);
            for (uint i = 1; i <= 300; i++)
                samples.Add(new CombatSample { Tick = 1, Round = Round(i, 32), Point = new float3(32, 4, 14),
                    Identity = new UnitIdentity { Tier = TechTier.T3 }, Collision = ProjectileImpact.Body });
            var missile = Round(301, 10);
            missile.StrategicTier = StrategicMissileTier.Strategic;
            samples.Add(new CombatSample { Tick = 1, Round = missile, Point = new float3(10, 4, 14),
                Collision = ProjectileImpact.Body });
            samples.Add(new CombatSample { Tick = 1, Round = Round(302, 12), Point = new float3(12, 4, 14),
                Identity = new UnitIdentity { Flags = UnitIdentity.CommandCoreFlag }, Collision = ProjectileImpact.Body });
            view.Observe();
            visual.Update();
            Assert.IsTrue(visual.VisibleEvents.Any(e => e.Kind == CombatEventKind.Flight && e.Id == 301));
            Assert.IsTrue(visual.VisibleEvents.Any(e => e.IsLaunch && e.Id == 301));
            CollectionAssert.AreEquivalent(new uint[] { 301, 302 }, visual.ActiveImpacts.Take(2).Select(e => e.Id));
            Assert.AreEqual(302 - 256, visual.Budget.LastFrame.EffectsSkipped);
            var row = visual.Budget.LastFrame;
            Assert.AreEqual(256, visual.ActiveImpacts.Count + row.ImpactsSkipped + row.AreaRejected);
            Assert.LessOrEqual(visual.ActiveImpacts.Count, 64);
        }

        [Test]
        public void CanalBudgetFavorsFocusAndProjectedSizeWithinSamePriority()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            view.ImpactFrame();
            view.Visual.Budget.Select(CanalQuality.Performance);
            var samples = At(game, 1);
            for (uint i = 1; i <= 128; i++) samples.Add(new CombatSample { Tick = 1, Round = Round(i, 12) });
            samples.Add(new CombatSample { Tick = 1, Round = Round(129, 32) });
            var larger = Round(130, 12);
            larger.Damage = 80;
            samples.Add(new CombatSample { Tick = 1, Round = larger });
            view.Observe();
            view.Visual.Update();
            var flights = view.Visual.VisibleEvents.Where(e => e.Kind == CombatEventKind.Flight).Select(e => e.Id).ToArray();
            Assert.AreEqual(128, flights.Length);
            CollectionAssert.Contains(flights, 129u);
            CollectionAssert.Contains(flights, 130u);
        }

        [Test]
        public void CanalSlowFramesConvergeDownwardAndRecordEveryTransition()
        {
            var budget = new CanalBudget();
            budget.Select(CanalQuality.Showcase);
            int changes = 0;
            budget.Recorded += row =>
            {
                if (row.Before == row.Effective) return;
                changes++;
                Assert.AreEqual(CanalQuality.Showcase, row.Requested);
                Assert.AreEqual((int)row.Before - 1, (int)row.Effective);
                Assert.AreEqual(30f, row.FrameMs);
            };
            int frame = 0;
            void Draw(float ms)
            {
                budget.Begin(1, ++frame, ms);
                budget.End();
            }
            Draw(150);
            Draw(10);
            for (int i = 0; i < 11; i++) Draw(30);
            Draw(19);
            Assert.Zero(changes);
            Draw(30);
            Assert.AreEqual(CanalQuality.High, budget.Effective);
            for (int i = 0; i < 100; i++) Draw(10);
            Assert.AreEqual(CanalQuality.High, budget.Effective);
            for (int i = 0; i < 50; i++) Draw(30);
            Assert.AreEqual(3, changes);
            Assert.AreEqual(CanalQuality.Performance, budget.Effective);
            budget.Select(CanalQuality.Balanced);
            Assert.AreEqual(CanalQuality.Balanced, budget.Effective);
        }

        [Test]
        public void BodyOverflowCannotStarveLaterFlashOrStrategicRoundAndDropEntersOnce()
        {
            using var game = Scene();
            using var view = new Viewer(game);
            var samples = At(game, 2);
            for (uint i = 300; i > 0; i--)
                samples.Add(new CombatSample { Tick = 2, Round = Round(i, 10, 0) });
            var missile = Round(301, 20, 2);
            missile.StrategicTier = StrategicMissileTier.Strategic;
            samples.Add(new CombatSample { Tick = 2, Round = missile });
            var drop = Round(302, 30, 2);
            drop.LaunchHeight = 10;
            drop.Origin.y = game.Map.WaterY - 1;
            drop.DropSeconds = 1f / MatchState.TickRate;
            drop.Waterborne = true;
            samples.Add(new CombatSample { Tick = 2, Round = drop });
            view.Observe();
            view.Visual.Update();
            Assert.AreEqual(ProjectileVisualSystem.BodyLimit, view.Visual.TracerCount);
            Assert.AreEqual(2, view.Visual.FlashCount);
            var events = view.Visual.VisibleEvents;
            Assert.AreEqual(301u, events.First(e => e.Kind == CombatEventKind.Flight).Id);
            Assert.AreEqual(1u, events.Where(e => e.Kind == CombatEventKind.Flight).Skip(1).First().Id);
            Assert.AreEqual(game.Map.WaterY, events.Single(e => e.Kind == CombatEventKind.WaterEntry).Point.y);
            At(game, 3).Add(new CombatSample { Tick = 3, Round = drop });
            view.Observe();
            view.Visual.Update();
            Assert.IsFalse(events.Any(e => e.Kind == CombatEventKind.WaterEntry));
        }

        static CombatTestWorld Coast()
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 111), CombatTestWorld.Funded(4, 13, 3)
            }, terrain: (_, z) => new MapCell(z >= 6 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: asset => asset.Combat.OpticalRange = 8);
            game.Manager.SetComponentData(game.Units[1], new UnitPose { Position = new float2(30, 26), Elevation = 7 });
            return game;
        }

        [Test]
        public void SeabedImpactAndTraceStayUnderwaterAndBehindRidges()
        {
            var cells = new MapCell[17 * 8];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / 17 < 5 ? ElevationTier.Plains :
                    i % 17 == 8 ? ElevationTier.Shallows : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(17, 8), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 111), CombatTestWorld.Funded(4, 13, 3)
            } }, configure: a => a.Combat.OpticalRange = 10);
            using var view = new Viewer(game, 0);
            var m = game.Manager;
            var sensor = game.Units[1];
            Assert.IsTrue(game.Catalog.TryGetById(104, out var sub));
            m.SetComponentData(sensor, sub.Identity);
            m.SetComponentData(sensor, new UnitPose { Position = new float2(30, 26), Elevation = -8 });
            var near = new float3(28.5f, 0, 26);
            var far = new float3(38, 0, 26);
            Assert.IsTrue(game.Map.HeightField.TryHeight(near.xz, out near.y));
            Assert.IsTrue(game.Map.HeightField.TryHeight(far.xz, out far.y));
            var samples = At(game, 1);
            samples.Add(new CombatSample { Tick = 1, Round = Round(20, 10), Collision = ProjectileImpact.Terrain, Point = near });
            samples.Add(new CombatSample { Tick = 1, Round = Round(21, 10), Collision = ProjectileImpact.Terrain, Point = far });
            view.Observe();
            view.Visual.Update();
            Assert.AreEqual(near, view.Visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.Impact).Point);
            Assert.IsTrue(view.Visual.TryObserveTrace(sensor, near, out var trace));
            Assert.IsFalse(view.Visual.TryObserveTrace(sensor, far, out _));
            m.SetComponentData(sensor, new UnitPose { Position = new float2(30, 26), Elevation = game.Map.WaterY, Surfaced = true });
            At(game, 2);
            view.Observe();
            Assert.IsFalse(view.Visual.CanDisplay(trace));
            Assert.IsFalse(view.Visual.TryObserveTrace(sensor, near, out _));
        }

        [TestCase(1, true, true)]
        [TestCase(2, true, true)]
        [TestCase(2, true, false)]
        [TestCase(2, false, true)]
        public void EnemyFlightRequiresAuthorizedLaunchKnownDeathAndContinuousSight(int deathTick,
            bool sawLaunch, bool sawDeath)
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            var m = game.Manager;
            var shooter = game.Units[1];
            game.Place(game.Units[0], 10, 14);
            game.Place(shooter, 12, 14);
            var optical = new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Optical } };
            m.SetComponentData(shooter, sawLaunch ? optical : default);
            var shot = Round(32, 12);
            shot.SourceId = m.GetComponentData<SimId>(shooter).Value;
            shot.Team = 1;
            shot.SourceSeat = 4;
            var dead = new CombatSample { Tick = (uint)deathTick, Unit = shot.SourceId,
                Owner = m.GetComponentData<UnitSeatTeam>(shooter), Subject = shooter, Pose = game.Pose(1),
                Identity = m.GetComponentData<UnitIdentity>(shooter), Intel = sawDeath ? optical : default };
            for (uint tick = 1; tick <= 3; tick++)
            {
                if (tick == deathTick)
                {
                    m.RemoveComponent<TeamIntel>(shooter);
                    m.RemoveComponent<Health>(shooter);
                    m.AddComponent<Wreckage>(shooter);
                }
                var samples = At(game, tick);
                samples.Add(new CombatSample { Tick = tick, Round = shot });
                if (tick == deathTick) samples.Add(dead);
                view.Observe();
                view.Visual.Update();
                bool expected = sawLaunch && (tick < deathTick || sawDeath);
                Assert.AreEqual(expected, view.Visual.VisibleEvents.Any(e => e.Kind == CombatEventKind.Flight));
                Assert.IsTrue(view.Visual.VisibleEvents.All(e => e.Kind != CombatEventKind.Flight ||
                    e.Source == 0 && e.Subject == Entity.Null));
            }
            if (!sawLaunch || !sawDeath) return;
            var flight = view.Visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.Flight);
            if (deathTick == 1)
            {
                m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
                view.Observe();
                m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = 0 });
                view.Observe();
            }
            else
            {
                game.Place(game.Units[0], 40, 14);
                view.Visual.Update();
                game.Place(game.Units[0], 10, 14);
            }
            Assert.IsFalse(view.Visual.CanDisplay(flight));
            At(game, 4).Add(new CombatSample { Tick = 4, Round = shot });
            view.Observe();
            view.Visual.Update();
            Assert.IsFalse(view.Visual.VisibleEvents.Any(e => e.Kind == CombatEventKind.Flight));
        }

        [Test]
        public void VisibleEnemyBeamLaunchDoesNotAuthorizeHiddenEnd()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            var m = game.Manager;
            game.Place(game.Units[0], 10, 14);
            game.Place(game.Units[1], 12, 14);
            m.SetComponentData(game.Units[1], new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Optical } });
            var samples = At(game, 1);
            var beams = m.GetBuffer<LaserLance>(game.Match);
            foreach (uint hit in new uint[] { 0, 77 })
            {
                var shot = Round(41 + hit, 12);
                shot.Team = 1;
                shot.SourceSeat = 4;
                shot.SourceId = m.GetComponentData<SimId>(game.Units[1]).Value;
                var point = new float3(40, 4, 14);
                beams.Add(new LaserLance { Tick = 1, ShotId = shot.ShotId, SourceId = shot.SourceId,
                    Start = shot.Origin, End = point, HitId = hit });
                samples.Add(new CombatSample { Tick = 1, Beam = true, Round = shot, Unit = hit, Point = point,
                    Collision = hit == 0 ? ProjectileImpact.Terrain : ProjectileImpact.Body });
            }
            view.Observe();
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            Assert.AreEqual(2, events.Count);
            Assert.IsTrue(events.All(e => e.IsLaunch && math.all(e.Direction == 0) &&
                math.all(e.Point == e.SegmentEnd) && e.Point.x == 12));
            m.SetComponentData(game.Units[1], default(TeamIntel));
            view.Visual.Update();
            Assert.IsEmpty(events);
        }

        [Test]
        public void LiveSeabedAndSurfacedSensorsDoNotShareDryGroundSight()
        {
            using var game = Coast();
            using var view = new Viewer(game, 0);
            var observer = game.Units[1];
            var dry = new float3(30, 8, 23);
            var sea = new float3(30, 5, 28);
            void Set(uint tick, ushort type, bool surfaced)
            {
                Assert.IsTrue(game.Catalog.TryGetById(type, out var def));
                var id = def.Identity;
                id.Domain = surfaced ? CombatDomain.SeaSurface : CombatDomain.Submerged;
                game.Manager.SetComponentData(observer, id);
                game.Manager.SetComponentData(observer, new UnitPose { Position = new float2(30, 26),
                    Elevation = surfaced ? game.Map.WaterY : 2, Surfaced = surfaced });
                At(game, tick);
                view.Observe();
            }
            Set(1, 118, false);
            Assert.IsTrue(view.Visual.TryObserveTrace(observer, sea, out _));
            Assert.IsFalse(view.Visual.TryObserveTrace(observer, dry, out _));
            Set(2, 104, true);
            Assert.IsTrue(view.Visual.TryObserveTrace(observer, dry, out _));
            Assert.IsTrue(view.Visual.TryObserveTrace(observer, new float3(36, 5, 26), out _));
        }

        [TestCase(CombatDomain.SeaSurface)]
        [TestCase(CombatDomain.Air)]
        public void IdentifiedShallowHitAndDeathUseHalfRangeAndNeverRevealDeepHull(CombatDomain domain)
        {
            using var game = Coast();
            using var view = new Viewer(game, 0);
            var id = game.Manager.GetComponentData<UnitIdentity>(game.Units[1]);
            id.Domain = domain;
            game.Manager.SetComponentData(game.Units[1], id);
            var samples = At(game, 1);
            void Hit(uint unit, HeightBand band, float x)
            {
                var sample = new CombatSample { Tick = 1, Round = Round(unit, 10), Unit = unit, Band = band,
                    Identity = new UnitIdentity { UnitId = 104, Domain = CombatDomain.Submerged },
                    Owner = new UnitSeatTeam { TeamIndex = 1, SeatIndex = 4 },
                    Intel = new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Optical } },
                    Pose = new UnitPose { Position = new float2(x, 26), Elevation = 2 },
                    Point = new float3(x, 2, 26), Collision = ProjectileImpact.Body };
                samples.Add(sample);
                sample.Collision = ProjectileImpact.None;
                sample.Round = default;
                samples.Add(sample);
            }
            Hit(70, HeightBand.Shallow, 33);
            Hit(71, HeightBand.Deep, 33);
            Hit(72, HeightBand.Shallow, 35);
            view.Observe();
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            Assert.AreEqual(70u, events.Single(e => e.Kind == CombatEventKind.Impact).Id);
            Assert.AreEqual(70u, events.Single(e => e.Kind == CombatEventKind.Death).Id);
        }

        [Test]
        public void HiddenLauncherLeavesOnlyAnonymousVisibleEndpoints()
        {
            using var game = Coast();
            using var view = new Viewer(game, 0);
            var samples = At(game, 1);
            var incoming = Round(80, 60);
            incoming.Team = 1;
            incoming.SourceSeat = 4;
            incoming.SourceId = 9999;
            incoming.StrategicTier = StrategicMissileTier.Strategic;
            var row = new CombatSample { Tick = 1, Round = incoming, Point = new float3(31, 7, 26),
                Unit = 2, Subject = game.Units[1], Collision = ProjectileImpact.Body };
            samples.Add(row);
            row.Round.ShotId++;
            row.Collision = ProjectileImpact.AntiMissile;
            samples.Add(row);
            row.Round.ShotId++;
            row.Unit = 0;
            row.Subject = Entity.Null;
            row.Point.y = game.Map.WaterY;
            row.Collision = ProjectileImpact.Terrain;
            row.Water = true;
            samples.Add(row);
            view.Observe();
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            CollectionAssert.AreEquivalent(new[] { CombatEventKind.Impact, CombatEventKind.Intercept,
                CombatEventKind.WaterEntry }, events.Select(e => e.Kind));
            Assert.IsTrue(events.All(e => e.Id == 0 && e.Source == 0 && e.SortId == 0 &&
                e.Seat == byte.MaxValue && e.Tier == StrategicMissileTier.None && math.all(e.Direction == 0)));
            Assert.Zero(view.Visual.TracerCount + view.Visual.TrailCount + view.Visual.FlashCount + view.Visual.PatchCount);
        }

        [Test]
        public void SameTickDeadShooterAndBeamKeepLaunchButEnemySiteOnlyShowsShell()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            game.Place(game.Units[0], 10, 14);
            var samples = At(game, 1);
            var enemy = Round(90, 12);
            enemy.SourceId = 99;
            enemy.SourceSeat = 4;
            enemy.Team = 1;
            samples.Add(new CombatSample { Tick = 1, Round = enemy });
            var dead = new CombatSample { Tick = 1, Unit = 99, Owner = new UnitSeatTeam { TeamIndex = 1, SeatIndex = 4 },
                Intel = new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Optical } },
                Pose = new UnitPose { Position = new float2(12, 14), Elevation = 7 } };
            samples.Add(dead);
            var beam = dead;
            beam.Round = Round(91, 10);
            beam.Beam = true;
            beam.Collision = ProjectileImpact.Body;
            beam.Point = dead.Pose.Center;
            samples.Add(beam);
            samples.Add(new CombatSample { Tick = 1, Round = Round(92, 10), Beam = true,
                Collision = ProjectileImpact.Terrain, Point = new float3(11, 4, 14) });
            dead.Unit = 100;
            dead.Site = true;
            dead.Identity = new UnitIdentity { UnitId = 175, Tier = TechTier.T3, Flags = UnitIdentity.CommandCoreFlag };
            dead.Turret.WorldYawRadians = 1;
            samples.Add(dead);
            view.Observe();
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            CollectionAssert.AreEquivalent(new uint[] { 90, 91, 92 }, events.Where(e => e.IsLaunch).Select(e => e.Id));
            Assert.AreEqual(2, events.Count(e => e.Kind == CombatEventKind.Impact));
            var shell = events.Single(e => e.Kind == CombatEventKind.Death && e.Id == 100);
            Assert.Zero(shell.UnitType);
            Assert.Zero(shell.Turret.WorldYawRadians);
            Assert.IsFalse(shell.Important);
        }

        [Test]
        public void VisibleEndsDoNotAuthorizeFlightAcrossNarrowCliffCorner()
        {
            var cells = new MapCell[16 * 8];
            System.Array.Fill(cells, new MapCell(ElevationTier.Plains));
            cells[4 * 16 + 4] = cells[4 * 16 + 11] = new MapCell(ElevationTier.Plateau);
            var map = new MapBlueprint(new int2(16, 8), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            } });
            using var view = new Viewer(game, 0);
            var eye = new UnitPose { Position = new float2(13.5f), Elevation = 5.5f };
            game.Manager.SetComponentData(game.Units[0], eye);
            var shot = Round(11, 16);
            shot.Origin = new float3(15.8f, 5.5f, 16.11f);
            shot.Velocity = new float3(9, 0, -9);
            var end = shot.PositionAt(1f / MatchState.TickRate);
            Assert.IsTrue(IntelQuery.OpticalVisible(ref game.Map, eye.Center, shot.Origin, 8));
            Assert.IsTrue(IntelQuery.OpticalVisible(ref game.Map, eye.Center, end, 8));
            Assert.IsFalse(IntelQuery.OpticalVisible(ref game.Map, eye.Center, new float3(16.005f, 5.5f, 16.005f), 8));
            At(game, 1).Add(new CombatSample { Tick = 1, Round = shot });
            view.Observe();
            view.Visual.Update();
            var flight = view.Visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.Flight);
            Assert.AreEqual(flight.Point, flight.SegmentEnd);
            Assert.Zero(view.Visual.TrailCount);
            view.Frame(14, 5);
            game.Manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
            view.Observe();
            var launches = At(game, 2);
            shot.LaunchTick = 2;
            launches.Add(new CombatSample { Tick = 2, Round = shot });
            launches.Add(new CombatSample { Tick = 2, Round = Round(12, 12, 2) });
            view.Observe();
            view.Visual.Update();
            Assert.AreEqual(2, view.Visual.FlashCount);
            Assert.AreEqual(1, view.Visual.PatchCount);
            Assert.AreEqual(12, view.Visual.PatchMatrix(0).m03, .001f);
        }

        [Test]
        public void TwoSightCirclesCannotBridgeFourTenthsOfUnobservedFlight()
        {
            using var game = Coast();
            using var view = new Viewer(game, 0);
            game.Place(game.Units[0], 10, 14);
            game.Place(game.Units[1], 26.4f, 14);
            var shot = Round(1, 17.95f);
            shot.Velocity.x = 15;
            At(game, 1).Add(new CombatSample { Tick = 1, Round = shot });
            view.Observe();
            view.Visual.Update();
            var flight = view.Visual.VisibleEvents.Single(e => e.Kind == CombatEventKind.Flight);
            Assert.AreEqual(flight.Point, flight.SegmentEnd);
        }

        [Test]
        public void FlightRequiresBothSightChecksAndNeverDisclosesAnUnidentifiedHull()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            game.Place(game.Units[0], 10, 14);
            var samples = At(game, 1);
            var leaves = Round(1, 16);
            leaves.Velocity.x = 120;
            var enters = Round(2, 14);
            enters.Velocity.x = 90;
            samples.Add(new CombatSample { Tick = 1, Round = leaves });
            samples.Add(new CombatSample { Tick = 1, Round = enters, Collision = ProjectileImpact.Body,
                Unit = 2, Owner = new UnitSeatTeam { TeamIndex = 1 }, Point = enters.Origin,
                Intel = new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Sonar } } });
            view.Observe();
            game.Place(game.Units[0], 13, 14);
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            Assert.IsFalse(events.Any(e => e.Kind == CombatEventKind.Impact));
            var first = events.Single(e => e.Kind == CombatEventKind.Flight && e.Id == 1);
            Assert.AreEqual(first.Point, first.SegmentEnd);
            var second = events.Single(e => e.Kind == CombatEventKind.Flight && e.Id == 2);
            Assert.AreEqual(17f, second.SegmentEnd.x, .001f);
            game.Place(game.Units[0], 7, 14);
            view.Visual.Update();
            Assert.IsFalse(view.Visual.CanDisplay(second));
            var clipped = events.Single(e => e.Kind == CombatEventKind.Flight);
            Assert.AreEqual(2u, clipped.Id);
            Assert.AreEqual(clipped.Point, clipped.SegmentEnd);
        }

        [Test]
        public void HiddenSegmentsNeverTakeQuotaAndPausedTeamChangeRevokesPublishedEventsAndTracks()
        {
            using var game = Scene();
            using var view = new Viewer(game, 0);
            view.ImpactFrame();
            var m = game.Manager;
            game.Place(game.Units[0], 10, 14);
            var samples = At(game, 1);
            for (uint i = 1; i <= ProjectileVisualSystem.EffectLimit + 1; i++)
                samples.Add(new CombatSample { Tick = 1, Round = Round(i, 10), Point = new float3(10, 8, 14),
                    Collision = ProjectileImpact.Terrain });
            samples.Add(new CombatSample { Tick = 1, Round = Round(700, 40), Point = new float3(40, 8, 14),
                Collision = ProjectileImpact.Terrain });
            samples.Add(new CombatSample { Tick = 1, Round = Round(701, 40), Point = new float3(15, 4, 14),
                Collision = ProjectileImpact.Terrain });
            view.Observe();
            game.Place(game.Units[0], 21, 14);
            view.Visual.Update();
            var events = view.Visual.VisibleEvents;
            var impact = events.Single();
            Assert.Zero(view.Visual.Budget.LastFrame.EffectsSkipped);
            Assert.Zero(view.Visual.Budget.LastFrame.ImpactsSkipped);
            Assert.Zero(view.Visual.Budget.LastFrame.AreaRejected);
            Assert.AreEqual(701u, impact.Id);
            Assert.AreEqual(CombatEventKind.Impact, impact.Kind);
            Assert.IsTrue(view.Visual.TryObserveTrace(game.Units[0], impact.Point, out var track));
            game.Place(game.Units[0], 40, 14);
            view.Visual.Update();
            Assert.IsEmpty(events);
            Assert.IsFalse(view.Visual.CanDisplay(track));
            game.Place(game.Units[0], 21, 14);
            view.Visual.Update();
            m.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = -1 });
            view.Observe();
            Assert.IsEmpty(events);
            Assert.IsFalse(view.Visual.CanDisplay(impact));
            Assert.IsFalse(view.Visual.CanDisplay(track));
            view.Visual.Update();
            Assert.IsEmpty(events);
        }
    }
}
