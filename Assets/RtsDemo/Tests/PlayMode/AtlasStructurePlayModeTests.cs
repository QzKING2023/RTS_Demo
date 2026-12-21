#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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
using Unity.Rendering;
using UnityEngine;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public sealed class AtlasStructurePlayModeTests
    {
        private static void Place(FixedEngagement game, ushort id)
        {
            var site = new int2(34, 12);
            game.LaunchRoute((id, site, site), 0);
            game.View.GetComponent<StrategicZoomController>().SetView(SpectatorView.Near,
                game.Manager.GetComponentData<UnitPose>(game.Left).Position);
        }

        [UnityTest] public IEnumerator FactorySelectionAndFollow() => Inspect(108);
        [UnityTest] public IEnumerator ExtractorSelectionAndFollow() => Inspect(107);
        [UnityTest] public IEnumerator PowerSelectionAndFollow() => Inspect(109);

        private static IEnumerator Inspect(ushort id)
        {
            using var game = new FixedEngagement();
            using var input = new SpectatorInput();
            Place(game, id);
            yield return null;
            yield return null;
            var model = (AtlasStructureAppearance)game.Model(game.Left);
            var zoom = game.View.GetComponent<StrategicZoomController>();
            var body = game.Manager.GetComponentData<UnitPose>(game.Left);
            Assert.That(model.UnitId, Is.EqualTo(id));
            using var maps = game.Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = game.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            Assert.That(catalog.Value.TryGetById(id, out var definition), Is.True);
            float radius = BuildingGrid.Side(id) * map.Value.CellSize / 6;
            Assert.That(model.SiteCells, Is.EqualTo(BuildingGrid.Side(id)));
            Assert.That(model.transform.localScale.x, Is.EqualTo(radius).Within(.001f));
            var point = game.View.WorldToScreenPoint((Vector3)body.Center + Vector3.down * .22f);
            yield return input.Click(point);
            Assert.That(zoom.SelectedUnit, Is.EqualTo(game.Left));
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(game.Left));
            var rest = model.MovingParts.Select(t => t.localToWorldMatrix).ToArray();
            yield return null;
            CollectionAssert.AreEqual(rest, model.MovingParts.Select(t => t.localToWorldMatrix).ToArray());
            for (int i = 0; i < 9; i++)
            {
                game.Step();
                yield return null;
            }
            Assert.That(game.Model(game.Left), Is.SameAs(model));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(game.Left));
            Assert.That(model.Motion.Travel, Is.Zero);
            Assert.That(model.Motion.Fire, Is.Zero);
            var expected = body.Center;
            expected.y = body.BottomY(definition.Space) + radius;
            Assert.That(model.transform.position, Is.EqualTo((Vector3)expected));
            if (model is UniversalFactoryAppearance factory)
                Assert.That(factory.Hoist.Part.localPosition, Is.EqualTo(factory.Hoist.Rest));
            else
                CollectionAssert.AreNotEqual(rest, model.MovingParts.Select(t => t.localToWorldMatrix).ToArray());
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            yield return null;
            Assert.That(game.Model(game.Left), Is.Null);
            Assert.That(zoom.Projections[game.Left].SymbolBounds.width, Is.GreaterThan(0));
            zoom.SetView(SpectatorView.Near, body.Position);
            yield return null;
            yield return null;
            Assert.That(game.Model(game.Left).UnitId, Is.EqualTo(id));
        }

        [UnityTest]
        public IEnumerator FactoryEquipmentFollowsObserverVisibilityWithoutDuplicateLayers()
        {
            using var game = new FixedEngagement();
            Place(game, 108);
            var manager = game.Manager;
            var unit = game.Left;
            var playback = game.Spectator.PlaybackState;
            var pose = manager.GetComponentData<UnitPose>(unit);
            var state = manager.GetComponentData<UniversalFactoryState>(unit);
            yield return null;
            yield return null;
            var links = manager.GetComponentData<UniversalFactoryVisualLinks>(unit);
            Assert.That(manager.HasComponent<MaterialMeshInfo>(links.GantryLand), Is.False);
            Assert.That(manager.HasComponent<MaterialMeshInfo>(links.GantryAir), Is.False);
            Assert.That(manager.HasComponent<MaterialMeshInfo>(links.GantryNaval), Is.False);
            UniversalFactoryAppearance Body() => (UniversalFactoryAppearance)game.Model(unit);
            float Alpha(Entity layer) => manager.GetComponentData<UnitVisualParams>(layer).Value.x;
            foreach (var tier in new[] { TechTier.T1, TechTier.T2, TechTier.T3 })
            foreach (var module in new[] { FactoryModuleKind.None, FactoryModuleKind.Land, FactoryModuleKind.Air,
                FactoryModuleKind.Naval, FactoryModuleKind.Land })
            {
                state.BaseTier = tier;
                state.ActiveModule = module;
                manager.SetComponentData(unit, state);
                yield return null;
                Assert.That(Body().Gantry.gameObject.activeInHierarchy, Is.EqualTo(module == FactoryModuleKind.Land));
                Assert.That(Body().AirDeck.gameObject.activeInHierarchy, Is.EqualTo(module == FactoryModuleKind.Air));
                Assert.That(Body().Slipway.gameObject.activeInHierarchy, Is.EqualTo(module == FactoryModuleKind.Naval));
                Assert.That(Body().DockLift.gameObject.activeInHierarchy, Is.EqualTo(tier >= TechTier.T2));
                Assert.That(Body().DockSpine.gameObject.activeInHierarchy, Is.EqualTo(tier == TechTier.T3));
                Assert.That(Alpha(links.GantryLand) > .001f, Is.EqualTo(module == FactoryModuleKind.Land));
                Assert.That(Alpha(links.GantryAir) > .001f, Is.EqualTo(module == FactoryModuleKind.Air));
                Assert.That(Alpha(links.GantryNaval) > .001f, Is.EqualTo(module == FactoryModuleKind.Naval));
            }
            manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho
                { Mask = IntelMask.Optical, Position = pose.Position } });
            playback.ObserverTeamIndex = 1;
            playback.ApplyObserverIntel(manager);
            yield return null;
            yield return null;
            Assert.That(Body().UnitId, Is.EqualTo(108));
            Assert.That(Body().Gantry.gameObject.activeInHierarchy, Is.True);
            Assert.That(Body().DockSpine.gameObject.activeInHierarchy && Body().DockLift.gameObject.activeInHierarchy, Is.True);
            Assert.That(Alpha(links.GantryLand), Is.Zero);
            foreach (var module in new[] { FactoryModuleKind.Air, FactoryModuleKind.Naval })
            {
                state.ActiveModule = module;
                state.ActiveOrderId = 8;
                state.RetoolProgress = .72f;
                state.RetoolFlashTicks = 1;
                manager.SetComponentData(unit, state);
                yield return null;
                Assert.That(Body().AirDeck.gameObject.activeInHierarchy, Is.EqualTo(module == FactoryModuleKind.Air));
                Assert.That(Body().Slipway.gameObject.activeInHierarchy, Is.EqualTo(module == FactoryModuleKind.Naval));
                Assert.That(Alpha(links.GantryAir) + Alpha(links.GantryNaval), Is.Zero);
                Assert.That(Alpha(links.ProgressRing) + Alpha(links.ProgressFill) + Alpha(links.PercentGlyph), Is.Zero);
            }
            manager.SetComponentData(unit, default(TeamIntel));
            playback.ApplyObserverIntel(manager);
            yield return null;
            yield return null;
            Assert.That(Body(), Is.Null);
            manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho
                { Mask = IntelMask.Radar, Position = pose.Position } });
            state.ActiveModule = FactoryModuleKind.Air;
            manager.SetComponentData(unit, state);
            yield return null;
            Assert.That(Body(), Is.Null);
            Assert.That(Alpha(links.GantryAir) + Alpha(links.ProgressFill), Is.Zero);
            playback.ObserverTeamIndex = -1;
            playback.ApplyObserverIntel(manager);
            yield return null;
            yield return null;
            Assert.That(Body().AirDeck.gameObject.activeInHierarchy, Is.True);
            Assert.That(Body().DockSpine.gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator AllThreeBuildingsSwitchEveryPartBetweenMeshesAndSymbols()
        {
            using var game = new FixedEngagement();
            var a = new int2(34, 12);
            var b = new int2(35, 12);
            game.LaunchRoute((108, a, a), 0, (107, b, b), true, (2, 109, new int2(34, 11)));
            var zoom = game.View.GetComponent<StrategicZoomController>();
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            try
            {
                game.View.targetTexture = target;
                var units = new[] { game.Left, game.Right, Find(109) };
                var seen = units.ToDictionary(u => u, _ => new HashSet<UnitDetail>());
                var prefabs = UnitAppearance.LoadDefaults().OfType<AtlasStructureAppearance>().ToDictionary(m => m.UnitId);
                zoom.SetView(SpectatorView.Near, game.Manager.GetComponentData<UnitPose>(game.Left).Position);
                yield return null;
                yield return null;
                foreach (float fraction in new[] { 1f, .88f, .76f, .69f, .62f, .57f, .49f, .45f, .38f, .32f, .15f,
                    .38f, .46f, .52f, .59f, .66f, .76f, 1f })
                {
                    zoom.SetZoom(fraction);
                    yield return null;
                    foreach (var unit in units)
                    {
                        var projection = zoom.Projections[unit];
                        var body = game.Model(unit);
                        seen[unit].Add(projection.Detail);
                        Assert.That(projection.SymbolBounds.width > 0, Is.EqualTo(body == null));
                        if (projection.Detail == UnitDetail.Symbol)
                        {
                            Assert.That(body, Is.Null);
                            continue;
                        }
                        Assert.That(body.Detail, Is.EqualTo(projection.Detail));
                        for (int i = 0; i < body.Details.Length; i++)
                        {
                            var part = prefabs[body.UnitId].Details[i];
                            var expected = projection.Detail switch
                            {
                                UnitDetail.Lod0 => part.Filter.sharedMesh, UnitDetail.Lod1 => part.Simplified,
                                UnitDetail.Lod2 => part.Silhouette, _ => null
                            };
                            Assert.That(body.Details[i].Filter.sharedMesh, Is.SameAs(expected));
                        }
                    }
                }
                foreach (var unit in units)
                    CollectionAssert.AreEquivalent(new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2,
                        UnitDetail.Symbol }, seen[unit], $"Unit {game.Manager.GetComponentData<UnitIdentity>(unit).UnitId}");
            }
            finally
            {
                game.View.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }

            Entity Find(ushort id)
            {
                using var query = game.Manager.CreateEntityQuery(typeof(UnitIdentity));
                using var entities = query.ToEntityArray(Allocator.Temp);
                return entities.First(e => game.Manager.GetComponentData<UnitIdentity>(e).UnitId == id);
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator OrdinaryAtlasOpeningIsIdenticalWithAndWithoutBuildingModels()
        {
            using var game = new FixedEngagement();
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42);
            config.SetSeatFaction(0, Faction.Atlas);
            config.SetSeatFaction(4, Faction.Atlas);
            var legacy = UnitAppearance.LoadDefaults().Where(m => m is not AtlasStructureAppearance).ToArray();
            var shown = new List<TickDigest>();
            var control = new List<TickDigest>();
            foreach (var trace in new[] { shown, control })
            {
                game.Spectator.LaunchMatch(config, trace == shown ? null : legacy);
                yield return null;
                var seen = new HashSet<ushort>();
                for (int i = 0; i < 640; i++)
                {
                    game.Step();
                    trace.Add(TickDigest.Capture(game.Manager, game.Match));
                    if (i % 8 != 7) continue;
                    yield return null;
                    using var query = game.Manager.CreateEntityQuery(typeof(UnitIdentity));
                    using var entries = query.ToComponentDataArray<UnitIdentity>(Allocator.Temp);
                    foreach (var entry in entries) seen.Add(entry.UnitId);
                }
                CollectionAssert.IsSubsetOf(new ushort[] { 101, 107, 108, 109 }, seen);
                Assert.That(seen.Contains(175), Is.False);
            }
            Assert.That(TickDigest.FirstDifference(shown, control), Is.Null);
        }
    }
}
#endif
