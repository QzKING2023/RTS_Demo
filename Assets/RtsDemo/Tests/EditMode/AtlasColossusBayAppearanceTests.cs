using System.Linq;
using NUnit.Framework;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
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
            view?.Dispose();
            game?.Dispose();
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

        // 交火运河西南登陆坡。车头朝东，尾舱向西，干地和深水共用同一条中心线。
        private CanalProduction OpenCanal(int product)
        {
            game = new CombatTestWorld(CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint(),
                new MatchSetup { Seats = new[]
                {
                    CombatTestWorld.Funded(0, 15, 73, 175, 122), CombatTestWorld.Funded(4, 108, 16, 175)
                } });
            unit = game.Units[1];
            game.Place(unit, 130, 114);
            var manager = game.Manager;
            var pose = game.Pose(1);
            pose.HeadingRadians = math.PI * .5f;
            manager.SetComponentData(unit, pose);
            manager.AddBuffer<ConstructionOutput>(game.Match);
            manager.SetComponentData(unit, new WorkAssignment { OrderId = 1 });
            game.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Production, UnitId = (ushort)product,
                ProducerId = manager.GetComponentData<SimId>(unit).Value
            });
            view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(unit);
            var construction = new CanalConstruction(null, null);
            manager.World.GetExistingSystemManaged<UnitAppearanceSystem>().Construction = construction;
            return construction.Production;
        }

        private void Publish()
        {
            game.Manager.World.GetOrCreateSystemManaged<UnitMotionSystem>().Update();
            view.Draw();
        }

        [TestCase(111)]
        [TestCase(113)]
        [TestCase(123)]
        [TestCase(124)]
        [TestCase(102)]
        [TestCase(115)]
        [TestCase(116)]
        public void CanalMobilePreviewFollowsMovingBay(int product)
        {
            var preview = OpenCanal(product);
            game.Manager.SetComponentData(unit, new LandOrder
            {
                HasGoal = true, GoalCell = new int2(32, 28), HasDestination = true, Destination = new float2(131, 114)
            });
            Publish();
            var start = preview.Preview(0).Center;
            game.StepEconomy();
            Publish();
            game.StepEconomy();
            Assert.That(game.Pose(1).Position.x, Is.GreaterThan(130));
            Assert.That(game.Orders[0].Progress, Is.Positive);
            var order = game.Orders[0];
            var nextId = game.State.NextSimId;
            Publish();
            AssertAssembling();
            Assert.That(preview.Count, Is.EqualTo(1));
            var item = preview.Preview(0);
            Assert.That(item.Order, Is.EqualTo(order));
            Assert.That(item.Product.UnitId, Is.EqualTo(product));
            Assert.That(item.Product.Details.Any(p => p.Filter && p.Simplified), Is.True);
            Assert.That(item.Center.x, Is.GreaterThan(start.x));
            Assert.That(item.Center.y, Is.GreaterThan(Model.LeafL.position.y));
            Assert.That(item.Center.x, Is.InRange(Model.Exit.position.x, Model.BayOrigin.position.x));
            Assert.That(Vector3.Dot(item.Rotation * Vector3.forward, Model.transform.forward), Is.LessThan(-.99f));
            view.Draw();
            Assert.That(game.State.NextSimId, Is.EqualTo(nextId));
            Assert.That(game.Orders[0], Is.EqualTo(order));
        }

        [Test]
        public void CanalMobilePreviewSealsBeforeInterpolationAndResumesLiveOrder()
        {
            var preview = OpenCanal(111);
            game.StepEconomy();
            Publish();
            AssertAssembling();
            var frozen = preview.Preview(0).Order;
            // 模拟本刻生产结算后才驶入水中。装配标记和画面位置仍在上一帧，封舱不能迟一刻。
            game.Place(unit, 184, 114);
            game.Step();
            Publish();
            Assert.That(Model.transform.position.x, Is.LessThan(140));
            Assert.That(Model.Motion.TransportPose, Is.True);
            AssertClosed();
            Assert.That(preview.Count, Is.Zero);
            game.StepEconomy();
            Publish();
            Assert.That(preview.Count, Is.Zero);
            Assert.That(game.Orders[0], Is.EqualTo(frozen));

            // 在水下暂停，上陆当刻仍按当前订单展示，不能补演入水前的工作。
            game.Orders.ElementAt(0).Status = WorkStatus.Paused;
            game.Place(unit, 130, 114);
            game.StepEconomy();
            Publish();
            Assert.That(Model.transform.position.x, Is.GreaterThan(180));
            Assert.That(Model.Motion.TransportPose, Is.False);
            Assert.That(preview.Preview(0).Order.Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(preview.Preview(0).Order.Progress, Is.EqualTo(frozen.Progress));
            game.Orders.ElementAt(0).Status = WorkStatus.Active;
            game.StepEconomy();
            Publish();
            Assert.That(preview.Preview(0).Order.Progress, Is.GreaterThan(frozen.Progress));
            Assert.That(preview.Preview(0).Order, Is.EqualTo(game.Orders[0]));
        }

        [Test]
        public void CanalMobilePreviewWithdrawsOnLostSightSwitchCancelAndDelivery()
        {
            var preview = OpenCanal(111);
            var manager = game.Manager;
            game.StepEconomy();
            Publish();
            Assert.That(preview.Count, Is.EqualTo(1));
            var samples = manager.GetComponentData<UnitPoseSamples>(unit);
            samples.Detail = UnitDetail.Lod2;
            manager.SetComponentData(unit, samples);
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
            samples.Detail = UnitDetail.Lod0;
            samples.Sight = new ObserverSight(game.State.Tick, 0, 0, default);
            manager.SetComponentData(unit, samples);
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
            manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical } });
            Publish();
            Assert.That(preview.Count, Is.EqualTo(1));
            var playback = new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 1 };
            playback.ApplyObserverIntel(manager);
            Assert.That(preview.Count, Is.Zero);
            view.Draw();
            Assert.That(Model, Is.Not.Null);
            Assert.That(preview.Count, Is.Zero);
            Assert.That(preview.TryOrder(game.Orders[0].ProducerId, 0, 1, out _), Is.False);
            playback.ObserverTeamIndex = -1;
            playback.ApplyObserverIntel(manager);
            view.Draw();
            Assert.That(preview.Count, Is.EqualTo(1));
            game.Orders.ElementAt(0).SeatIndex = 4;
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
            game.Orders.ElementAt(0).SeatIndex = 0;
            game.Orders.ElementAt(0).UnitId = 114;
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
            game.Orders.ElementAt(0).UnitId = 111;
            view.Draw();
            Assert.That(preview.Count, Is.EqualTo(1));
            game.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            view.Draw();
            Assert.That(preview.Count, Is.Zero);

            Assert.That(game.Catalog.TryGetById(111, out var tank), Is.True);
            manager.SetComponentData(unit, new WorkAssignment { OrderId = 2 });
            game.Orders.Add(new WorkOrder
            {
                Id = 2, ProducerId = game.Orders[0].ProducerId, Kind = WorkKind.Production, UnitId = 111,
                Progress = 1, ExitBlocked = true, CompletedWork = tank.Combat.BuildTime,
                InvestedMass = tank.Combat.MassCost, InvestedEnergy = tank.Combat.EnergyCost
            });
            view.Draw();
            Assert.That(preview.Preview(0).Order.ExitBlocked, Is.True);
            game.StepEconomy();
            Publish();
            Assert.That(game.Orders[1].DeliveredSimId, Is.Positive);
            Assert.That(preview.Count, Is.Zero);
        }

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
