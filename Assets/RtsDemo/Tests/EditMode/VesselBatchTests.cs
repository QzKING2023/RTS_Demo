using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Tests.EditMode
{
    public sealed class VesselBatchTests
    {
        [Test]
        public void AllEightVesselsUseTheirOwnMovingPartsAndReleaseTheLastHost()
        {
            var ships = UnitAppearance.LoadDefaults().OfType<AtlasVesselStudyAppearance>().ToArray();
            CollectionAssert.AreEquivalent(new ushort[] { 104, 114, 117, 119, 120, 142, 143, 144 },
                ships.Select(s => s.UnitId));
            using var world = new World("Vessel batches");
            var manager = world.EntityManager;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var drain = typeof(RenderMeshArray).GetMethod("ProcessPendingHostReleases",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(drain);
            foreach (var ship in ships)
            {
                var batch = ArmyBatch.RegisterVessel(ship);
                Assert.NotNull(batch, ship.ModelName);
                var model = Object.Instantiate(ship);
                var first = batch.Create(manager);
                var second = batch.Create(manager);
                try
                {
                    model.SetInstanced(true);
                    model.SetDetail(UnitDetail.Lod1);
                    model.Place(Vector3.one, 28);
                    model.Pose(new UnitMotion { Battlefield = true, Hit = .6f, Travel = 3,
                        CarrierArmLift = .8f, StrategicAperture = .75f });
                    var visual = new float4(.58f, 0, UnitAppearanceSystem.OutlineWidth(1, .58f, true), .6f);
                    Assert.Less(visual.z, 2.5f);
                    var tint = new float4(.1f, .2f, .3f, 1);
                    RenderMeshArray Draw(TankInstances instances)
                    {
                        instances.Draw(model, tint, visual, 1.2f, false);
                        Assert.IsTrue(model.SeatRegions.All(r => r.forceRenderingOff && !r.HasPropertyBlock()));
                        using var entities = visible.ToEntityArray(Allocator.Temp);
                        Assert.AreEqual(model.Details.Length, entities.Length);
                        foreach (var part in entities)
                        {
                            var array = manager.GetSharedComponent<RenderMeshArray>(part);
                            var info = manager.GetComponentData<MaterialMeshInfo>(part);
                            Assert.AreSame(ship.SeatRegions[0].sharedMaterial, array.GetMaterial(info));
                            var pose = manager.GetComponentData<LocalToWorld>(part).Value;
                            Assert.IsTrue(model.Details.Any(d => d.Simplified == array.GetMesh(info) &&
                                pose.Equals((float4x4)d.Filter.transform.localToWorldMatrix)));
                            Assert.AreEqual(new float4(0, 1, 0, 0), manager.GetComponentData<ArmyFlags>(part).Value);
                            Assert.AreEqual(ship.UnitId == 114, manager.HasComponent<CutterLightState>(part));
                            Assert.AreEqual(tint, manager.GetComponentData<UnitSeatColor>(part).Value);
                            Assert.AreEqual(visual, manager.GetComponentData<UnitVisualParams>(part).Value);
                            var state = manager.GetComponentData<TankLightState>(part).Value;
                            Assert.AreEqual(new float3(1.2f, 0, 0), state.yzw);
                            Assert.AreEqual(ship.UnitId == 114 ? 0 : .6f, state.x);
                        }
                        return manager.GetSharedComponent<RenderMeshArray>(entities[0]);
                    }
                    var host = Draw(first);
                    first.Release();
                    drain.Invoke(null, null);
                    Assert.NotNull(host.MeshReferences);
                    Draw(second);
                    second.Release();
                    drain.Invoke(null, null);
                    Assert.Null(host.MeshReferences);
                    second = batch.Create(manager);
                    Draw(second);
                    second.Hide();
                    Assert.Zero(visible.CalculateEntityCount());
                }
                finally
                {
                    first.Release();
                    second.Release();
                    Object.DestroyImmediate(model.gameObject);
                }
            }
        }

        [Test]
        public void CarrierWithAnExtraMaterialStaysOutOfTheSingleMaterialBatch()
        {
            var prefab = UnitAppearance.LoadDefaults().OfType<AtlasVesselStudyAppearance>().Single(s => s.UnitId == 144);
            var ship = Object.Instantiate(prefab);
            try
            {
                Assert.NotNull(ArmyBatch.RegisterVessel(ship));
                var renderer = ship.SeatRegions[0];
                renderer.sharedMaterials = new[] { renderer.sharedMaterial, renderer.sharedMaterial };
                Assert.Null(ArmyBatch.RegisterVessel(ship));
            }
            finally { Object.DestroyImmediate(ship.gameObject); }
        }

        [Test]
        public void CutterKeepsHitGunAndSignedTubeReflectionsSeparateAcrossPoolReuse()
        {
            using var world = new World("Cutter lights");
            var manager = world.EntityManager;
            using var visible = manager.CreateEntityQuery(typeof(CutterLightState), typeof(MaterialMeshInfo));
            var prefab = UnitAppearance.LoadDefaults().OfType<AtlasVesselStudyAppearance>().Single(s => s.UnitId == 114);
            var pool = new ArmyModelPool();
            var ship = (AtlasVesselStudyAppearance)pool.Rent(prefab);
            var instances = ArmyBatch.RegisterVessel(prefab).Create(manager);
            var block = new MaterialPropertyBlock();
            try
            {
                ship.SetDetail(UnitDetail.Lod1);
                for (uint n = 1; n <= 4; ++n)
                {
                    ship.SetInstanced(true);
                    var shot = new UnitMotion { Battlefield = true, ShotNumber = n, Fire = 1, Hit = .5f };
                    shot.Additional.Add(new MountMotion { Fire = .8f });
                    shot.Additional.Add(new MountMotion { Fire = .4f });
                    ship.Pose(shot);
                    float side = Mathf.Sign(ship.Muzzle(0, 0).localPosition.x);
                    instances.Draw(ship, new float4(1), new float4(1), 1, true);
                    using var parts = visible.ToEntityArray(Allocator.Temp);
                    Assert.AreEqual(8, parts.Length);
                    instances.Hide();
                    ship.SetInstanced(false);
                    ship.Pose(shot);
                    foreach (var part in parts)
                    {
                        var mesh = manager.GetSharedComponent<RenderMeshArray>(part)
                            .GetMesh(manager.GetComponentData<MaterialMeshInfo>(part));
                        var filter = ship.Details.Single(d => d.Simplified == mesh).Filter;
                        var state = manager.GetComponentData<CutterLightState>(part).Value;
                        filter.GetComponent<Renderer>().GetPropertyBlock(block);
                        Assert.AreEqual((Vector4)state, block.GetVector("_RtsCutterState"));
                        float flash = filter.name switch
                        {
                            "Barrel" => .8f, "Slide" => .48f, "Main" => .24f,
                            "AAElev" => .4f, "AA" => .14f, _ => 0
                        };
                        Assert.That(state.z, Is.EqualTo(flash).Within(.0001f));
                        Assert.AreEqual(filter.name == "Hull" ? new float3(1, .5f, side) : new float3(1, 0, 0), state.xyw);
                    }
                }
                pool.Return(prefab, ship);
                Assert.AreSame(ship, pool.Rent(prefab));
                Assert.AreEqual(default(UnitMotion), ship.Motion);
                Assert.IsTrue(ship.SeatRegions.All(r => !r.HasPropertyBlock() && !r.forceRenderingOff &&
                    r.shadowCastingMode == ShadowCastingMode.Off));
                ship.Pose(new UnitMotion { Battlefield = true });
                foreach (var region in ship.SeatRegions)
                {
                    region.GetPropertyBlock(block);
                    Assert.AreEqual(new Vector4(1, 0, 0, 0), block.GetVector("_RtsCutterState"));
                }
            }
            finally
            {
                instances.Release();
                pool.Clear();
                if (ship) Object.DestroyImmediate(ship.gameObject);
            }
        }
    }
}
