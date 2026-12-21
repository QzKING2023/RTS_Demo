#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.PlayMode
{
    // The real spectator and fixed-step group, advanced explicitly while playback is paused.
    public sealed class FixedEngagement : IDisposable
    {
        public readonly Camera View;
        public readonly SpectatorBootstrap Spectator;
        private readonly FixedStepSimulationSystemGroup group;
        private readonly bool priorEnabled;
        private string capturePrefix;
        public EntityManager Manager => Spectator.ActiveWorld.EntityManager;
        public Entity Match => Spectator.ActiveMatch;
        public uint Tick => Manager.GetComponentData<MatchState>(Match).Tick;
        public Entity Left { get; private set; }
        public Entity Right { get; private set; }
        internal UnitAppearance[] RouteAppearances { get; set; }

        public FixedEngagement()
        {
            View = new GameObject("Duel camera") { tag = "MainCamera" }.AddComponent<Camera>();
            View.transform.rotation = Quaternion.Euler(74, 0, 0);
            View.allowHDR = false;
            View.backgroundColor = Palette.GetColor(PaletteToken.TerrainSeabed);
            View.gameObject.AddComponent<Skybox>().material =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/CoastSky.mat");
            Spectator = CreateField();
            group = Spectator.ActiveWorld.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            priorEnabled = group.Enabled;
            group.Enabled = false; // Prevent an automatic catch-up step from an earlier test's clock.
        }

        internal static SpectatorBootstrap CreateField()
        {
            var field = new GameObject("Spectator appearance test");
            field.SetActive(false);
            var spectator = field.AddComponent<SpectatorBootstrap>();
            field.GetComponent<BattlefieldRenderer>().SetMaterials(
                AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/BattlefieldUnlitOpaque.mat"),
                AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/BattlefieldUnlitOverlay.mat"));
            spectator.SetUnitAssets(AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/UnitDotsUnlit.mat"),
                AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset"));
            spectator.SetDefaultMatchMode(true, 1);
            spectator.PlaybackState.IsPaused = true;
            field.SetActive(true);
            return spectator;
        }

        public void Launch(ushort left, ushort right, UnitAppearance[] definitions = null)
        {
            var config = MatchLaunchConfig.CreateDefault(4);
            config.Scenario = new ScenarioDeployment(ScenarioKind.Static, 16, new[] { 1, 0, 0, 0 });
            config.SetSeatFaction(0, FactionOf(left));
            config.SetSeatFaction(4, FactionOf(right));
            Spectator.LaunchMatch(config, definitions);
            Left = Deploy(left, 0, new int2(34, 12), new int2(37, 12));
            Right = Deploy(right, 4, new int2(37, 12), new int2(34, 12));
            var zoom = View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = true;
            zoom.FocusWorldPosition(new Vector2(144, 50), StrategicZoomMath.MaxZoom);
        }

        private static Faction FactionOf(ushort id) => id switch
        {
            111 => Faction.Atlas, 214 => Faction.Lattice, 311 => Faction.Amalgam,
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };

        // Let MatchSpawner create every component from the real catalog. The extra loadout
        // entries precede the static reserves in SimId order, even for duplicate unit types.
        public void LaunchRoute((ushort Id, int2 Start, int2 Goal) route, int observer = -1,
            (ushort Id, int2 Start, int2 Goal)? other = null, bool allied = false,
            params (byte Seat, ushort Id, int2 Cell)[] companions)
        {
            var (unitId, start, goal) = route;
            var config = MatchLaunchConfig.CreateDefault(4);
            config.Scenario = new ScenarioDeployment(ScenarioKind.Static, 16 + 2 * companions.Length, new[] { 1, 0, 0, 0 });
            byte second = allied ? (byte)3 : (byte)4;
            MatchSetup setup;
            using (var catalogs = Manager.CreateEntityQuery(typeof(UnitCatalogSingleton)))
            {
                var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
                Faction FactionFor(ushort id)
                {
                    Assert.That(catalog.Value.TryGetById(id, out var definition), Is.True, $"Unknown unit {id}");
                    return definition.Identity.Faction;
                }
                config.SetSeatFaction(0, FactionFor(unitId));
                if (other.HasValue) config.SetSeatFaction(second, FactionFor(other.Value.Id));
                foreach (var extra in companions) config.SetSeatFaction(extra.Seat, FactionFor(extra.Id));
                setup = config.BuildMatchSetup(config.BuildMap(), catalog);
            }
            void Add(byte seat, ushort id)
            {
                var reserve = new StartingUnit { UnitId = id, Count = 1 };
                setup.Seats[seat].Loadout = setup.Seats[seat].Loadout.Append(reserve).ToArray();
            }
            Add(0, unitId);
            if (other.HasValue) Add(second, other.Value.Id);
            foreach (var extra in companions) Add(extra.Seat, extra.Id);
            Spectator.PlaybackState.ObserverTeamIndex = observer;
            Spectator.LaunchMatch(config, RouteAppearances, setup);
            Left = Deploy(unitId, 0, start, goal);
            Right = other.HasValue ? Deploy(other.Value.Id, second, other.Value.Start, other.Value.Goal) : Entity.Null;
            foreach (var extra in companions) CheckStart(Deploy(extra.Id, extra.Seat, extra.Cell, extra.Cell));
            CheckStart(Left);
            if (Right != Entity.Null) CheckStart(Right);
            var zoom = View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.Tactical, Manager.GetComponentData<UnitPose>(Left).Position);
        }

        private void CheckStart(Entity unit)
        {
            using var catalogs = Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            UnitOccupancy Body(Entity entity) => new(
                catalog.Value.GetByIndex(Manager.GetComponentData<UnitIdentity>(entity).CatalogIndex),
                Manager.GetComponentData<UnitPose>(entity));
            var body = Body(unit);
            using var query = Manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose));
            using var units = query.ToEntityArray(Allocator.Temp);
            foreach (var other in units)
                if (unit != other)
                    Assert.That(body.Conflicts(Body(other)), Is.False, $"{unit} overlaps {other}");
        }

        public void Order(Entity unit, int2 goal)
        {
            using var maps = Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var id = Manager.GetComponentData<UnitIdentity>(unit);
            var def = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.GetByIndex(id.CatalogIndex);
            var destination = UnitPlacement.At(ref map, def, ((float2)goal + .5f) * map.CellSize);
            Assert.That(destination.Allowed, Is.True, $"{id.UnitId} goal {goal} blocked by {destination.Reason}");
            Manager.SetComponentData(unit, new LandOrder { HasGoal = true, GoalCell = goal });
        }

        private Entity Deploy(ushort id, byte seat, int2 start, int2 goal)
        {
            using var query = Manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam));
            using var units = query.ToEntityArray(Allocator.Temp);
            var unit = units.Where(e => Manager.GetComponentData<UnitIdentity>(e).UnitId == id &&
                Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex == seat)
                .OrderBy(e => Manager.GetComponentData<SimId>(e).Value).First();
            Place(unit, start, goal);
            return unit;
        }

        public void Place(Entity unit, int2 cell, int2 goal)
        {
            using var maps = Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var id = Manager.GetComponentData<UnitIdentity>(unit);
            var def = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.GetByIndex(id.CatalogIndex);
            var site = UnitPlacement.At(ref map, def, ((float2)cell + .5f) * map.CellSize);
            Assert.That(site.Allowed, Is.True, $"{id.UnitId} start {cell} blocked by {site.Reason}");
            Manager.SetComponentData(unit, new UnitPose { Position = site.Center.xz, Elevation = site.Center.y });
            Order(unit, goal);
        }

        public UnitAppearance Model(Entity unit)
        {
            if (!SpectatorMotion.TryGetPose(Manager, unit, out _, out _)) return null;
            var id = Manager.GetComponentData<SimId>(unit).Value;
            return Manager.World.GetExistingSystemManaged<UnitAppearanceSystem>()?.VisibleModel(id);
        }

        public void Step(float phase = 1) => Step(Spectator, phase);

        public static IEnumerator Check(ushort id, UnitAppearance sample = null)
        {
            using var duel = new FixedEngagement { capturePrefix = sample == null ? "" : "sample-" };
            var prefab = sample != null ? sample : UnitAppearance.LoadDefaults().Single(p => p.UnitId == id);
            var definitions = new[] { prefab };
            duel.Launch(id, id, definitions);
            yield return null;
            yield return null;
            var manager = duel.Manager;
            var unit = duel.Right;
            var model = duel.Model(unit);
            Assert.That(model, Is.Not.Null);
            Assert.That(duel.Tick, Is.Zero);
            var properties = new MaterialPropertyBlock();
            model.SeatRegions[0].GetPropertyBlock(properties);
            Assert.That(properties.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(4).Value));

            var trace = new List<TickDigest>();
            bool moved = false, fired = false, hit = false, destroyed = false;
            for (int i = 0; i < 80 && model != null; i++)
            {
                bool alive = manager.HasComponent<Health>(unit);
                float hp = alive ? manager.GetComponentData<Health>(unit).Current : 0;
                uint reload = alive ? manager.GetComponentData<WeaponState>(unit).NextFireTick : 0;
                duel.Step();
                trace.Add(TickDigest.Capture(manager, duel.Match));
                yield return null;
                if (model == null) break;
                var motion = model.Motion;
                Assert.That(model.transform.position, Is.EqualTo((Vector3)manager.GetComponentData<UnitPose>(unit).Center));
                if (!alive) continue;
                if (manager.HasComponent<Wreckage>(unit))
                {
                    Assert.That(motion.Death, Is.GreaterThan(0));
                    destroyed = true;
                    yield return duel.Still(model, "death");
                    continue;
                }
                if (!moved && motion.Speed > 0 && Mathf.Abs(motion.Turn) > .1f)
                {
                    moved = true;
                    yield return duel.Still(model, "turn");
                }
                bool shot = manager.GetComponentData<WeaponState>(unit).NextFireTick > reload;
                Assert.That(motion.ShotTick == duel.Tick, Is.EqualTo(shot));
                if (shot && !fired)
                {
                    Assert.That(motion.Speed, Is.GreaterThan(0));
                    Assert.That(motion.Fire, Is.EqualTo(1));
                    fired = true;
                    yield return duel.Still(model, "attack");
                    yield return duel.Still(model, "above", true);
                }
                if (motion.ShotTick > 0 && duel.Tick == motion.ShotTick + 1)
                    yield return duel.Still(model, "release");
                if (motion.ShotTick > 0 && duel.Tick == motion.ShotTick + 2)
                    yield return duel.Still(model, "flight", true);
                if (manager.GetComponentData<Health>(unit).Current < hp)
                {
                    Assert.That(motion.Hit, Is.EqualTo(1));
                    Assert.That(motion.HitTick, Is.EqualTo(duel.Tick));
                    hit = true;
                    yield return duel.Still(model, "hit");
                }
            }
            Assert.That(moved && fired && hit && destroyed, Is.True, $"turn={moved} fire={fired} hit={hit} death={destroyed}");
            Assert.That(model == null || !model.gameObject.activeInHierarchy, Is.True);
            duel.Launch(id, id, Array.Empty<UnitAppearance>());
            var legacy = new List<TickDigest>();
            foreach (var _ in trace)
            {
                duel.Step();
                legacy.Add(TickDigest.Capture(manager, duel.Match));
            }
            Assert.That(TickDigest.FirstDifference(trace, legacy), Is.Null);

            duel.Launch(id, id, definitions);
            var map = duel.Spectator.CurrentConfig.BuildMap();
            int index = Array.FindIndex(map.Cells.ToArray(), c => c.Tier == ElevationTier.Plains && c.Ramp != RampDirection.None);
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            var ramp = new int2(index % map.Size.x, index / map.Size.x);
            duel.Place(duel.Right, ramp, ramp + MapSymmetryTransform.Offset(map[ramp].Ramp));
            yield return null;
            var lower = manager.GetComponentData<UnitPose>(duel.Right);
            duel.Step();
            yield return null;
            model = duel.Model(duel.Right);
            Assert.That(model.transform.position.y, Is.GreaterThan(lower.Elevation));
            Assert.That(model.Motion.GroundNormal.z, Is.LessThan(-.01f), "Uphill in local +Z");
            yield return duel.Still(model, "ramp");
            var playback = duel.Spectator.PlaybackState;
            playback.ObserverTeamIndex = 0;
            playback.ApplyObserverIntel(manager);
            yield return null;
            Assert.That(model == null || !model.gameObject.activeInHierarchy, Is.True);
            Assert.That(duel.Model(duel.Left), Is.Not.Null);
            playback.ObserverTeamIndex = 1;
            playback.ApplyObserverIntel(manager);
            yield return null;
            Assert.That(duel.Model(duel.Left), Is.Null);
            Assert.That(duel.Model(duel.Right).Motion.Speed, Is.Zero);
            Assert.That(duel.Model(duel.Right).Motion.ShotTick, Is.Zero);
        }

        private IEnumerator Still(UnitAppearance model, string moment, bool above = false)
        {
            var folder = Environment.GetEnvironmentVariable("B1_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder)) yield break;
            Directory.CreateDirectory(folder);
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                View.targetTexture = target;
                View.transform.rotation = Quaternion.Euler(above ? 74 : 22, above ? 0 : 26, 0);
                View.transform.position = model.transform.position - View.transform.forward * 9;
                View.orthographic = true;
                View.orthographicSize = above ? 2.8f : 1.25f;
                yield return null;
                CaptureFrame(target, pixels);
                File.WriteAllBytes(Path.Combine(folder, $"{capturePrefix}{model.UnitId}-{moment}-{Tick}.png"), pixels.EncodeToPNG());
            }
            finally
            {
                View.targetTexture = null;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        public void CaptureFrame(RenderTexture target, Texture2D pixels)
        {
            var previous = RenderTexture.active;
            try
            {
                // Draw submissions expire at frame end. Re-submit the current effects for this offscreen view.
                Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>().Update();
                Spectator.ActiveWorld.GetExistingSystemManaged<LatticeOverlaySystem>().Update();
                RenderPipeline.SubmitRenderRequest(View, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            }
            finally { RenderTexture.active = previous; }
        }

        internal static void Step(SpectatorBootstrap spectator, float phase = 1)
        {
            var world = spectator.ActiveWorld;
            var manager = world.EntityManager;
            var group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            bool enabled = group.Enabled;
            var rate = group.RateManager;
            var time = world.Time;
            try
            {
                group.RateManager = null;
                group.Enabled = true;
                var tick = manager.GetComponentData<MatchState>(spectator.ActiveMatch).Tick + 1;
                // Restore a display time 'phase' of a fixed interval after this commit.
                world.SetTime(new Unity.Core.TimeData(time.ElapsedTime - phase / (double)MatchState.TickRate, 1f / MatchState.TickRate));
                group.Update();
                Assert.That(manager.GetComponentData<MatchState>(spectator.ActiveMatch).Tick, Is.EqualTo(tick));
            }
            finally
            {
                group.RateManager = rate;
                group.Enabled = enabled;
                world.SetTime(time);
            }
        }

        public void Dispose()
        {
            group.Enabled = priorEnabled;
            Object.DestroyImmediate(Spectator.gameObject);
            Object.DestroyImmediate(View.gameObject);
        }
    }
}
#endif
