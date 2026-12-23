using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Tests.EditMode;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Tests
{
    public sealed class AtlasStrategicAppearanceTests
    {
        private static MapBlueprint DeepSeaMap(int width, int height, int seabedStartY)
        {
            var cells = new MapCell[width * height];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / width >= seabedStartY ? ElevationTier.Seabed : ElevationTier.Plains);
            return new MapBlueprint(new int2(width, height), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
        }

        private static Entity FindUnit(CombatTestWorld game, ushort unitId) =>
            game.Units.First(u => game.Manager.GetComponentData<UnitIdentity>(u).UnitId == unitId);

        private static uint NextTick(CombatTestWorld game) =>
            game.Manager.GetComponentData<MatchState>(game.Match).Tick + 1;

        private static void Draw(CombatTestWorld game, AtlasBattlefieldAppearanceTests.View view,
            Entity[] units, IntelMask sight = IntelMask.Optical, uint advance = 1)
        {
            var manager = game.Manager;
            var state = manager.GetComponentData<MatchState>(game.Match);
            state.Tick += advance;
            manager.SetComponentData(game.Match, state);
            foreach (var unit in units)
            {
                var pose = manager.GetComponentData<UnitPose>(unit);
                manager.SetComponentData(unit, new TeamIntel
                {
                    Team1 = new IntelEcho { Mask = sight, Position = pose.Position }
                });
            }
            view.Draw();
        }

        private static void DrawWithSight(CombatTestWorld game, AtlasBattlefieldAppearanceTests.View view,
            (Entity Unit, IntelMask Sight)[] entries, uint advance = 1)
        {
            var manager = game.Manager;
            var state = manager.GetComponentData<MatchState>(game.Match);
            state.Tick += advance;
            manager.SetComponentData(game.Match, state);
            foreach (var (unit, sight) in entries)
            {
                var pose = manager.GetComponentData<UnitPose>(unit);
                manager.SetComponentData(unit, new TeamIntel
                {
                    Team1 = new IntelEcho { Mask = sight, Position = pose.Position }
                });
            }
            view.Draw();
        }

        private static float GestureDrive(AtlasVesselStudyAppearance model, string partName)
        {
            var g = model.Gestures.Single(x => x.Part.name == partName);
            if (g.Offset.sqrMagnitude > 1e-6f)
                return Vector3.Dot(g.Part.localPosition - g.Rest, g.Offset) / g.Offset.sqrMagnitude;
            return Quaternion.Angle(Quaternion.identity, g.Part.localRotation) / g.Rotation.magnitude;
        }

        private static void AssertSiloAtRest(AtlasStrategicAppearance model, bool expectedBeacon = true)
        {
            Assert.That(model.Motion.StrategicAperture, Is.EqualTo(0f));
            Assert.That(model.West.Part.localPosition, Is.EqualTo(model.West.Rest));
            Assert.That(model.East.Part.localPosition, Is.EqualTo(model.East.Rest));
            Assert.That(model.Beacon.gameObject.activeSelf, Is.EqualTo(expectedBeacon));
        }

        private static void AssertSiloStroke(AtlasStrategicAppearance model, float expected)
        {
            Assert.That(model.Motion.StrategicAperture, Is.EqualTo(expected).Within(.001f));
            Assert.That(model.West.Part.localPosition.x - model.West.Rest.x,
                Is.EqualTo(.42f * expected).Within(.001f));
            Assert.That(model.East.Rest.x - model.East.Part.localPosition.x,
                Is.EqualTo(.42f * expected).Within(.001f));
            Assert.That(model.Beacon.gameObject.activeSelf, Is.True);
        }

        private static void AssertLanternAtRest(AtlasStrategicAppearance model, bool expectedBeacon = true)
        {
            Assert.That(model.Motion.StrategicAperture, Is.EqualTo(0f));
            Assert.That(model.Lantern.Part.localPosition, Is.EqualTo(model.Lantern.Rest));
            Assert.That(model.Beacon.gameObject.activeSelf, Is.EqualTo(expectedBeacon));
        }

        private static void AssertLanternStroke(AtlasStrategicAppearance model, float expected)
        {
            Assert.That(model.Motion.StrategicAperture, Is.EqualTo(expected).Within(.001f));
            Assert.That(model.Lantern.Part.localPosition.y - model.Lantern.Rest.y,
                Is.EqualTo(.12f * expected).Within(.001f));
            Assert.That(model.Beacon.gameObject.activeSelf, Is.True);
        }

        private static void AssertHatchAtRest(AtlasVesselStudyAppearance model)
        {
            var hatch = model.Gestures.Single(g => g.Part.name == "Hatch");
            Assert.That(model.Motion.StrategicAperture, Is.EqualTo(0f));
            Assert.That(hatch.Part.localPosition, Is.EqualTo(hatch.Rest));
            Assert.That(hatch.Part.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(GestureDrive(model, "Hatch"), Is.EqualTo(0f).Within(.001f));
        }

        [Test]
        public void SiloBlastDoorsAndDefenseLanternAnimateOnlyOnLiveObservedEventsAndClampWhenUnpowered()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 4, 175, 160, 161, 162, 163, 164, 165, 166, 167),
                CombatTestWorld.Funded(4, 30, 4, 175)
            }, 36, 24);
            var gunT2 = FindUnit(game, 160);
            var gunT3 = FindUnit(game, 161);
            var siloT2 = FindUnit(game, 162);
            var siloT3 = FindUnit(game, 163);
            var defT2 = FindUnit(game, 164);
            var defT3 = FindUnit(game, 165);
            var shieldT2 = FindUnit(game, 166);
            var shieldT3 = FindUnit(game, 167);
            var all = new[] { gunT2, gunT3, siloT2, siloT3, defT2, defT3, shieldT2, shieldT3 };

            using var view = new AtlasBattlefieldAppearanceTests.View(game);
            foreach (var unit in all) view.Attach(unit);

            // 空闲首刻：发射井井盖与反导塔灯保持收拢，火炮与护盾塔不受影响。
            Draw(game, view, all);
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT2));
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT3));
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT2));
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT3));
            Assert.That(((AtlasStrategicAppearance)view.Model(gunT2)).Spine.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(((AtlasStrategicAppearance)view.Model(gunT3)).Spine.localRotation, Is.EqualTo(Quaternion.identity));
            var shieldT2HaloStart = ((AtlasStrategicAppearance)view.Model(shieldT2)).Halo.localRotation;
            var shieldT3HaloStart = ((AtlasStrategicAppearance)view.Model(shieldT3)).Halo.localRotation;

            Draw(game, view, all);
            Draw(game, view, all);
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT2));
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT3));
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT2));
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT3));
            Assert.That(Quaternion.Angle(shieldT2HaloStart, ((AtlasStrategicAppearance)view.Model(shieldT2)).Halo.localRotation),
                Is.GreaterThan(.01f));
            Assert.That(Quaternion.Angle(shieldT3HaloStart, ((AtlasStrategicAppearance)view.Model(shieldT3)).Halo.localRotation),
                Is.GreaterThan(.01f));

            // 实况发射与拦截脉冲：当刻起动、平滑到位并按各自保持时长归位。
            uint eventTick = NextTick(game);
            game.Manager.SetComponentData(siloT2, new AtlasStrategicApertureState { LastLaunchTick = eventTick });
            game.Manager.SetComponentData(siloT3, new AtlasStrategicApertureState { LastLaunchTick = eventTick });
            game.Manager.SetComponentData(defT2, new AtlasStrategicApertureState { LastInterceptTick = eventTick });
            game.Manager.SetComponentData(defT3, new AtlasStrategicApertureState { LastInterceptTick = eventTick });

            Draw(game, view, all);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT2), .34f);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT3), .34f);
            AssertLanternStroke((AtlasStrategicAppearance)view.Model(defT2), .34f);
            AssertLanternStroke((AtlasStrategicAppearance)view.Model(defT3), .34f);
            Assert.That(((AtlasStrategicAppearance)view.Model(gunT2)).Spine.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(((AtlasStrategicAppearance)view.Model(gunT3)).Spine.localRotation, Is.EqualTo(Quaternion.identity));

            for (int i = 0; i < 3; i++) Draw(game, view, all);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT2), 1f);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT3), 1f);
            AssertLanternStroke((AtlasStrategicAppearance)view.Model(defT2), 1f);
            AssertLanternStroke((AtlasStrategicAppearance)view.Model(defT3), 1f);

            // 164/165 脉冲更短，先回落至静止；162/163 仍在保持期。
            for (int i = 0; i < 16; i++) Draw(game, view, all);
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT2));
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT3));
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT2), 1f);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT3), 1f);

            // 162/163 平滑收拢归位。
            for (int i = 0; i < 12; i++) Draw(game, view, all);
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT2));
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT3));

            // 160/161 远炮追踪仍走自身通道，不影响 162..165。
            game.Manager.SetComponentData(gunT2, new WeaponState { TargetId = 1 });
            game.Manager.SetComponentData(gunT3, new WeaponState { TargetId = 1 });
            Draw(game, view, all);
            Assert.That(Quaternion.Angle(Quaternion.identity, ((AtlasStrategicAppearance)view.Model(gunT2)).Spine.localRotation),
                Is.GreaterThan(5f));
            Assert.That(Quaternion.Angle(Quaternion.identity, ((AtlasStrategicAppearance)view.Model(gunT3)).Spine.localRotation),
                Is.GreaterThan(5f));
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT2));
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT3));
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT2));
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT3));

            // 断电时 162..165 立即归零并隐藏信标，新触发同样被钳制在收拢态。
            uint secondTick = NextTick(game);
            game.Manager.SetComponentData(siloT2, new AtlasStrategicApertureState { LastLaunchTick = secondTick });
            game.Manager.SetComponentData(siloT3, new AtlasStrategicApertureState { LastLaunchTick = secondTick });
            game.Manager.SetComponentData(defT2, new AtlasStrategicApertureState { LastInterceptTick = secondTick });
            game.Manager.SetComponentData(defT3, new AtlasStrategicApertureState { LastInterceptTick = secondTick });
            for (int i = 0; i < 4; i++) Draw(game, view, all);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT2), 1f);
            AssertLanternStroke((AtlasStrategicAppearance)view.Model(defT2), 1f);

            var unpowered = new EnergyConsumer { Stalled = true };
            foreach (var unit in new[] { siloT2, siloT3, defT2, defT3 })
                game.Manager.SetComponentData(unit, unpowered);
            Draw(game, view, all);
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT2), expectedBeacon: false);
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT3), expectedBeacon: false);
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT2), expectedBeacon: false);
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT3), expectedBeacon: false);

            uint offlineTick = NextTick(game);
            game.Manager.SetComponentData(siloT2, new AtlasStrategicApertureState { LastLaunchTick = offlineTick });
            game.Manager.SetComponentData(siloT3, new AtlasStrategicApertureState { LastLaunchTick = offlineTick });
            game.Manager.SetComponentData(defT2, new AtlasStrategicApertureState { LastInterceptTick = offlineTick });
            game.Manager.SetComponentData(defT3, new AtlasStrategicApertureState { LastInterceptTick = offlineTick });
            Draw(game, view, all);
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT2), expectedBeacon: false);
            AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT3), expectedBeacon: false);
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT2), expectedBeacon: false);
            AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT3), expectedBeacon: false);
        }

        [Test]
        public void NuclearSubmarineHatchOpensOnlyOnObservedStrategicLaunchAndNotOnTorpedoFire()
        {
            using var game = new CombatTestWorld(DeepSeaMap(24, 16, 6), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 2, 2, 175, 120),
                    CombatTestWorld.Funded(4, 20, 2, 175)
                }
            });
            var sub = FindUnit(game, 120);
            game.Place(sub, 24, 40);
            var units = new[] { sub };

            using var view = new AtlasBattlefieldAppearanceTests.View(game);
            view.Attach(sub);

            // 空闲态：潜射井盖与鱼雷发射口盖都保持关闭。
            Draw(game, view, units);
            var model = (AtlasVesselStudyAppearance)view.Model(sub);
            Assert.That(model, Is.Not.Null);
            AssertHatchAtRest(model);
            Assert.That(GestureDrive(model, "ShutterL"), Is.EqualTo(0f).Within(.001f));
            Assert.That(GestureDrive(model, "ShutterR"), Is.EqualTo(0f).Within(.001f));

            // 常规鱼雷发射只打开 ShutterL / ShutterR，潜射井盖 Hatch 必须保持收拢。
            game.Manager.SetComponentData(sub, new WeaponState
            {
                LastFireTick = NextTick(game), ShotCount = 1
            });
            Draw(game, view, units);
            model = (AtlasVesselStudyAppearance)view.Model(sub);
            Assert.That(GestureDrive(model, "ShutterL"), Is.EqualTo(1f).Within(.001f));
            Assert.That(GestureDrive(model, "ShutterR"), Is.EqualTo(1f).Within(.001f));
            AssertHatchAtRest(model);

            for (int i = 0; i < 6; i++) Draw(game, view, units);
            model = (AtlasVesselStudyAppearance)view.Model(sub);
            Assert.That(GestureDrive(model, "ShutterL"), Is.EqualTo(0f).Within(.001f));
            Assert.That(GestureDrive(model, "ShutterR"), Is.EqualTo(0f).Within(.001f));
            AssertHatchAtRest(model);

            // 观测到潜射战略发射后 Hatch 立即起动、完全打开并在保持期后平滑收拢。
            game.Manager.SetComponentData(sub, new AtlasStrategicApertureState { LastLaunchTick = NextTick(game) });
            Draw(game, view, units);
            model = (AtlasVesselStudyAppearance)view.Model(sub);
            Assert.That(model.Motion.StrategicAperture, Is.EqualTo(.34f).Within(.001f));
            Assert.That(GestureDrive(model, "Hatch"), Is.EqualTo(.34f).Within(.001f));
            Assert.That(GestureDrive(model, "ShutterL"), Is.EqualTo(0f).Within(.001f));
            Assert.That(GestureDrive(model, "ShutterR"), Is.EqualTo(0f).Within(.001f));

            for (int i = 0; i < 3; i++) Draw(game, view, units);
            model = (AtlasVesselStudyAppearance)view.Model(sub);
            Assert.That(model.Motion.StrategicAperture, Is.EqualTo(1f).Within(.001f));
            Assert.That(GestureDrive(model, "Hatch"), Is.EqualTo(1f).Within(.001f));

            for (int i = 0; i < 21; i++) Draw(game, view, units);
            model = (AtlasVesselStudyAppearance)view.Model(sub);
            Assert.That(GestureDrive(model, "Hatch"), Is.EqualTo(1f).Within(.001f));

            Draw(game, view, units);
            Draw(game, view, units);
            model = (AtlasVesselStudyAppearance)view.Model(sub);
            Assert.That(GestureDrive(model, "Hatch"), Is.InRange(.45f, .85f));

            for (int i = 0; i < 5; i++) Draw(game, view, units);
            AssertHatchAtRest((AtlasVesselStudyAppearance)view.Model(sub));
        }

        [Test]
        public void EnemyViewClearsStrategicApertureHistoryOnSightLossAndNeverReplaysHiddenEvents()
        {
            using var game = new CombatTestWorld(DeepSeaMap(36, 24, 14), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 4, 4, 175, 162, 163, 164, 165, 120),
                    CombatTestWorld.Funded(4, 30, 4, 175)
                }
            });
            var siloT2 = FindUnit(game, 162);
            var siloT3 = FindUnit(game, 163);
            var defT2 = FindUnit(game, 164);
            var defT3 = FindUnit(game, 165);
            var sub = FindUnit(game, 120);
            var tracked = new[] { siloT2, siloT3, defT2, defT3, sub };

            using var view = new AtlasBattlefieldAppearanceTests.View(game, team: 1);
            foreach (var unit in tracked) view.Attach(unit);

            // 敌方持续目视（含敌潜艇对 120 的水下目视）：实况开盖与反导塔灯正常动画。
            Draw(game, view, tracked, IntelMask.Optical);
            AssertAllAtRest();

            uint liveTick = NextTick(game);
            SetLiveEvents(liveTick);
            for (int i = 0; i < 4; i++) Draw(game, view, tracked, IntelMask.Optical);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT2), 1f);
            AssertSiloStroke((AtlasStrategicAppearance)view.Model(siloT3), 1f);
            AssertLanternStroke((AtlasStrategicAppearance)view.Model(defT2), 1f);
            AssertLanternStroke((AtlasStrategicAppearance)view.Model(defT3), 1f);
            Assert.That(GestureDrive((AtlasVesselStudyAppearance)view.Model(sub), "Hatch"),
                Is.EqualTo(1f).Within(.001f));

            // 脉冲中途失去目视（陆基退化为雷达，深潜 120 仅有水面声呐）：模型隐藏并清零历史。
            DrawWithSight(game, view, new[]
            {
                (siloT2, IntelMask.Radar), (siloT3, IntelMask.Radar),
                (defT2, IntelMask.Radar), (defT3, IntelMask.Radar),
                (sub, IntelMask.Sonar)
            });
            foreach (var unit in tracked) Assert.That(view.Model(unit), Is.Null);

            // 立即恢复目视时，即使仍在原脉冲窗口内，也不得续演失去目视前的开盖动作。
            Draw(game, view, tracked, IntelMask.Optical);
            AssertAllAtRest();

            // 迷雾中（建筑无视野，深潜 120 仅被水面单位声呐探测）发生发射/拦截，重获目视后绝不补演。
            var hiddenSight = new[]
            {
                (siloT2, IntelMask.None), (siloT3, IntelMask.None),
                (defT2, IntelMask.None), (defT3, IntelMask.None),
                (sub, IntelMask.Sonar)
            };
            DrawWithSight(game, view, hiddenSight);
            foreach (var unit in tracked) Assert.That(view.Model(unit), Is.Null);

            SetLiveEvents(NextTick(game));
            DrawWithSight(game, view, hiddenSight);
            foreach (var unit in tracked) Assert.That(view.Model(unit), Is.Null);

            Draw(game, view, tracked, IntelMask.Optical);
            AssertAllAtRest();
            Draw(game, view, tracked, IntelMask.Optical);
            AssertAllAtRest();

            // 恢复目视当刻恰好发生事件（非连续目视）同样不得触发开盖。
            DrawWithSight(game, view, hiddenSight);
            foreach (var unit in tracked) Assert.That(view.Model(unit), Is.Null);
            SetLiveEvents(NextTick(game));
            Draw(game, view, tracked, IntelMask.Optical);
            AssertAllAtRest();
            Draw(game, view, tracked, IntelMask.Optical);
            AssertAllAtRest();

            void SetLiveEvents(uint tick)
            {
                game.Manager.SetComponentData(siloT2, new AtlasStrategicApertureState { LastLaunchTick = tick });
                game.Manager.SetComponentData(siloT3, new AtlasStrategicApertureState { LastLaunchTick = tick });
                game.Manager.SetComponentData(defT2, new AtlasStrategicApertureState { LastInterceptTick = tick });
                game.Manager.SetComponentData(defT3, new AtlasStrategicApertureState { LastInterceptTick = tick });
                game.Manager.SetComponentData(sub, new AtlasStrategicApertureState { LastLaunchTick = tick });
            }

            void AssertAllAtRest()
            {
                AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT2));
                AssertSiloAtRest((AtlasStrategicAppearance)view.Model(siloT3));
                AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT2));
                AssertLanternAtRest((AtlasStrategicAppearance)view.Model(defT3));
                AssertHatchAtRest((AtlasVesselStudyAppearance)view.Model(sub));
            }
        }
    }
}
