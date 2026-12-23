using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasColossusBayAppearanceTests
    {
        private CombatTestWorld game;
        private AtlasBattlefieldAppearanceTests.View view;
        private Entity unit;
        private AtlasColossusStudyAppearance Model => (AtlasColossusStudyAppearance)view.Model(unit);

        private void OpenView(int team = -1)
        {
            game = AtlasBattlefieldTests.ColossusCoast();
            unit = game.Units[1];
            game.Place(unit, 42, 22);
            if (!game.Manager.HasComponent<AtlasColossusBayState>(unit))
                game.Manager.AddComponent<AtlasColossusBayState>(unit);
            view = new AtlasBattlefieldAppearanceTests.View(game, team);
            view.Attach(unit);
        }

        [TearDown]
        public void Dispose()
        {
            view.Dispose();
            game.Dispose();
        }

        // 只提交表现层需要的快照，不运行生产系统。静止时钟下跨两刻可直接切换水深。
        private void Draw(AtlasColossusBayState bay, uint advance = 1, IntelMask sight = IntelMask.Optical)
        {
            var manager = game.Manager;
            var state = manager.GetComponentData<MatchState>(game.Match);
            state.Tick += advance;
            manager.SetComponentData(game.Match, state);
            manager.SetComponentData(unit, bay);
            manager.SetComponentData(unit, new TeamIntel
            {
                Team1 = new IntelEcho { Mask = sight, Position = game.Pose(1).Position }
            });
            view.Draw();
        }

        private uint NextTick => game.Manager.GetComponentData<MatchState>(game.Match).Tick + 1;

        [Test]
        public void ColossusBayOpensRoofAndGantryDuringAssemblyAndOpensRampAndHatchOnLaunch()
        {
            OpenView();
            Draw(default);
            AssertClosed();
            var assembly = new AtlasColossusBayState { Assembling = true };
            Draw(assembly);
            AssertAssembling();
            for (int i = 0; i < 4; i++) Draw(assembly);
            AssertAssembling();
            Assert.That(Model.Motion.BayRoof, Is.EqualTo(1f));

            var launch = new AtlasColossusBayState { BayOccupied = true, LastLaunchTick = NextTick };
            Draw(launch);
            AssertLaunching();
            Assert.That(Model.Crane.localPosition.z,
                Is.EqualTo(Model.Parked.z - 1.46f * .75f / Model.StudyRadius).Within(.0001f));
            launch.BayOccupied = false;
            for (int i = 0; i < 15; i++) Draw(launch);
            Assert.That(Model.Motion.BayDoor, Is.EqualTo(1f));
            Draw(launch);
            Draw(launch);
            Assert.That(Model.Motion.BayDoor, Is.InRange(.49f, .76f));
            for (int i = 0; i < 3; i++) Draw(launch);
            AssertClosed();

            // 即使交付后的开门时间已经过去，只要出口仍被占用，尾门就要打开。
            launch.BayOccupied = true;
            Draw(launch);
            AssertLaunching();
        }

        [Test]
        public void ColossusBaySealsImmediatelyAtWaterlineEvenIfBayStateWasActive()
        {
            OpenView();
            var weapon = new WeaponState { TargetId = 3 };
            for (int i = 0; i < 5; i++)
                weapon.Additional.Add(new WeaponMount { TargetId = 3, WorldYawRadians = .5f });
            game.Manager.SetComponentData(unit, weapon);
            game.Manager.SetComponentData(unit, new UnitTurretYaw { WorldYawRadians = .5f });
            var assembly = new AtlasColossusBayState { Assembling = true };
            Draw(assembly);
            AssertAssembling();
            var model = Model;
            var mounts = new[] { model.FrontLeft, model.FrontRight, model.RearLeft, model.RearRight,
                model.LeftAA, model.RightAA };
            foreach (var mount in mounts)
                Assert.That(Quaternion.Angle(Quaternion.identity, mount.Trunnion.localRotation), Is.GreaterThan(1f));
            CrossWater(assembly);
            var launch = new AtlasColossusBayState { BayOccupied = true, LastLaunchTick = NextTick };
            Draw(launch);
            AssertLaunching();
            CrossWater(launch);

            void CrossWater(AtlasColossusBayState active)
            {
                game.Place(unit, 62, 22);
                Draw(active, 2);
                Assert.That(Model.Motion.TransportPose, Is.True);
                AssertClosed();
                for (int i = 0; i < mounts.Length; i++)
                {
                    var rest = Quaternion.AngleAxis(i is 2 or 3 ? 180 : 0, Vector3.up);
                    Assert.That(Quaternion.Angle(rest, mounts[i].Ring.localRotation), Is.LessThan(.01f));
                    Assert.That(mounts[i].Trunnion.localRotation, Is.EqualTo(Quaternion.identity));
                }
                game.Place(unit, 42, 22);
                Draw(new AtlasColossusBayState { LastLaunchTick = active.LastLaunchTick }, 2);
                Assert.That(Model.Motion.TransportPose, Is.False);
                AssertClosed();
            }
        }

        [Test]
        public void EnemyOpticalViewSeesBayMotionWithoutLeakingOrdersAndNeverReplaysFogLaunches()
        {
            OpenView(1);
            Draw(new AtlasColossusBayState { Assembling = true });
            AssertAssembling();
            Draw(default, sight: IntelMask.Radar);
            Assert.That(Model, Is.Null);
            var hidden = new AtlasColossusBayState { LastLaunchTick = NextTick };
            Draw(hidden, sight: IntelMask.Radar);
            Assert.That(Model, Is.Null);
            Draw(hidden);
            AssertClosed();

            // 即使出舱已经结束，连续目视仍能看到当刻交付。失去目视后必须丢弃余下的开门时间。
            Draw(new AtlasColossusBayState { LastLaunchTick = NextTick });
            AssertLaunching();
            Draw(default, sight: IntelMask.Radar);
            Assert.That(Model, Is.Null);
            Draw(new AtlasColossusBayState { LastLaunchTick = NextTick });
            AssertClosed();
        }

        private void AssertClosed()
        {
            Assert.That(Model.LeafL.localPosition, Is.EqualTo(Model.LeftClosed));
            Assert.That(Model.LeafR.localPosition, Is.EqualTo(Model.RightClosed));
            Assert.That(Model.Crane.localPosition, Is.EqualTo(Model.Parked));
            Assert.That(Model.ToolL.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(Model.ToolR.localRotation, Is.EqualTo(Quaternion.identity));
            AssertDoorsClosed();
        }

        private void AssertDoorsClosed()
        {
            Assert.That(Model.Ramp.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(Model.Hatch.localRotation, Is.EqualTo(Quaternion.identity));
        }

        private void AssertAssembling()
        {
            Assert.That(Model.LeafL.localPosition.x, Is.GreaterThan(Model.LeftClosed.x));
            Assert.That(Model.LeafR.localPosition.x, Is.LessThan(Model.RightClosed.x));
            Assert.That(Model.Crane.localPosition.z, Is.LessThan(Model.Parked.z));
            Assert.That(Model.ToolL.localRotation.z, Is.Positive);
            Assert.That(Model.ToolR.localRotation.z, Is.Negative);
            AssertDoorsClosed();
        }

        private void AssertLaunching()
        {
            Assert.That(Quaternion.Angle(Model.Ramp.localRotation, Quaternion.identity), Is.GreaterThan(1f));
            Assert.That(Quaternion.Angle(Model.Hatch.localRotation, Quaternion.identity), Is.GreaterThan(1f));
            Assert.That(Model.ToolL.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(Model.ToolR.localRotation, Is.EqualTo(Quaternion.identity));
        }
    }
}
