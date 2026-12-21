using System;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class ProjectileVisualTests
    {
        [Test]
        public void AirLaunchedTorpedoDropsBeforeItsHorizontalRun()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            });
            var manager = game.Manager;
            var system = manager.World.GetOrCreateSystemManaged<ProjectileVisualSystem>();
            var material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
            var view = new GameObject("Torpedo test camera");
            try
            {
                var camera = view.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 64;
                camera.transform.SetPositionAndRotation(new Vector3(32, 80, 16), Quaternion.Euler(90, 0, 0));
                system.Bind(game.Match, MatchLaunchConfig.CreateDefault(), camera, material);
                manager.GetBuffer<Projectile>(game.Match).Add(new Projectile
                {
                    Origin = new float3(10, 0, 14), LaunchHeight = 8, DropSeconds = 1, Waterborne = true,
                    Velocity = new float3(12, 0, 0), Lifetime = 2, Team = 1
                });
                Assert.That(Position(0), Is.EqualTo(new Vector3(10, 8, 14)));
                Assert.That(Position(15), Is.EqualTo(new Vector3(10, 4, 14)));
                Assert.That(Position(30), Is.EqualTo(new Vector3(10, 0, 14)));
                Assert.That(Position(45), Is.EqualTo(new Vector3(16, 0, 14)));

                Vector3 Position(uint tick)
                {
                    var state = game.State;
                    state.Tick = tick;
                    manager.SetComponentData(game.Match, state);
                    system.Update();
                    Assert.That(system.TracerCount, Is.EqualTo(1));
                    return system.BodyMatrix(0, 0).MultiplyPoint3x4(Vector3.zero);
                }
            }
            finally
            {
                system.Unbind();
                Object.DestroyImmediate(view);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void InstancedShotsFollowBallisticsVisibilityAndLifetime()
        {
            using var world = new CombatTestWorld(new[] { StreamingEconomyTests.Seat(0), StreamingEconomyTests.Seat(4) },
                configure: asset => asset.Combat.OpticalRange = 8);
            var manager = world.Manager;
            var system = manager.World.GetOrCreateSystemManaged<ProjectileVisualSystem>();
            var material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
            var view = new GameObject("Projectile test camera");
            try
            {
                var camera = view.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 64;
                camera.transform.position = new Vector3(32,80,16);
                camera.transform.rotation = Quaternion.Euler(90,0,0);
                system.Bind(world.Match,MatchLaunchConfig.CreateDefault(),camera,material);
                world.Place(world.Units[0],10,14);
                var shot = new Projectile { Origin = new float3(10,8,14), Velocity = new float3(12,5,0),
                    Gravity = 6, Lifetime = 2, LaunchTick = world.State.Tick, Team = 1 };
                var glob = shot;
                glob.SourceSeat = 2;
                var shots = manager.GetBuffer<Projectile>(world.Match);
                shots.Add(shot);
                shots.Add(glob);
                system.Update();
                Assert.That(system.TracerCount, Is.EqualTo(1));
                Assert.That(system.FlashCount, Is.EqualTo(1));
                Assert.That(system.SporeCount(2), Is.EqualTo(1));

                SetAge(15);
                system.Update();
                Vector3 position = Ballistics.Position(shot.Origin,shot.Velocity,shot.Gravity,.5f);
                Assert.That(Vector3.Distance(system.BodyMatrix(2,0).MultiplyPoint3x4(Vector3.zero),position), Is.LessThan(.0001f));
                Assert.That(Vector3.Angle(system.BodyMatrix(0,0).MultiplyVector(Vector3.forward),new Vector3(12,2,0)), Is.LessThan(.05f));
                Assert.That(system.FlashCount, Is.Zero);

                var observer = manager.CreateEntity(typeof(IntelObserverSingleton));
                manager.SetComponentData(observer,new IntelObserverSingleton { TeamIndex = 0 });
                SetAge(1);
                shots = manager.GetBuffer<Projectile>(world.Match);
                shot.Velocity = new float3(900,0,0);
                shots[0] = shot;
                system.Update();
                Assert.That(system.TracerCount, Is.Zero);
                Assert.That(system.SporeCount(2), Is.EqualTo(1));
                Assert.That(system.FlashCount, Is.EqualTo(1));
                shot.Origin.x = 40;
                shot.Velocity.x = -900;
                shots[0] = shot;
                system.Update();
                Assert.That(system.TracerCount, Is.EqualTo(1));
                Assert.That(system.FlashCount, Is.Zero);

                for (int i=0; i<4; i++) system.Update();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i=0; i<16; i++) system.Update();
                Assert.That(GC.GetAllocatedBytesForCurrentThread()-before, Is.Zero);

                manager.SetComponentData(observer,new IntelObserverSingleton { TeamIndex = 1 });
                for (int i=0; i<ProjectileVisualSystem.BodyLimit; i++) shots.Add(shot);
                system.Update();
                Assert.That(system.TracerCount + system.SporeCount(2), Is.EqualTo(ProjectileVisualSystem.BodyLimit));
                Assert.That(system.FlashCount, Is.EqualTo(ProjectileVisualSystem.FlashLimit));
                var zoom = manager.CreateEntity(typeof(StrategicZoomSingleton));
                system.Update();
                Assert.That(system.TracerCount + system.SporeCount(2) + system.FlashCount, Is.Zero);
                manager.DestroyEntity(zoom);
                SetAge(60);
                system.Update();
                Assert.That(system.TracerCount + system.SporeCount(2), Is.Zero);
                SetAge(0);
                manager.GetBuffer<Projectile>(world.Match).Clear();
                system.Update();
                Assert.That(system.TracerCount + system.SporeCount(2) + system.FlashCount, Is.Zero);

                void SetAge(uint age)
                {
                    var state = world.State;
                    state.Tick = shot.LaunchTick + age;
                    manager.SetComponentData(world.Match,state);
                }
            }
            finally
            {
                system.Unbind();
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(view);
            }
        }
    }
}
