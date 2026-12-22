using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasLandCombatTests
    {
        // 两席都只执行显式指令，避免空闲时自动向敌方核心推进。
        private static void HoldPositions(CombatTestWorld world)
        {
            var seats = world.Manager.AddBuffer<AiControlledSeat>(world.Match);
            seats.Add(new AiControlledSeat { SeatIndex = 0 });
            seats.Add(new AiControlledSeat { SeatIndex = 4 });
        }

        [Test]
        public void PointDefenseAndLobberUseTheirNewRangeLimits()
        {
            Check(145, 23.5f, true);
            Check(145, 24.5f, false);
            Check(123, 29.5f, true);
            Check(123, 31, false);

            void Check(ushort id, float distance, bool fires)
            {
                using var world = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 2, 2, 175, id),
                    CombatTestWorld.Funded(4, 19, 19)
                }, 24, 24);
                HoldPositions(world);
                var gun = world.Units[1];
                world.Place(gun, 42, 18);
                world.Place(world.Units[2], 42, 18 + distance);
                // 核心提供目视，避免视距先于射程限制开火。
                world.Place(world.Units[0], 52, 18 + distance);
                Assert.That(world.Catalog.TryGetById(id, out var def));
                Assert.That(def.Weapon.Range, Is.EqualTo(id == 145 ? 24 : 30));
                if (id == 145)
                {
                    Assert.That(def.Combat.MaxHealth, Is.EqualTo(800));
                    Assert.That(def.Combat.MassCost, Is.EqualTo(180));
                    Assert.That(def.Combat.EnergyCost, Is.EqualTo(600));
                    Assert.That(def.Combat.BuildTime, Is.EqualTo(30));
                }
                world.Step(16);
                Assert.That(world.Manager.GetComponentData<WeaponState>(gun).ShotCount,
                    Is.EqualTo(fires ? 1 : 0), $"UnitId={id}, distance={distance}");
            }
        }

        [Test]
        public void MovingBeforeDeploymentRestartsSetupButPreservesArtilleryReload()
        {
            CheckArtillery(123, 15, 8, 90);
            CheckArtillery(115, 30, 11, 108);
            CheckArtillery(126, 45, 14, 144);
        }

        private static void CheckArtillery(ushort id, int setup, int minimum, uint reload)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, id),
                CombatTestWorld.Funded(4, 19, 19)
            }, 24, 24);
            HoldPositions(world);
            var manager = world.Manager;
            var gun = world.Units[1];
            var target = world.Units[2];
            WeaponState State() => manager.GetComponentData<WeaponState>(gun);
            world.Place(gun, 42, 18);
            world.Place(target, 42, 18 + minimum + 2);
            var move = new LandOrder
            {
                HasGoal = true, GoalCell = new int2(10, 4),
                HasDestination = true, Destination = new float2(42, 19)
            };

            world.Step(setup - 1);
            Assert.That(State().StillTicks, Is.EqualTo(setup - 1));
            Assert.That(State().TargetId, Is.Positive);
            manager.SetComponentData(gun, move);
            world.Step();
            Assert.That(world.Pose(1).Position.y, Is.GreaterThan(18));
            Assert.That(State().StillTicks, Is.Zero);
            manager.SetComponentData(gun, new LandOrder());
            world.Step(setup - 1);
            Assert.That(State().ShotCount, Is.Zero);
            world.Step();
            Assert.That(State().ShotCount, Is.EqualTo(1));
            var next = world.State.Tick + reload;

            // 已经打出的炮弹继续飞行，移动只收起驻锄。
            manager.SetComponentData(gun, move);
            world.Step();
            Assert.That(State().StillTicks, Is.Zero);
            Assert.That(State().NextFireTick, Is.EqualTo(next));
            Assert.That(manager.GetBuffer<Projectile>(world.Match).Length, Is.EqualTo(1));
            manager.SetComponentData(gun, new LandOrder());
            world.Step(setup);
            Assert.That(State().StillTicks, Is.EqualTo(setup));
            Assert.That(State().ShotCount, Is.EqualTo(1));

            world.Place(target, 42, 18 + minimum - 1);
            world.Step();
            Assert.That(State().TargetId, Is.Zero);
            Assert.That(State().StillTicks, Is.EqualTo(setup));
        }

        // 固定靶机的位置，保留机体尺寸、飞行高度和弹道碰撞。
        private static void HoldInterceptors(UnitDefinitionAsset unit)
        {
            if (unit.UnitId == 105) unit.Combat.MoveSpeed = 0;
        }

        [Test]
        public void FlakBurstHitsEachNearbyEnemyAircraftOnceEveryNineTicks()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 116),
                CombatTestWorld.Funded(4, 19, 19, 175, 105, 105, 105, 113)
            }, 24, 24, configure: HoldInterceptors);
            HoldPositions(world);
            var manager = world.Manager;
            var flak = world.Units[1];
            world.Place(flak, 42, 26);
            world.Place(world.Units[3], 42, 42);
            world.Place(world.Units[4], 43.2f, 42);
            world.Place(world.Units[5], 40.4f, 42);
            world.Place(world.Units[6], 42, 39);

            world.Step(9);
            Assert.That(manager.GetComponentData<WeaponState>(flak).ShotCount, Is.EqualTo(1));
            Assert.That(manager.GetComponentData<Health>(world.Units[3]).Current, Is.EqualTo(22));
            Assert.That(manager.GetComponentData<Health>(world.Units[4]).Current, Is.EqualTo(22));
            Assert.That(manager.GetComponentData<Health>(world.Units[5]).Current, Is.EqualTo(100));
            Assert.That(manager.GetComponentData<Health>(world.Units[6]).Current, Is.EqualTo(70));
            Assert.That(manager.GetComponentData<WeaponState>(world.Units[6]).ShotCount, Is.Zero);
            world.Step();
            var state = manager.GetComponentData<WeaponState>(flak);
            Assert.That(state.ShotCount, Is.EqualTo(2));
            Assert.That(state.LastFireTick, Is.EqualTo(10));
        }

        [Test]
        public void AdvancedAirDefenseSwitchesAfterThePreviousRoundReloads()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 127, 113),
                CombatTestWorld.Funded(4, 19, 19, 175, 105, 105)
            }, 24, 24, configure: unit =>
            {
                HoldInterceptors(unit);
                // 让同一对靶机承受导弹后仍能飞入内圈，单独观察跨界后的装填。
                if (unit.UnitId == 105) unit.Combat.MaxHealth = 1200;
            });
            HoldPositions(world);
            var manager = world.Manager;
            var gun = world.Units[1];
            var lead = world.Units[4];
            var wing = world.Units[5];
            WeaponState State() => manager.GetComponentData<WeaponState>(gun);
            world.Place(gun, 42, 18);
            world.Place(world.Units[2], 50, 36); // 侦察车补足防空车自身视野外的目标情报。
            world.Place(lead, 42, 48);
            world.Place(wing, 43.2f, 48);

            world.Step(10);
            Assert.That(State().LastFireTick, Is.EqualTo(1));
            Assert.That(State().LastMissile, Is.True);
            Assert.That(manager.GetComponentData<Health>(lead).Current, Is.EqualTo(600));
            Assert.That(manager.GetComponentData<Health>(wing).Current, Is.EqualTo(600));

            world.Place(lead, 42, 42);
            world.Place(wing, 43.2f, 42);
            world.Step(8);
            Assert.That(State().ShotCount, Is.EqualTo(1));
            world.Step();
            Assert.That(State().LastFireTick, Is.EqualTo(19));
            Assert.That(State().LastMissile, Is.False);
            Assert.That(State().MissileCount, Is.EqualTo(1));
            world.Step(5);
            Assert.That(State().ShotCount, Is.EqualTo(2));
            world.Step(2);
            Assert.That(State().LastFireTick, Is.EqualTo(25));
            Assert.That(manager.GetComponentData<Health>(lead).Current, Is.EqualTo(400));
            Assert.That(manager.GetComponentData<Health>(wing).Current, Is.EqualTo(600));
        }

        [Test]
        public void SiegeMechFiresAfterThirtyStillTicksOnlyInsideItsForwardArc()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 118, 118),
                CombatTestWorld.Funded(4, 19, 19, 175, 113)
            }, 24, 24);
            HoldPositions(world);
            var manager = world.Manager;
            var front = world.Units[1];
            var rear = world.Units[2];
            world.Place(front, 22, 42);
            world.Place(rear, 70, 42);
            world.Place(world.Units[3], 22, 62);
            world.Place(world.Units[4], 70, 22);
            // 让炮口预先指向后方。仅检查炮口朝向，忽略机身射界时，第二台也会开火。
            manager.SetComponentData(rear, new UnitTurretYaw { WorldYawRadians = math.PI });
            world.Step(29);
            Assert.That(world.State.NextShotId, Is.Zero);
            world.Step();
            Assert.That(manager.GetComponentData<WeaponState>(front).ShotCount, Is.EqualTo(1));
            Assert.That(manager.GetComponentData<WeaponState>(rear).ShotCount, Is.Zero);
            var shot = manager.GetBuffer<Projectile>(world.Match)[0];
            Assert.That(shot.Damage, Is.EqualTo(3600));
            Assert.That(shot.Velocity.z, Is.Positive);
        }

        [Test]
        public void AdvancingTanksAndLightAirDefenseFireAtTheirOwnTargets()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 111, 102, 125, 124),
                CombatTestWorld.Funded(4, 19, 19, 175, 169, 169, 169, 105)
            }, 24, 24, configure: HoldInterceptors);
            HoldPositions(world);
            var manager = world.Manager;
            int[] ranges = { 16, 19, 22, 18 };
            for (int i = 0; i < ranges.Length; i++)
            {
                int x = 18 + 24 * i;
                var gun = world.Units[1 + i];
                world.Place(gun, x, 18);
                world.Place(world.Units[6 + i], x, 18 + ranges[i]);
                manager.SetComponentData(gun, new LandOrder
                {
                    HasGoal = true, GoalCell = new int2(x / 4, 4),
                    HasDestination = true, Destination = new float2(x, 19)
                });
            }
            world.Step();
            for (int i = 1; i <= 4; i++)
            {
                Assert.That(world.Pose(i).Position.y, Is.GreaterThan(18));
                Assert.That(manager.GetComponentData<WeaponState>(world.Units[i]).ShotCount, Is.EqualTo(1));
            }
            world.Step(13);
            Assert.That(manager.GetComponentData<Health>(world.Units[6]).Current, Is.EqualTo(800));
            Assert.That(manager.GetComponentData<Health>(world.Units[7]).Current, Is.EqualTo(600));
            Assert.That(manager.GetComponentData<Health>(world.Units[8]).Current, Is.EqualTo(360));
            Assert.That(manager.GetComponentData<Health>(world.Units[9]).Current, Is.EqualTo(90));
        }
    }
}
