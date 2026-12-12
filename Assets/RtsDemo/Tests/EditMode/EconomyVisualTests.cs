using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using static RtsDemo.Tests.EnergyShieldTests;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class EconomyVisualTests
    {
        [Test]
        public void SpawnedWreckUsesNormalizedPaletteColor()
        {
            using var world = new CombatTestWorld(new[] { StreamingEconomyTests.Seat(0,102), StreamingEconomyTests.Seat(4) });
            world.Kill(1);
            world.Step();
            var wreck = world.Units[1];
            var manager = world.Manager;
            Assert.That(manager.HasComponent<Wreckage>(wreck), Is.True);
            using var catalog = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
            try
            {
                using var meshes = new UnitMeshLibrary(material);
                SpectatorBootstrap.AttachWreck(manager,wreck,catalog.GetSingleton<UnitCatalogSingleton>().Catalog,meshes);
                var tint = manager.GetComponentData<UnitSeatColor>(wreck).Value;
                Assert.That(tint, Is.EqualTo(Palette.ToFloat4(Palette.GetColor(PaletteToken.WreckageNeutral))));
                for (int i = 0; i < 4; i++) Assert.That(tint[i], Is.InRange(0f,1f));
                Assert.That(Palette.ToFloat4(new Color32(0,0,0,64)).w, Is.EqualTo(64f/255f).Within(.000001f));
            }
            finally { Object.DestroyImmediate(material); }
        }

        [TestCase(.41f, 0)] [TestCase(.42f, 0)] [TestCase(.43f, 1)]
        public void AlarmAndBadgeFollowPublishedModeAndZoom(float zoom, int badgeOpacity)
        {
            using var f = ShieldWorld(8, 1);
            var manager = f.Manager;
            var unit = f.Units[1];
            var layers = new EconomyVisualLinks { Dome = MakeLayer(), Alarm = MakeLayer(), Badge = MakeLayer() };
            manager.AddComponentData(unit, layers);
            var zoomEntity = manager.CreateEntity();
            manager.AddComponentData(zoomEntity, new StrategicZoomSingleton
            {
                ZoomPercent = zoom,
                DiegeticBadgesVisible = (byte)(StrategicZoomMath.ComputeWeights(zoom).DiegeticBadgesVisible ? 1 : 0)
            });
            f.StepEconomy();
            f.UpdateVisuals();
            Assert.That(Opacity(layers.Dome), Is.EqualTo(1));
            Assert.That(Opacity(layers.Alarm), Is.Zero);
            Assert.That(Opacity(layers.Badge), Is.Zero);
            var economy = f.Economy;
            var seat = economy[0];
            seat.EnergyStored = 0;
            economy[0] = seat;
            var coreBadge = MakeLayer();
            manager.AddComponentData(f.Units[0], new EconomyVisualLinks { Badge = coreBadge });
            f.StepEconomy();
            f.UpdateVisuals();
            Assert.That(Opacity(coreBadge), Is.EqualTo(badgeOpacity));
            Assert.That(Opacity(layers.Dome), Is.Zero);
            Assert.That(Opacity(layers.Alarm), Is.EqualTo(1));
            Assert.That(Opacity(layers.Badge), Is.EqualTo(badgeOpacity));
            Assert.That(manager.GetComponentData<LocalTransform>(layers.Alarm).Scale, Is.EqualTo(8));
            var observer = manager.CreateEntity(typeof(IntelObserverSingleton));
            manager.SetComponentData(observer,new IntelObserverSingleton { TeamIndex=1 });
            manager.SetComponentData(unit,new TeamIntel { Team1=new IntelEcho { Mask=IntelMask.Radar } });
            f.UpdateVisuals();
            Assert.That(Opacity(layers.Alarm),Is.Zero);
            Assert.That(Opacity(layers.Badge),Is.Zero);
            manager.SetComponentData(unit,new TeamIntel { Team1=new IntelEcho { Mask=IntelMask.Optical } });
            manager.SetComponentData(f.Units[0],new TeamIntel { Team1=new IntelEcho { Mask=IntelMask.Optical } });
            f.UpdateVisuals();
            Assert.That(Opacity(coreBadge), Is.Zero);
            Assert.That(Opacity(layers.Badge), Is.Zero);
            Assert.That(Opacity(layers.Alarm), Is.Zero);
            manager.SetComponentData(observer,new IntelObserverSingleton { TeamIndex=0 });
            var consumer = manager.GetComponentData<EnergyConsumer>(unit);
            consumer.Paused = true;
            manager.SetComponentData(unit, consumer);
            f.StepEconomy();
            f.UpdateVisuals();
            Assert.That(Opacity(layers.Alarm), Is.Zero);
            Assert.That(Opacity(layers.Badge), Is.Zero);
            f.Kill(1);
            f.Step();
            Assert.That(manager.Exists(layers.Badge), Is.False);

            Entity MakeLayer() => manager.CreateEntity(typeof(LocalTransform), typeof(LocalToWorld), typeof(UnitVisualParams));
            float Opacity(Entity layer) => manager.GetComponentData<UnitVisualParams>(layer).Value.x;
        }

        [Test]
        public void MeshLibraryUsesPaletteTokensAndSystemsAllocateZeroAfterWarmup()
        {
            var shader = Shader.Find(SpectatorBootstrap.UnitShaderName);
            Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            using var library = new EconomyVisualMeshLibrary(material);
            using var f = ShieldWorld(8, 1);
            try
            {
                var manager = f.Manager;
                var unit = f.Units[1];
                library.Attach(manager, unit, manager.GetComponentData<UnitIdentity>(unit));
                var links = manager.GetComponentData<EconomyVisualLinks>(unit);
                Assert.That(MeshOf(links.Dome).colors32, Does.Contain(Palette.GetColor(PaletteToken.EnergyShieldRim)));
                Assert.That(MeshOf(links.Dome).colors32, Does.Contain(Palette.GetColor(PaletteToken.EnergyShieldFill)));
                Assert.That(MeshOf(links.Alarm).colors32, Does.Contain(Palette.GetColor(PaletteToken.EnergyAccent)));
                Assert.That(MeshOf(links.Badge).colors32, Does.Contain(Palette.GetColor(PaletteToken.EnergyAccent)));
                Assert.That(MeshOf(links.Badge).colors32, Does.Contain(Palette.GetColor(PaletteToken.UiTextPrimary)));

                // The first L has one pixel in each upper row and three in its bottom row.
                var badge = MeshOf(links.Badge);
                var vertices = badge.vertices;
                float singleColumnTop = float.MinValue, foot = float.MinValue;
                var ink = badge.colors32;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (!ink[i].Equals(Palette.GetColor(PaletteToken.UiTextPrimary))) continue;
                    if (Mathf.Abs(vertices[i].x - .61f) < .001f) singleColumnTop = Mathf.Max(singleColumnTop,vertices[i].z);
                    if (Mathf.Abs(vertices[i].x - .85f) < .001f) foot = Mathf.Max(foot,vertices[i].z);
                }
                Assert.That(foot, Is.GreaterThan(float.MinValue));
                Assert.That(singleColumnTop, Is.GreaterThan(foot));

                f.StepEconomy(4);
                f.UpdateVisuals();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 16; i++)
                {
                    f.StepEconomy();
                    f.UpdateVisuals();
                }
                Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);

                EconomyVisualMeshLibrary.Detach(manager, unit);
                Assert.That(manager.HasComponent<EconomyVisualLinks>(unit), Is.False);
                Assert.That(manager.Exists(links.Dome), Is.False);
                Assert.That(manager.Exists(links.Alarm), Is.False);
                Assert.That(manager.Exists(links.Badge), Is.False);

                Mesh MeshOf(Entity layer)
                {
                    var info = manager.GetComponentData<MaterialMeshInfo>(layer);
                    return manager.GetSharedComponent<RenderMeshArray>(layer).GetMesh(info);
                }
            }
            finally { Object.DestroyImmediate(material); }
        }
    }
}
