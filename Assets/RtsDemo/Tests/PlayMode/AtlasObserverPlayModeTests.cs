#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RtsDemo.Tests.PlayMode
{
    public class AtlasObserverPlayModeTests
    {
        const string Ui = "Assets/RtsDemo/Presentation/UI/";
        FixedEngagement game;
        GameObject panel;
        PanelSettings settings;
        RenderTexture screen;
        SpectatorHudController hud;

        [SetUp]
        public void CreateSpectator()
        {
            game = new FixedEngagement();
            panel = new GameObject("Atlas observer");
            panel.SetActive(false);
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>(Ui + "SpectatorPanelSettings.asset"));
            screen = new RenderTexture(1920, 1080, 24);
            screen.Create();
            settings.targetTexture = screen;
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("RTS_ATLAS_106_CAPTURE")))
                game.View.targetTexture = screen;
            var renderer = panel.AddComponent<PanelRenderer>();
            renderer.panelSettings = settings;
            renderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Ui + "SpectatorHud.uxml");
            hud = panel.AddComponent<SpectatorHudController>();
            panel.SetActive(true);
            hud.SetBootstrap(game.Spectator);
        }

        [TearDown]
        public void ReleaseSpectator()
        {
            Object.DestroyImmediate(panel);
            Object.DestroyImmediate(settings);
            game.View.targetTexture = null;
            Object.DestroyImmediate(screen);
            game.Dispose();
        }

        void Capture(string name)
        {
            string folder = System.Environment.GetEnvironmentVariable("RTS_ATLAS_106_CAPTURE");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            var previous = RenderTexture.active;
            var image = new Texture2D(screen.width, screen.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = screen;
                image.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(image);
            }
        }

        // Original Canis Fjord, standard economy and AI. Only the starting units differ.
        void Start(params (int side, ushort id)[] extra)
        {
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.CanisFjord, 42);
            MatchSetup setup;
            using (var query = game.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton)))
                setup = config.BuildMatchSetup(config.BuildMap(), query.GetSingleton<UnitCatalogSingleton>().Catalog);
            foreach (var (side, id) in extra)
                setup.Seats[side].Loadout = setup.Seats[side].Loadout.Append(new StartingUnit { UnitId = id, Count = 1 }).ToArray();
            game.Spectator.LaunchMatch(config, null, setup);
            Assert.That(game.Spectator.PlaybackState.IsPaused, Is.True);
        }

        [UnityTest]
        public IEnumerator EachTeamCanLocateItsOwnRequestAndSeeWhoWasAlreadyThere()
        {
            var config = MatchLaunchConfig.CreateDefault(2, MapPreset.IsisCaldera, 17);
            foreach (byte seat in config.GetAiControlledSeatIndices()) config.SetSeatFaction(seat, Faction.Atlas);
            MatchSetup setup;
            using (var query = game.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton)))
                setup = config.BuildMatchSetup(config.BuildMap(), query.GetSingleton<UnitCatalogSingleton>().Catalog);
            for (int i = 0; i < setup.Seats.Length; i++)
                if (setup.Seats[i].SeatIndex is 0 or 4)
                    setup.Seats[i].Loadout = setup.Seats[i].Loadout
                        .Append(new StartingUnit { UnitId = 111, Count = 1 })
                        .Append(new StartingUnit { UnitId = 112, Count = 1 }).ToArray();
            game.Spectator.LaunchMatch(config, null, setup);
            // 两队都目视到己方核心附近的敌人，友军突袭车已在当地。让双方在同一轮发起各自的第一次求援。
            for (byte team = 0; team < 2; team++)
            {
                byte responder = (byte)(team * 4);
                var core = Unit((byte)(responder + 1), 101);
                var position = game.Manager.GetComponentData<UnitPose>(core).Position;
                Place(Unit(responder, 112), position + new float2(-8, 0));
                var echo = new IntelEcho { Mask = IntelMask.Optical, Position = position + new float2(4, 0) };
                game.Manager.SetComponentData(Unit((byte)(4 - responder), 111),
                    team == 0 ? new TeamIntel { Team0 = echo } : new TeamIntel { Team1 = echo });
            }
            game.Step();
            yield return null;
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Count(e => e.Event.EventKind == AiEventKind.Support), Is.EqualTo(6));
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            hud.SetEventFeedFilters(null, null, DoctrineEventFilterCategory.Objectives);
            foreach (int team in new[] { 0, 1, 0, -1 })
            {
                hud.SetObserverTeam(team);
                yield return null;
                var reports = hud.AnalyticsState.FilterEvents(category: DoctrineEventFilterCategory.Objectives)
                    .Select(entry => entry.Event).Where(e => e.Task == AtlasTacticalTask.Support).ToArray();
                Assert.That(reports.Count(e => e.EventKind == AiEventKind.Support), Is.EqualTo(team < 0 ? 6 : 3));
                Assert.That(reports.Count(e => e.EventKind == AiEventKind.TacticalAssignment), Is.EqualTo(team < 0 ? 2 : 1));
                Assert.That(reports.Count(e => e.EventKind == AiEventKind.ObjectiveAssigned), Is.EqualTo(team < 0 ? 2 : 1));
                foreach (var e in reports)
                {
                    if (team >= 0) Assert.That(e.TeamIndex, Is.EqualTo(team));
                    Assert.That(hud.AnalyticsState.TryGetFocusTarget(e.Sequence, out var point), Is.True);
                    Assert.That(point, Is.EqualTo(new Vector2(e.Position.x, e.Position.y)));
                    var row = hud.Root.Q($"doctrine-event-row-{e.Sequence}");
                    var detail = row.Q<Label>(className: "event-detail");
                    Assert.That(detail.text, Does.Contain("Request 1").And.Not.Contain("Wave").And.Not.Contain("Route"));
                    if (e.EventKind is AiEventKind.TacticalAssignment or AiEventKind.ObjectiveAssigned) continue;
                    Assert.That(row.Q<Label>(className: "event-kind-pill").text, Is.EqualTo("Allied support"));
                    var phase = (AtlasSupportPhase)e.Route;
                    if (phase == AtlasSupportPhase.Requested)
                        Assert.That(detail.text, Does.Contain("Core").And.Contain("until").And.Contain("Visual"));
                    else
                        Assert.That(detail.text, Does.Contain("Unit").And.Contain(
                            phase == AtlasSupportPhase.Accepted ? "Accepted" : "On site"));
                    Assert.That(detail.isElided, Is.False, detail.text);
                }
            }
        }

        [UnityTest]
        public IEnumerator TheTacticsDrawerShowsBothRouteAssessmentsOnlyToTheirTeamAndTheObserver()
        {
            Start((0, 113), (1, 113));
            // 固定一对双方战报，只核对面板过滤、地点和措辞。路线选择另由原图仿真验证。
            var events = game.Manager.GetBuffer<AiDoctrineEvent>(game.Match);
            for (byte team = 0; team < 2; team++)
            for (int route = 1; route <= 2; route++)
                events.Add(new AiDoctrineEvent
                {
                    Sequence = (uint)events.Length + 1, Tick = 1, MatchTimeSeconds = 1d / 30,
                    SeatIndex = (byte)(team * 4), TeamIndex = team, Faction = Faction.Atlas,
                    EventKind = AiEventKind.RouteAssessment, Task = AtlasTacticalTask.ScoutRoute,
                    Route = route, Wave = 2, TargetCell = new int2(10 + team * 40, route * 10),
                    Position = new float2(42 + team * 160, route * 40 + 2),
                    Reason = route == 1 ? AtlasTacticalReason.RouteBlocked : AtlasTacticalReason.RouteRisk,
                    ValidFields = AiEventFields.Location | AiEventFields.PrivatePlan
                });
            game.Step();
            yield return null;
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            hud.SetEventFeedFilters(null, null, DoctrineEventFilterCategory.Objectives);
            foreach (int team in new[] { 0, 1, -1 })
            {
                hud.SetObserverTeam(team);
                yield return null;
                var reports = hud.AnalyticsState.FilterEvents(category: DoctrineEventFilterCategory.Objectives)
                    .Select(entry => entry.Event).Where(e => e.EventKind == AiEventKind.RouteAssessment).ToArray();
                Assert.That(reports.Length, Is.EqualTo(team < 0 ? 4 : 2));
                foreach (var e in reports)
                {
                    if (team >= 0) Assert.That(e.TeamIndex, Is.EqualTo(team));
                    Assert.That(e.Route, Is.InRange(1, 2));
                    Assert.That(hud.AnalyticsState.TryGetFocusTarget(e.Sequence, out var point), Is.True);
                    Assert.That(point, Is.EqualTo(new Vector2(42 + e.TeamIndex * 160, e.Route * 40 + 2)));
                    var row = hud.Root.Q($"doctrine-event-row-{e.Sequence}");
                    Assert.That(row.Q<Label>(className: "event-kind-pill").text, Is.EqualTo("Route assessment"));
                    var detail = row.Q<Label>(className: "event-detail");
                    Assert.That(detail.text, Does.Contain($"Route {e.Route}").And.Contain("Wave 2")
                        .And.Contain(e.Route == 1 ? "Route blocked" : "Route too risky").And.Not.Contain("Unit"));
                    Assert.That(detail.isElided, Is.False);
                }
            }
        }

        [UnityTest]
        public IEnumerator ATeamCanReadAndLocateItsOwnScoutPlanButNeverTheOpposingPlan()
        {
            Start((0, 113), (1, 113));
            game.Step();
            yield return null;
            var all = hud.LatestSnapshot.DoctrineEvents.Select(row => row.Event)
                .Where(e => e.EventKind == AiEventKind.TacticalAssignment).ToArray();
            Assert.That(all.Select(e => e.TeamIndex), Is.EquivalentTo(new byte[] { 0, 1 }));
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            hud.SetEventFeedFilters(null, null, DoctrineEventFilterCategory.Objectives);
            foreach (int team in new[] { 0, 1, 0 })
            {
                hud.SetObserverTeam(team);
                yield return null;
                var original = all.Single(e => e.TeamIndex == team);
                var task = hud.AnalyticsState.FilterEvents(category: DoctrineEventFilterCategory.Objectives)
                    .Single(e => e.Event.EventKind == AiEventKind.TacticalAssignment).Event;
                Assert.That(task.Task, Is.EqualTo(AtlasTacticalTask.Scout));
                Assert.That(task.Reason, Is.EqualTo(AtlasTacticalReason.Search));
                Assert.That(task.Position, Is.EqualTo(original.Position));
                Assert.That(hud.LatestSnapshot.DoctrineEvents.All(e => e.Event.TeamIndex == team), Is.True);
                Assert.That(hud.AnalyticsState.TryGetFocusTarget(task.Sequence, out var focus), Is.True);
                Assert.That(focus, Is.EqualTo(new Vector2(original.Position.x, original.Position.y)));
                var row = hud.Root.Q($"doctrine-event-row-{task.Sequence}");
                var detail = row.Q<Label>(className: "event-detail");
                Assert.That(detail.text, Does.Contain("Scout").And.Contain("Search area"));
                Assert.That(detail.isElided, Is.False);
                Assert.That(hud.TryFocusDoctrineEvent(task.Sequence), Is.True);
                TestContext.WriteLine($"第 {task.Tick} 刻，队伍 {team + 1} 看到 {detail.text}，镜头定位到 {focus}");
            }
            hud.SetObserverTeam(-1);
            Assert.That(hud.AnalyticsState.Entries.Count(e => e.Event.EventKind == AiEventKind.TacticalAssignment), Is.EqualTo(2));
            Assert.That(game.Tick, Is.EqualTo(1));
        }

        Entity Unit(byte seat, ushort id)
        {
            var m = game.Manager;
            using var query = m.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(Health));
            using var units = query.ToEntityArray(Allocator.Temp);
            return units.Single(e => m.GetComponentData<UnitIdentity>(e).UnitId == id &&
                m.GetComponentData<UnitSeatTeam>(e).SeatIndex == seat);
        }

        void Place(Entity unit, float2 position)
        {
            var m = game.Manager;
            using var maps = m.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = m.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var id = m.GetComponentData<UnitIdentity>(unit);
            var definition = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.GetByIndex(id.CatalogIndex);
            var site = UnitPlacement.At(ref map, definition, position);
            Assert.That(site.Allowed, Is.True, $"{id.UnitId} at {position} blocked by {site.Reason}");
            m.SetComponentData(unit, new UnitPose { Position = site.Center.xz, Elevation = site.Center.y });
        }

        void Guard(Entity enemy)
        {
            var m = game.Manager;
            using var maps = m.CreateEntityQuery(typeof(MapBlueprintSingleton));
            float size = maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value.CellSize;
            var p = m.GetComponentData<UnitPose>(enemy).Position;
            m.SetComponentData(enemy, new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(p / size), HasDestination = true, Destination = p
            });
        }

        // A real tank fires beyond its own optics at a contact supplied by the scout.
        // Only the scripted defender receives an order. After launch the scout is lost.
        (Entity shooter, Entity defender, Entity scout) StartAmbush(bool wounded = true, ushort defenderType = 111, bool scoutInSight = false)
        {
            Start((0, 111), (0, 113), (1, defenderType));
            var shooter = Unit(0, 111);
            var scout = Unit(0, 113);
            var defender = Unit(4, defenderType);
            var m = game.Manager;
            var control = m.GetBuffer<AiControlledSeat>(game.Match);
            for (int i = control.Length - 1; i >= 0; i--)
                if (control[i].SeatIndex == 4) control.RemoveAt(i);
            Place(shooter, new float2(90, 90));
            Place(scout, scoutInSight ? new float2(98, 92) : new float2(110, 96));
            Guard(Unit(4, 101));
            game.Place(defender, new int2(22, 26), new int2(22, 26));
            if (wounded) m.SetComponentData(defender, new Health { Current = 12 });
            var zoom = game.View.GetComponent<StrategicZoomController>();
            zoom.SetView(SpectatorView.Tactical, new Vector2(90, 95));
            hud.SetObserverTeam(0);
            return (shooter, defender, scout);
        }

        [UnityTest]
        public IEnumerator ATeamSeesTheSameMuzzleAndDirectionAfterSkippingTheLaunchOfAnEqualRangeShot()
        {
            Matrix4x4? previous = null;
            foreach (bool swap in new[] { false, true })
            {
                Start((0, 111), (0, 113), (1, 111), (1, 111));
                var m = game.Manager;
                var control = m.GetBuffer<AiControlledSeat>(game.Match);
                for (int i = control.Length - 1; i >= 0; i--)
                    if (control[i].SeatIndex == 4) control.RemoveAt(i);
                var tank = Unit(0, 111);
                Place(tank, new float2(90, 90));
                Place(Unit(0, 113), new float2(90, 80));
                Guard(Unit(4, 101));
                Entity[] targets;
                using (var query = m.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(Health)))
                using (var entities = query.ToEntityArray(Allocator.Temp))
                    targets = entities.ToArray().Where(e => m.GetComponentData<UnitIdentity>(e).UnitId == 111 &&
                        m.GetComponentData<UnitSeatTeam>(e).SeatIndex == 4).OrderBy(e => m.GetComponentData<SimId>(e).Value).ToArray();
                Place(targets[swap ? 1 : 0], new float2(88, 104));
                Place(targets[swap ? 0 : 1], new float2(92, 104));
                foreach (var target in targets) Guard(target);
                game.View.GetComponent<StrategicZoomController>().SetView(SpectatorView.Tactical, new Vector2(90, 95));
                hud.SetObserverTeam(0);
                yield return null;
                game.Step();
                var shot = m.GetBuffer<Projectile>(game.Match, true).AsNativeArray().ToArray().Single();
                Assert.That(shot.AnonymousAim, Is.True);
                Assert.That(shot.AimPosition, Is.EqualTo(new float2(88, 104)));
                foreach (var target in targets)
                    Assert.That(m.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.Radar));
                game.Step(); // 倍速时，两刻仿真之间不绘制画面。
                yield return null;
                var effects = game.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
                Assert.That(effects.TracerCount, Is.EqualTo(1));
                var frame = effects.BodyMatrix(0, 0);
                var tip = game.Model(tank).EffectOrigin.position;
                Assert.That(Vector3.Distance(frame.MultiplyPoint3x4(Vector3.zero), tip), Is.LessThan(.001f));
                yield return null;
                Assert.That(effects.BodyMatrix(0, 0), Is.EqualTo(frame));
                game.Step();
                yield return null;
                var next = effects.BodyMatrix(0, 0);
                Assert.That(next, Is.Not.EqualTo(frame));
                var direction = math.normalize(new float2(next.m02, next.m22));
                Assert.That(math.dot(direction, math.normalize(shot.Velocity.xz)), Is.GreaterThan(.9999f));
                if (previous.HasValue) Assert.That(next, Is.EqualTo(previous.Value));
                previous = next;
            }
        }

        [UnityTest]
        public IEnumerator OwnTracerStopsAtTheOpticalBoundaryWhileTheRoundRemainsInFlight()
        {
            var (shooter, target, scout) = StartAmbush();
            var m = game.Manager;
            var effects = game.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            yield return null;
            while (game.Tick < 15 && m.GetBuffer<Projectile>(game.Match).Length == 0) game.Step();
            var shot = m.GetBuffer<Projectile>(game.Match).AsNativeArray().ToArray().Single();
            Assert.That(shot.SourceId, Is.EqualTo(m.GetComponentData<SimId>(shooter).Value));
            Assert.That(m.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.Radar));
            yield return null;
            Assert.That(effects.TracerCount, Is.EqualTo(1), "The team must see its own shot leave the barrel");
            Assert.That(effects.FlashCount, Is.EqualTo(1));
            yield return null;
            Capture("muzzle");
            m.SetComponentData(scout, new Health());
            for (int age = 1; age <= 11; age++)
            {
                game.Step();
                yield return null;
                Assert.That(m.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.None));
                Assert.That(m.GetComponentData<WeaponState>(shooter).TargetId, Is.Zero);
                Assert.That(m.GetBuffer<Projectile>(game.Match).Length, Is.EqualTo(1));
                if (age == 5) Assert.That(effects.TracerCount, Is.EqualTo(1));
            }
            hud.SetObserverTeam(-1);
            yield return null;
            Assert.That(effects.TracerCount, Is.EqualTo(1));
            var body = effects.BodyMatrix(0, 0).MultiplyPoint3x4(Vector3.zero);
            var origin = m.GetComponentData<UnitPose>(shooter).Position;
            float distance = math.distance(origin, new float2(body.x, body.z));
            Assert.That(distance, Is.GreaterThan(10));
            hud.SetObserverTeam(0);
            yield return null;
            TestContext.WriteLine($"第 {shot.LaunchTick} 刻发射，侦察车损失后第 {game.Tick} 刻弹体距坦克 {distance:F2}，本队看到 {effects.TracerCount} 条弹道");
            Assert.That(effects.TracerCount, Is.Zero);
            yield return null;
            Capture("lost-sight");
            Assert.That(effects.FlashCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator AHiddenKillAndAMissHaveIdenticalTeamAccountsAndHistory()
        {
            AiDoctrineEvent[] priorOrders = null;
            string priorReadout = null;
            foreach (bool evade in new[] { true, false })
            {
                var (shooter, target, scout) = StartAmbush();
                var m = game.Manager;
                game.Step();
                var shot = m.GetBuffer<Projectile>(game.Match).AsNativeArray().ToArray().Single();
                Assert.That(shot.SourceId, Is.EqualTo(m.GetComponentData<SimId>(shooter).Value));
                Assert.That(m.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.Radar));
                m.SetComponentData(scout, new Health());
                game.Step();
                Assert.That(m.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.None));
                if (evade) game.Place(target, new int2(26, 26), new int2(26, 26));
                hud.SetObserverTeam(-1);
                for (int second = 1; second <= 2; second++)
                {
                    while (game.Tick < second * MatchState.TickRate) game.Step();
                    yield return null;
                }

                var actual = hud.LatestSnapshot.Seats[0].Ledger;
                Assert.That(m.HasComponent<Wreckage>(target), Is.EqualTo(!evade));
                Assert.That((actual.TotalDamageDealt, actual.Killed), Is.EqualTo(evade ? (0d, 0) : (12d, 1)));
                Assert.That(actual.Lost, Is.EqualTo(1), "The lost scout must be reported to its own side");
                var before = TickDigest.Capture(m, game.Match);
                hud.SetObserverTeam(1);
                Assert.That(hud.LatestSnapshot.Seats[4].Ledger.Lost, Is.EqualTo(evade ? 0 : 1));
                hud.SetObserverTeam(0);
                var seen = hud.LatestSnapshot.Seats[0].Ledger;
                TestContext.WriteLine($"第 {shot.LaunchTick} 刻发射，失联后{(evade ? "落空" : "击毁")}，全知伤害 {actual.TotalDamageDealt}、击毁 {actual.Killed}，本队伤害 {seen.TotalDamageDealt}、击毁 {seen.Killed}、损失 {seen.Lost}");
                Assert.That((seen.TotalDamageDealt, seen.Killed, seen.MassKilled, seen.Land.Killed),
                    Is.EqualTo((0d, 0, 0d, 0)));
                Assert.That((seen.Lost, seen.MassLost, seen.Land.Lost), Is.EqualTo((1, 35d, 1)));
                Assert.That(seen.KillLossRatio, Is.Zero);
                var orders = hud.AnalyticsState.Entries.Select(row => row.Event).ToArray();
                Assert.That(orders.Any(e => e.EventKind == AiEventKind.TacticalAssignment), Is.True);
                if (priorOrders != null) CollectionAssert.AreEqual(priorOrders, orders);
                priorOrders = orders;

                hud.SetAnalyticsDrawerOpen(true);
                hud.SelectAnalyticsTab(AnalyticsDrawerTab.Ledger);
                Assert.That(hud.Root.Q<Label>("ledger-row-0-dmg").text, Is.EqualTo("0"));
                hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
                hud.SelectChartGroup(TelemetryChartGroup.CombatExchange);
                Assert.That(hud.TimeSeries.Count, Is.EqualTo(3));
                for (int index = 1; index <= 2; index++)
                {
                    var series = hud.TimeSeries;
                    var team = series.GetSample(index).TeamAlpha;
                    var seat = series.GetSeatSample(index, 0);
                    Assert.That((team.CumulativeDamageDealt, team.CumulativeMassKilled, team.CumulativeMassLost),
                        Is.EqualTo((0d, 0d, 35d)));
                    Assert.That((seat.CumulativeDamageDealt, seat.CumulativeMassKilled, seat.CumulativeMassLost),
                        Is.EqualTo((0d, 0d, 35d)));
                    Assert.That(series.GetSeatSample(index, 4).Enabled, Is.False);
                }
                string readout = "";
                foreach (var mode in new[] { TelemetrySeriesViewMode.TeamAggregate, TelemetrySeriesViewMode.AllSeats })
                {
                    hud.SelectChartViewMode(mode);
                    foreach (var measure in new[] { TelemetryChartSubMetric.Primary, TelemetryChartSubMetric.Secondary })
                    {
                        hud.SelectChartSubMetric(measure);
                        hud.HoverChartAtTime(1);
                        readout += hud.AnalyticsChartsView.CurrentHoverReadout;
                    }
                }
                Assert.That(readout, Does.Contain("00:01").And.Not.Contain("S5"));
                if (priorReadout != null) Assert.That(readout, Is.EqualTo(priorReadout));
                priorReadout = readout;
                hud.SetObserverTeam(-1);
                Assert.That(hud.TimeSeries.GetSample(1).TeamAlpha.CumulativeDamageDealt, Is.EqualTo(actual.TotalDamageDealt));
                Assert.That(hud.LatestSnapshot.Seats[0].Ledger, Is.EqualTo(actual));
                Assert.That(TickDigest.FirstDifference(new[] { before }, new[] { TickDigest.Capture(m, game.Match) }), Is.Null);
            }
        }

        [UnityTest]
        public IEnumerator OnlyVisuallyConfirmedDamageAndKillsAreLabelledAsKnown()
        {
            var (_, defender, _) = StartAmbush();
            game.Place(defender, new int2(22, 24), new int2(22, 24));
            game.Step();
            Assert.That(game.Manager.GetComponentData<TeamIntel>(defender).Team0.Mask.HasFlag(IntelMask.Optical), Is.True);
            while (game.Tick < MatchState.TickRate) game.Step();
            yield return null;
            hud.SetAnalyticsDrawerOpen(true);
            var known = hud.LatestSnapshot.Seats[0].Ledger;
            Assert.That((known.TotalDamageDealt, known.Killed, known.MassKilled, known.Land.Killed),
                Is.EqualTo((12d, 1, 35d, 1)));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-dmg").text, Is.EqualTo("12"));
            Assert.That(hud.TimeSeries.GetSample(1).TeamAlpha.CumulativeDamageDealt, Is.EqualTo(12));
            Assert.That(hud.TimeSeries.GetSeatSample(1, 0).CumulativeMassKilled, Is.EqualTo(35));
            Assert.That(hud.Root.Q<Label>("ledger-grp-exchange").text, Does.Contain("CONFIRMED").And.Contain("UNKNOWN"));
            yield return null;
            Capture("confirmed");
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
            hud.SelectChartGroup(TelemetryChartGroup.CombatExchange);
            hud.HoverChartAtTime(1);
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Contain("12").And.Contain("CONFIRMED"));
            hud.SetObserverTeam(-1);
            Assert.That(hud.Root.Q<Label>("ledger-grp-exchange").text, Is.EqualTo("COMBAT EXCHANGE"));
            TestContext.WriteLine($"目视确认击毁，队伍统计保留 {known.TotalDamageDealt} 点伤害、{known.Killed} 次击毁和 {known.MassKilled} 物质的击毁价值");
        }

        [UnityTest]
        public IEnumerator AHiddenOpponentOrderCannotChangeOurEventNumbersOrActors()
        {
            AiDoctrineEvent[] baseline = null;
            foreach (bool extraScout in new[] { false, true })
            {
                if (extraScout) Start((0, 113), (1, 113));
                else Start((1, 113));
                game.Step();
                hud.SetObserverTeam(-1);
                yield return null;
                var all = hud.AnalyticsState.Entries.Select(e => e.Event).ToArray();
                Assert.That(all.Count(e => e.TeamIndex == 0 && e.EventKind == AiEventKind.TacticalAssignment),
                    Is.EqualTo(extraScout ? 1 : 0));
                hud.SetObserverTeam(1);
                var seen = hud.AnalyticsState.Entries.Select(e => e.Event).ToArray();
                var plan = seen.Single(e => e.EventKind == AiEventKind.TacticalAssignment);
                Assert.That(plan.ActorSimId, Is.Positive);
                Assert.That(seen.Any(e => e.EventKind == AiEventKind.ObjectiveAssigned && e.ActorSimId == plan.ActorSimId), Is.True);
                TestContext.WriteLine($"对手额外派出侦察车 {extraScout}，本队计划记录 {plan.Sequence}，行动单位 {plan.ActorSimId}");
                if (baseline != null) CollectionAssert.AreEqual(baseline, seen);
                baseline = seen;
                hud.SetObserverTeam(0);
                Assert.That(hud.TryFocusDoctrineEvent(plan.Sequence), Is.False);
            }
        }

        [UnityTest]
        public IEnumerator AHiddenReinforcementCannotChangeTheVisibleCoreEngagementOrItsTeamReport()
        {
            AiDoctrineEvent[] baseline = null;
            foreach (bool extra in new[] { false, true })
            {
                if (extra) Start((1, 112), (1, 111), (1, 113), (0, 111));
                else Start((1, 112), (1, 111), (1, 113));
                var m = game.Manager;
                var control = m.GetBuffer<AiControlledSeat>(game.Match);
                for (int i = control.Length - 1; i >= 0; i--)
                    if (control[i].SeatIndex == 0) control.RemoveAt(i);
                var core = Unit(0, 101);
                Guard(core);
                if (extra) game.Place(Unit(0, 111), new int2(13, 45), new int2(13, 45));
                while (game.Tick < 14) game.Step();
                // 复现天狼星峡湾中甲队核心和乙队作战成员的相对位置。
                Place(Unit(4, 112), new float2(62, 114));
                Place(Unit(4, 111), new float2(66, 119));
                Place(Unit(4, 113), new float2(38, 140));
                foreach (ushort type in new ushort[] { 112, 111, 113 }) Guard(Unit(4, type));
                game.Step();
                game.Step();
                Assert.That(m.GetComponentData<TeamIntel>(core).Team1.Mask.HasFlag(IntelMask.Optical), Is.True);
                if (extra) Assert.That(m.GetComponentData<TeamIntel>(Unit(0, 111)).Team1.Mask, Is.EqualTo(IntelMask.None));
                hud.SetObserverTeam(1);
                yield return null;
                hud.SetAnalyticsDrawerOpen(true);
                hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
                hud.SetEventFeedFilters(null, null, DoctrineEventFilterCategory.Objectives);
                yield return null;
                var observed = hud.LatestSnapshot.DoctrineEvents.Select(row => row.Event).ToArray();
                var plans = observed.Where(e => e.Reason == AtlasTacticalReason.CoreInRange).ToArray();
                Assert.That(plans, Has.Length.EqualTo(2));
                Assert.That(observed.All(e => e.TeamIndex == 1), Is.True);
                Assert.That(hud.LatestSnapshot.TeamAlpha, Is.EqualTo(default(TeamTelemetrySnapshot)));
                if (baseline != null) CollectionAssert.AreEqual(baseline, observed);
                baseline = observed;
                foreach (var plan in plans)
                {
                    Assert.That(plan.IntelMask.HasFlag(IntelMask.Optical), Is.True);
                    Assert.That(plan.ObservedTick, Is.EqualTo(15));
                    var row = hud.Root.Q($"doctrine-event-row-{plan.Sequence}");
                    var label = row.Q<Label>(className: "event-detail");
                    Assert.That(label.text, Does.Contain("Core in range").And.Contain("Visual"));
                    Assert.That(label.isElided, Is.False);
                }
                hud.SetObserverTeam(0);
                Assert.That(hud.LatestSnapshot.DoctrineEvents.Any(row =>
                    row.Event.Reason == AtlasTacticalReason.CoreInRange), Is.False);
                Assert.That(hud.TryFocusDoctrineEvent(plans[0].Sequence), Is.False);
            }
        }

        [UnityTest]
        public IEnumerator TacticsButtonLinksOrdersToPlansAndKeepsTheLastRadarPositionFixed()
        {
            var (_, target, _) = StartAmbush(false);
            var m = game.Manager;
            while (game.Tick < 15) game.Step();
            var last = m.GetComponentData<TeamIntel>(target).Team0;
            Assert.That(last.Mask, Is.EqualTo(IntelMask.Radar));
            yield return null;
            var links = m.GetComponentData<UnitLayerLinks>(target);
            float Alpha(Entity layer) => m.GetComponentData<UnitVisualParams>(layer).Value.x;
            Assert.That(Alpha(links.RadarSquare), Is.EqualTo(1));
            Assert.That(Alpha(links.IconEntity), Is.Zero);
            Assert.That(SpectatorMotion.TryGetPose(m, target, out _, out _), Is.False);
            game.Place(target, new int2(14, 17), new int2(14, 17));
            while (game.Tick < 31) game.Step();
            yield return null;
            Assert.That(m.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(Alpha(links.RadarSquare), Is.Zero);
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            var button = hud.Root.Q<Button>("event-cat-tactics");
            Assert.That(button, Is.Not.Null, "The spectator needs a way to filter orders and plans together");
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }
            yield return null;
            Assert.That(button.ClassListContains("hud-btn--active"), Is.True);
            var events = hud.AnalyticsState.Entries.Select(e => e.Event).ToArray();
            var historical = events.Single(e => e.EventKind == AiEventKind.TacticalAssignment &&
                e.Reason == AtlasTacticalReason.LastSeen);
            Assert.That(historical.ObservedTick, Is.EqualTo(15));
            Assert.That(historical.IntelMask, Is.EqualTo(IntelMask.Radar));
            Assert.That(historical.Position, Is.EqualTo(last.Position));
            Label Detail(AiDoctrineEvent e) => hud.Root.Q($"doctrine-event-row-{e.Sequence}").Q<Label>(className: "event-detail");
            var detail = Detail(historical);
            Assert.That(detail.text, Does.Contain("Check last position").And.Contain("Radar 00:00.50"));
            Assert.That(detail.isElided, Is.False);
            string unit = $"Unit {historical.ActorSimId} ";
            Assert.That(detail.text, Does.Contain(unit));
            var movement = events.Last(e => e.EventKind == AiEventKind.ObjectiveAssigned && e.ActorSimId == historical.ActorSimId);
            Assert.That(Detail(movement).text, Does.Contain(unit));
            Assert.That(hud.TryFocusDoctrineEvent(historical.Sequence), Is.True);
            var zoom = game.View.GetComponent<StrategicZoomController>();
            var expected = new Vector2(last.Position.x, last.Position.y);
            Assert.That(zoom.FocusLocation, Is.EqualTo(expected));
            yield return null;
            Capture("radar-history");
            game.Place(target, new int2(22, 25), new int2(22, 25));
            game.Step();
            yield return null;
            Assert.That(m.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That(Alpha(links.RadarSquare), Is.EqualTo(1));
            Assert.That(Alpha(links.IconEntity), Is.Zero);
            Assert.That(zoom.FocusLocation, Is.EqualTo(expected));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            yield return null;
            Capture("radar-return");
            TestContext.WriteLine($"第 {historical.Tick} 刻的侦察记录 {detail.text}，重新收到匿名信号后镜头仍位于 {zoom.FocusLocation}");
        }

        [UnityTest]
        public IEnumerator AVisibleEngagementKeepsTheTeamScopeUntilTheFullPostMatchReport()
        {
            var (shooter, defender, _) = StartAmbush(wounded: false, scoutInSight: true);
            var m = game.Manager;
            game.Place(defender, new int2(22, 24), new int2(22, 24));
            game.View.GetComponent<StrategicZoomController>().SetView(SpectatorView.Tactical, new Vector2(94, 91.5f));
            while (game.Tick < 16) game.Step();
            yield return null;
            Assert.That(m.GetComponentData<TeamIntel>(defender).Team0.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(game.Model(shooter), Is.Not.Null);
            Assert.That(game.Model(defender), Is.Not.Null);
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            hud.SetEventFeedFilters(null, null, DoctrineEventFilterCategory.Objectives);
            yield return null;
            var report = hud.LatestSnapshot.DoctrineEvents.Select(row => row.Event).Last(e =>
                e.EventKind == AiEventKind.TacticalAssignment && (e.IntelMask & IntelMask.Optical) != 0);
            var detail = hud.Root.Q($"doctrine-event-row-{report.Sequence}").Q<Label>(className: "event-detail");
            Assert.That(detail.text, Does.Contain("Visual 00:00.50").And.Contain("X 90 Z 98"));
            Assert.That(detail.isElided, Is.False);
            Assert.That(hud.LatestSnapshot.Seats[0].Ledger.TotalDamageDealt, Is.Positive);
            TestContext.WriteLine($"第 {game.Tick} 刻，双方轻型坦克目视交火。本队记录 {detail.text}，已确认伤害 {hud.LatestSnapshot.Seats[0].Ledger.TotalDamageDealt}");
            yield return null;
            Capture("optical-contact");

            // The battle, including its last live frame, is restricted to the selected team.
            Assert.That(hud.LatestSnapshot.Finished, Is.False);
            Assert.That(hud.LatestSnapshot.Seats[4].Enabled, Is.False);
            hud.SetObserverTeam(1);
            Assert.That(hud.LatestSnapshot.Seats[0].Enabled, Is.False);
            Assert.That(hud.LatestSnapshot.Seats[4].Enabled, Is.True);
            Assert.That(hud.TryFocusDoctrineEvent(report.Sequence), Is.False);
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Any(e => e.Event.TeamIndex == 0), Is.False);
            hud.SetObserverTeam(-1);
            Assert.That(hud.LatestSnapshot.Seats[0].Enabled && hud.LatestSnapshot.Seats[4].Enabled, Is.True);
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Any(e => e.Event.TeamIndex == 0), Is.True);

            hud.SetObserverTeam(0);
            Assert.That(hud.LatestSnapshot.Seats[4].Enabled, Is.False);
            // Force a terminal state through a loss on the scripted side. The post-match
            // ledger and history must include both sides even if a team was selected.
            m.SetComponentData(Unit(4, 101), new Health());
            game.Step();
            yield return null;
            Assert.That(m.GetComponentData<MatchState>(game.Match).Finished, Is.True);
            foreach (int team in new[] { 0, 1, -1 })
            {
                hud.SetObserverTeam(team);
                var final = hud.LatestSnapshot;
                Assert.That(final.Finished, Is.True);
                Assert.That(final.Seats[0].Enabled && final.Seats[4].Enabled, Is.True);
                foreach (var row in m.GetBuffer<SeatLedger>(game.Match, true))
                    Assert.That(final.Seats[row.SeatIndex].Ledger.TotalDamageDealt, Is.EqualTo(row.TotalDamageDealt));
                Assert.That(final.DoctrineEvents.Any(e => e.Event.TeamIndex == 0), Is.True);
            }
        }

        [UnityTest]
        public IEnumerator AnonymousEchoAndVisibleTracerDoNotDiscloseAHiddenChassisOrItsHeight()
        {
            Matrix4x4? previousTracer = null;
            float? previousHeight = null;
            LocalTransform? previousMarker = null;
            AiDoctrineEvent[] previousFeed = null;
            foreach (ushort type in new ushort[] { 111, 102 })
            {
                var (_, target, _) = StartAmbush(false, type);
                var m = game.Manager;
                var effects = game.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
                var links = m.GetComponentData<UnitLayerLinks>(target);
                game.Step();
                yield return null;
                while (game.Tick < 6) game.Step();
                yield return null;
                var contact = m.GetComponentData<TeamIntel>(target).Team0;
                Assert.That(contact.Mask, Is.EqualTo(IntelMask.Radar));
                Assert.That(contact.Position, Is.EqualTo(new float2(90, 106)));
                Assert.That(SpectatorMotion.TryGetPose(m, target, out _, out _), Is.False);
                Assert.That(m.GetComponentData<UnitVisualParams>(links.RadarSquare).Value.x, Is.EqualTo(1));
                Assert.That(m.GetComponentData<UnitVisualParams>(links.ChassisEntity).Value.x, Is.Zero);
                Assert.That(m.GetComponentData<UnitVisualParams>(links.IconEntity).Value.x, Is.Zero);
                Assert.That(m.GetComponentData<UnitVisualParams>(links.ShadowEntity).Value.x, Is.Zero);
                var marker = m.GetComponentData<LocalTransform>(links.RadarSquare);
                var feed = hud.LatestSnapshot.DoctrineEvents.Select(e => e.Event).ToArray();
                Assert.That(effects.TracerCount, Is.EqualTo(1));
                var tracer = effects.BodyMatrix(0, 0);
                hud.SetObserverTeam(-1);
                yield return null;
                Assert.That(SpectatorMotion.TryGetPose(m, target, out var actual, out _), Is.True);
                TestContext.WriteLine($"原型车体中心高度 {actual.Elevation:F2}，信号高度 {marker.Position.y:F2}，本队可见弹体高度 {tracer.m13:F4}，全知弹体高度 {effects.BodyMatrix(0, 0).m13:F4}");
                if (previousHeight.HasValue)
                {
                    Assert.That(actual.Elevation, Is.Not.EqualTo(previousHeight.Value));
                    Assert.That(marker, Is.EqualTo(previousMarker.Value));
                    CollectionAssert.AreEqual(previousFeed, feed);
                    Assert.That(tracer, Is.EqualTo(previousTracer.Value));
                }
                previousHeight = actual.Elevation;
                previousMarker = marker;
                previousFeed = feed;
                previousTracer = tracer;
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator OrdinaryFjordAdvanceCanBeReviewedFromTheIssuingTeam()
        {
            game.Spectator.LaunchMatch(MatchLaunchConfig.CreateDefault(1, MapPreset.CanisFjord, 42));
            hud.SetObserverTeam(0);
            yield return null;
            Assert.That(game.Tick, Is.Zero);
            AiDoctrineEvent plan = default;
            while (game.Tick < 14400 && !game.Manager.GetComponentData<MatchState>(game.Match).Finished)
            {
                for (int i = 0; i < MatchState.TickRate && !game.Manager.GetComponentData<MatchState>(game.Match).Finished; i++)
                    game.Step();
                yield return null;
                plan = hud.AnalyticsState.Entries.Select(e => e.Event).LastOrDefault(e =>
                    e.EventKind == AiEventKind.TacticalAssignment && e.Task == AtlasTacticalTask.Advance && e.Wave > 0);
                if (plan.Wave > 0) break;
            }
            Assert.That(plan.Wave, Is.Positive, "Expected an observed advance in the ordinary match");
            Assert.That(plan.IntelMask.HasFlag(IntelMask.Optical), Is.True);
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            hud.SetEventFeedFilters(null, null, DoctrineEventFilterCategory.Objectives);
            Assert.That(hud.TryFocusDoctrineEvent(plan.Sequence), Is.True);
            yield return null;
            var row = hud.Root.Q($"doctrine-event-row-{plan.Sequence}");
            var detail = row.Q<Label>(className: "event-detail");
            Assert.That(detail.text, Does.Contain($"Wave {plan.Wave}").And.Contain("Visual"));
            Assert.That(detail.isElided, Is.False);
            Assert.That(hud.AnalyticsState.Entries.All(e => e.Event.TeamIndex == 0), Is.True);
            var zoom = game.View.GetComponent<StrategicZoomController>();
            Assert.That(zoom.FocusLocation, Is.EqualTo(new Vector2(plan.Position.x, plan.Position.y)));
            TestContext.WriteLine($"天狼星峡湾 1v1 普通开局，种子 42，第 {plan.Tick} 刻下达推进计划 {detail.text}。");
            yield return null;
            Capture("ordinary-advance");
            hud.SetObserverTeam(1);
            Assert.That(hud.TryFocusDoctrineEvent(plan.Sequence), Is.False);
            Assert.That(hud.HighlightedDoctrineEventSequence, Is.Null);
            Assert.That(zoom.FocusLocation, Is.Not.EqualTo(new Vector2(plan.Position.x, plan.Position.y)));
            Assert.That(hud.AnalyticsState.Entries.All(e => e.Event.TeamIndex == 1), Is.True);
            hud.SetObserverTeam(0);
            Assert.That(hud.TryFocusDoctrineEvent(plan.Sequence), Is.True);
        }

        [UnityTest]
        public IEnumerator AnUnseenImpactCannotRevealWhenAnAnonymousTracerStops()
        {
            int? priorVisible = null;
            foreach (ushort type in new ushort[] { 111, 122 })
            {
                var (_, defender, _) = StartAmbush(false, type);
                Place(defender, new float2(90, 100.5f));
                Guard(defender);
                var m = game.Manager;
                var effects = game.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
                game.Step();
                yield return null;
                Assert.That(effects.TracerCount, Is.EqualTo(1));
                while (game.Tick < 9) game.Step();
                yield return null;
                Assert.That(m.GetComponentData<TeamIntel>(defender).Team0.Mask, Is.EqualTo(IntelMask.Radar));
                int visible = effects.TracerCount;
                hud.SetObserverTeam(-1);
                yield return null;
                var damage = hud.LatestSnapshot.Seats[0].Ledger.TotalDamageDealt;
                TestContext.WriteLine($"第 9 刻，雷达信号中心距射手 10.5，实际伤害 {damage}，全知弹体 {effects.TracerCount}，本队曳光 {visible}");
                Assert.That(damage, Is.EqualTo(type == 111 ? 0 : 70));
                Assert.That(effects.TracerCount, Is.EqualTo(type == 111 ? 1 : 0));
                hud.SetObserverTeam(0);
                yield return null;
                Assert.That(hud.LatestSnapshot.Seats[0].Ledger.TotalDamageDealt, Is.Zero);
                Assert.That(effects.TracerCount, Is.EqualTo(visible));
                if (priorVisible.HasValue) Assert.That(visible, Is.EqualTo(priorVisible.Value));
                priorVisible = visible;
                while (game.Tick < 13) game.Step();
                yield return null;
                Assert.That(effects.TracerCount, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator AnOpticalLaunchCannotRevealAHiddenHitWhenReturningToTheTeam()
        {
            Matrix4x4? expected = null;
            foreach (bool moved in new[] { true, false })
            {
                var (shooter, defender, scout) = StartAmbush(wounded: false, defenderType: 122, scoutInSight: true);
                Place(defender, new float2(90, 100.5f));
                Guard(defender);
                var m = game.Manager;
                var effects = game.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
                game.Step();
                yield return null;
                Assert.That(m.GetComponentData<TeamIntel>(defender).Team0.Mask.HasFlag(IntelMask.Optical), Is.True);
                var shot = m.GetBuffer<Projectile>(game.Match).AsNativeArray().ToArray().Single();
                Assert.That(shot.AnonymousAim, Is.False);
                Assert.That(shot.SourceId, Is.EqualTo(m.GetComponentData<SimId>(shooter).Value));
                m.SetComponentData(scout, new Health());
                game.Step();
                Assert.That(m.GetComponentData<TeamIntel>(defender).Team0.Mask, Is.EqualTo(IntelMask.None));
                if (moved) game.Place(defender, new int2(25, 26), new int2(25, 26));
                hud.SetObserverTeam(-1);
                while (game.Tick < 9) game.Step();
                yield return null;
                Assert.That(effects.TracerCount, Is.EqualTo(moved ? 1 : 0));
                var actual = hud.LatestSnapshot.Seats[0].Ledger.TotalDamageDealt;
                Assert.That(actual, Is.EqualTo(moved ? 0 : 70));
                hud.SetObserverTeam(0);
                yield return null;
                Assert.That(hud.LatestSnapshot.Seats[0].Ledger.TotalDamageDealt, Is.Zero);
                TestContext.WriteLine($"发射时目视，第 2 刻失联，第 9 刻全知实际伤害 {actual}，切回本队后有 {effects.TracerCount} 条可见曳光");
                Assert.That(effects.TracerCount, Is.EqualTo(1));
                var tracer = effects.BodyMatrix(0, 0);
                if (expected.HasValue) Assert.That(tracer, Is.EqualTo(expected.Value));
                expected = tracer;
                while (game.Tick < 13) game.Step();
                yield return null;
                Assert.That(effects.TracerCount, Is.Zero);
            }
        }
    }
}
#endif
