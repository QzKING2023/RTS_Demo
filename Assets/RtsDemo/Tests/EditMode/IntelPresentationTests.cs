using System;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

namespace RtsDemo.Tests
{
    public class IntelPresentationTests
    {
        [TestCase(0f)] [TestCase(.5f)] [TestCase(1f)]
        public void PerspectiveControlsIdentityAndAnonymousEchoes(float iconAlpha)
        {
            using var fixture=new UnitVisualTestWorld();
            var manager=fixture.Manager;
            using var query=manager.CreateEntityQuery(typeof(StrategicZoomSingleton));
            var zoom=query.GetSingleton<StrategicZoomSingleton>();
            zoom.World25DAlpha=1-iconAlpha;
            zoom.TacticalIconAlpha=iconAlpha;
            manager.SetComponentData(query.GetSingletonEntity(),zoom);
            var observer=manager.CreateEntity(typeof(IntelObserverSingleton));
            var unit=fixture.Spawn(205,4,default,0);
            var links=manager.GetComponentData<UnitLayerLinks>(unit);
            float Alpha(Entity e)=>manager.GetComponentData<UnitVisualParams>(e).Value.x;
            Assert.That(Alpha(links.ChassisEntity),Is.Zero);
            manager.AddComponentData(unit,new TeamIntel());
            foreach (var mask in new[]{IntelMask.Radar,IntelMask.Radar|IntelMask.Sonar,IntelMask.Optical,IntelMask.None})
            {
                manager.SetComponentData(unit,new TeamIntel {Team0=new IntelEcho {Mask=mask,Position=new float2(7,9),Velocity=new float2(0,2)}});
                fixture.Update();
                bool optical=mask==IntelMask.Optical;
                Assert.That(Alpha(links.ChassisEntity),Is.EqualTo(optical ? 1-iconAlpha : 0));
                Assert.That(Alpha(links.TurretEntity),Is.EqualTo(Alpha(links.ChassisEntity)));
                Assert.That(Alpha(links.ShadowEntity),Is.EqualTo(Alpha(links.ChassisEntity)));
                Assert.That(Alpha(links.IconEntity),Is.EqualTo(optical ? iconAlpha : 0));
                Assert.That(Alpha(links.RadarSquare),Is.EqualTo(mask==IntelMask.Radar ? 1 : 0));
                Assert.That(Alpha(links.RadarHeading),Is.EqualTo(Alpha(links.RadarSquare)));
                if (mask == IntelMask.Radar)
                {
                    var heading = manager.GetComponentData<LocalTransform>(links.RadarHeading);
                    Assert.That(math.dot(math.rotate(heading.Rotation,new float3(1,0,0)),new float3(0,0,1)),Is.GreaterThan(.999f));
                }
                Assert.That(Alpha(links.SonarDiamond),Is.EqualTo((mask & IntelMask.Sonar)!=0 ? 1 : 0));
                Assert.That(Alpha(links.SonarRings),Is.EqualTo(Alpha(links.SonarDiamond)));
                Assert.That(manager.GetComponentData<LocalTransform>(links.RadarSquare).Position.xz,
                    Is.EqualTo((mask & (IntelMask.Radar | IntelMask.Sonar)) != 0 ? new float2(7,9) : float2.zero));
                Assert.That(manager.GetComponentData<MaterialMeshInfo>(links.RadarSquare),
                    Is.EqualTo(UnitMeshLibrary.GetMaterialMeshInfo(UnitMeshLibrary.ContactStart)));
            }
            for (int i=0;i<12;i++) fixture.Update();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<16;i++) fixture.Update();
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.That(allocated,Is.Zero);
            manager.SetComponentData(unit,new TeamIntel { Team0=new IntelEcho { Mask=IntelMask.Sonar } });
            fixture.SetElapsedSeconds(.1);
            fixture.Update();
            float firstScale=manager.GetComponentData<LocalTransform>(links.SonarRings).Scale;
            float centerScale=manager.GetComponentData<LocalTransform>(links.SonarDiamond).Scale;
            fixture.SetElapsedSeconds(.6);
            fixture.Update();
            Assert.That(manager.GetComponentData<LocalTransform>(links.SonarRings).Scale,Is.GreaterThan(firstScale));
            Assert.That(manager.GetComponentData<LocalTransform>(links.SonarDiamond).Scale,Is.EqualTo(centerScale));
            foreach (int team in new[]{1,-1})
            {
                manager.SetComponentData(observer,new IntelObserverSingleton {TeamIndex=team});
                fixture.Update();
                Assert.That(Alpha(links.IconEntity),Is.EqualTo(iconAlpha));
                Assert.That(Alpha(links.ChassisEntity),Is.EqualTo(1-iconAlpha));
            }
            UnitPresentationSpawner.DestroyUnit(manager,unit);
            foreach(var layer in new[]{links.RadarSquare,links.RadarHeading,links.SonarRings,links.SonarDiamond})
                Assert.That(manager.Exists(layer),Is.False);
        }
    }
}
