using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation
{
    public sealed partial class Benchmark4v4Controller : MonoBehaviour
    {
        BenchmarkArguments args;
        readonly BenchmarkReportData report = new();
        SpectatorBootstrap bootstrap;
        SpectatorHudController hud;
        StrategicZoomController zoom;
        FixedStepSimulationSystemGroup group;
        ClashTickRecorderSystem recorder;
        ClashTickSample latest;
        uint alpha, bravo, fire;
        bool measuring;
        Entity fighter;
        Vector2 initialFighterFocus, groundAnchor;
        bool cameraActive;
        Bounds bounds;
        RenderTexture renderTarget, previousCameraTarget, previousPanelTarget;
        Camera renderCamera;
        PanelRenderer panel;
        PanelSettings previousSettings;
        bool previousClearColor;
        MatchState State => bootstrap.ActiveWorld.EntityManager.GetComponentData<MatchState>(bootstrap.ActiveMatch);
        const uint AtlasSeekTick = 18000;
        bool Ready => args.AtlasScale != 0 ? latest.Tick >= AtlasSeekTick : latest.LiveMobileUnits >= args.TargetUnits && latest.LiveSeats == 8 &&
            (!args.RequiresCombat || (RosterReady &&
            (args.Direct || latest.TickPeakInFlightProjectiles > 0) && alpha > 0 && bravo > 0 && latest.Tick-alpha < 30 && latest.Tick-bravo < 30));
        bool RosterReady => args.Direct || latest.MobileFactionMask == 7 ||
            (args.Scenario == ScenarioKind.Growth && args.Factions != null);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var tokens = new List<string>(Environment.GetCommandLineArgs());
            if (!tokens.Contains("-benchmark4v4")) return;
            // The player consumes its native window options independently of benchmark options.
            for (int i = tokens.Count-1; i >= 0; i--)
            {
                if (tokens[i] == "-popupwindow") tokens.RemoveAt(i);
                else if (tokens[i] == "-screen-width" || tokens[i] == "-screen-height" || tokens[i] == "-screen-fullscreen")
                    tokens.RemoveRange(i, Math.Min(2, tokens.Count-i));
            }
            var options = BenchmarkArguments.Parse(tokens.ToArray());
            if (options.Errors.Count != 0)
            {
                UnityEngine.Debug.LogError(string.Join("\n", options.Errors));
                var invalid = new BenchmarkReportData();
                invalid.Fail(BenchmarkStatus.InvalidArguments, string.Join("\n", options.Errors));
                Application.Quit(options.ReportPath == null ? invalid.ExitCode : invalid.Write(options.ReportPath));
                return;
            }
            new GameObject("4v4 Benchmark").AddComponent<Benchmark4v4Controller>().args = options;
        }

        IEnumerator Start()
        {
            var run = Run();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (Exception e) { report.Fail(e is IOException || e is UnauthorizedAccessException
                    ? BenchmarkStatus.OutputFailed : BenchmarkStatus.RuntimeError, e.ToString()); break; }
                yield return step;
                if (step is WaitForEndOfFrame && renderTarget)
                {
                    // Select the display explicitly: a null destination can resolve to the main camera target.
                    renderCamera.targetTexture = null;
                    try { Graphics.Blit(renderTarget, (RenderTexture)null); }
                    catch (Exception e) { report.Fail(e is IOException || e is UnauthorizedAccessException
                    ? BenchmarkStatus.OutputFailed : BenchmarkStatus.RuntimeError, e.ToString()); break; }
                    finally { renderCamera.targetTexture = renderTarget; }
                }
            }
            ReleaseCamera();
            report.StopStageCapture();
            report.DisposeTankCounters();
            ReleaseRenderTarget();
            recorder?.Unbind();
            int exit = report.Write(args.ReportPath);
            if (exit != 0) UnityEngine.Debug.LogError(string.Join("\n", report.FailureReasons));
            Application.Quit(exit);
        }

        void Record(ClashTickSample sample)
        {
            if (latest.Tick == 0) report.FirstTickPopulation = sample.LiveMobileUnits;
            latest = sample;
            if (sample.DamageDealtByTeam.x > 0) alpha = sample.Tick;
            if (sample.DamageDealtByTeam.y > 0) bravo = sample.Tick;
            if (sample.ShotsFired > 0) fire = sample.Tick;
            if (!measuring) return;
            report.RecordTick(sample, Time.frameCount);
            report.MinLiveMobileUnits = Math.Min(report.MinLiveMobileUnits, sample.LiveMobileUnits);
            report.MaxLiveMobileUnits = Math.Max(report.MaxLiveMobileUnits, sample.LiveMobileUnits);
            report.MaxStructures = Math.Max(report.MaxStructures, sample.LiveStructures);
            report.MaxWreckage = Math.Max(report.MaxWreckage, sample.WreckageCount);
            report.PeakInFlightProjectiles = Math.Max(report.PeakInFlightProjectiles, sample.TickPeakInFlightProjectiles);
            report.TwoSidedCombatSustained &= (args.AtlasScale != 0 ? sample.LiveSeats == 2 * args.AtlasScale : sample.LiveSeats == 8 && RosterReady) && alpha > 0 && bravo > 0 && fire > 0 &&
                sample.Tick-alpha < 150 && sample.Tick-bravo < 150 && sample.Tick-fire < 150;
        }

        // Use the ECS single-step manager for matched PushTime/PopTime and allocator lifetime.
        // During seek the coroutine owns stepping. Each timed phase starts with no time debt.
        sealed class WindowRate : IRateManager
        {
            readonly RateUtils.FixedRateSimpleManager step = new(1f / MatchState.TickRate);
            double origin;
            int completed, limit;
            bool pushed;

            public float Timestep { get => step.Timestep; set => step.Timestep = value; }
            public void Begin(World world, int ticks)
            {
                origin = world.Time.ElapsedTime;
                completed = 0;
                limit = ticks;
            }

            public bool ShouldGroupUpdate(ComponentSystemGroup group)
            {
                if (pushed)
                {
                    step.ShouldGroupUpdate(group);
                    pushed = false;
                }
                if (completed >= limit || group.World.Time.ElapsedTime - origin < (completed + 1) * (double)Timestep)
                    return false;
                completed++;
                pushed = step.ShouldGroupUpdate(group);
                return pushed;
            }
        }

        void Advance(bool seekClash)
        {
            var rate = group.RateManager;
            try
            {
                group.RateManager = null;
                for (int i = 0; i < 16 && !State.Finished && !(seekClash && Ready); i++) group.Update();
            }
            finally { group.RateManager = rate; }
        }

        // 从帧末恢复到下一帧渲染前。把等待指令直接交给 Start，让它继续处理异常和画面复制。
        public static IEnumerable<object> BeforeNextTankRender(Action transition)
        {
            yield return null;
            transition();
        }

        IEnumerator Run()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;
            report.Seed = args.Seed;
            report.TargetWidth = args.Width;
            report.TargetHeight = args.Height;
            report.TargetUnits = args.TargetUnits;
            report.GraphicsDeviceName = SystemInfo.graphicsDeviceName;
            report.ProcessorType = SystemInfo.processorType;
            report.SystemMemorySize = SystemInfo.systemMemorySize;
            report.VSync = QualitySettings.vSyncCount;
            report.TargetFrameRate = Application.targetFrameRate;
            report.BuildGuid = Application.buildGUID;
            report.BuildVersion = Application.version;
            report.UnityVersion = Application.unityVersion;
            report.OperatingSystem = SystemInfo.operatingSystem;
            report.GraphicsDeviceVersion = SystemInfo.graphicsDeviceVersion;
            string revisionFile = Path.Combine(Application.dataPath, "revision.txt");
            report.Revision = args.Revision ?? (File.Exists(revisionFile) ? File.ReadAllText(revisionFile).Trim() : "Unknown");
            var config = args.LaunchConfig();
            report.DescribeScenario(args,config);
            if (args.TankCheck)
            {
                report.Mode = "TankDiagnostic";
                if (!UnityEngine.Debug.isDebugBuild)
                {
                    report.Fail(BenchmarkStatus.InvalidArguments, "Tank1000 requires a development player");
                    yield break;
                }
            }
            if (args.MemoryCheck) report.Mode = "MemoryCheck";
            report.PanelEnabled = args.PanelEnabled;
            if (!report.DiagnosticsEnabled) report.UnavailableMetrics.Add("GPU time: diagnostics disabled");
            if (Screen.width != args.Width || Screen.height != args.Height)
                Screen.SetResolution(args.Width,args.Height,FullScreenMode.Windowed);
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                bootstrap = FindFirstObjectByType<SpectatorBootstrap>();
                hud = FindFirstObjectByType<SpectatorHudController>();
                if (bootstrap && hud && hud.Root != null && Camera.main && Screen.width == args.Width && Screen.height == args.Height) break;
            }
            if (Screen.width != args.Width || Screen.height != args.Height)
            {
                renderCamera = Camera.main;
                panel = hud.GetComponent<PanelRenderer>();
                previousCameraTarget = renderCamera.targetTexture;
                previousSettings = panel.panelSettings;
                previousPanelTarget = previousSettings.targetTexture;
                previousClearColor = previousSettings.clearColor;
                renderTarget = new RenderTexture(args.Width, args.Height, 24, RenderTextureFormat.ARGB32);
                if (!renderTarget.Create()) throw new InvalidOperationException("Cannot create benchmark render target");
                previousSettings.clearColor = false;
                previousSettings.targetTexture = renderTarget;
                renderCamera.targetTexture = renderTarget;
                UnityEngine.Debug.Log($"Benchmark rendering {renderTarget.width}x{renderTarget.height} to a {Screen.width}x{Screen.height} window");
                yield return null;
                yield return null;
            }
            report.ActualWidth = renderTarget ? renderTarget.width : Screen.width;
            report.ActualHeight = renderTarget ? renderTarget.height : Screen.height;
            report.AspectRatio = report.ActualWidth/(double)report.ActualHeight;
            Check(report.ActualWidth == args.Width && report.ActualHeight == args.Height, "Resolution mismatch");
            if (args.MemoryCheck)
                report.MemoryCheckpoints.Add(MemoryCheckpoint.Read("Loaded", 0));
            else if (report.DiagnosticsEnabled) report.Resources = new BenchmarkResources();
            try { bootstrap.LaunchMatch(config); }
            catch (DeploymentException e) { report.Fail(BenchmarkStatus.LoadNotReached,e.Message); yield break; }
            var launched = bootstrap.CurrentConfig;
            report.SelectedDaylight = launched.SelectedDaylight.ToString();
            report.DaylightOverride = launched.DaylightOverride.ToString();
            report.Resources?.Initialized();
            hud.LockBenchmarkInput();
            if (args.Direct && args.SpawnUnits < args.TargetUnits)
            { report.Fail(BenchmarkStatus.LoadNotReached,"Requested deployment below minimum load"); yield break; }
            zoom = Camera.main.GetComponent<StrategicZoomController>();
            // ConfigureCameraBounds centers the camera on a battlefield whose minimum is the origin.
            bounds = new Bounds(zoom.FocusPoint, 2 * zoom.FocusPoint);
            zoom.InputBlocked = true;
            zoom.SetZoom(args.View == BenchmarkView.Full ? StrategicZoomMath.MinZoom : StrategicZoomMath.MaxZoom);
            var world = bootstrap.ActiveWorld;
            if (args.TankCheck) report.ConfigureTankView(zoom, world.EntityManager);
            group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            recorder = world.GetOrCreateSystemManaged<ClashTickRecorderSystem>();
            recorder.Bind(bootstrap.ActiveMatch, Record);
            group.AddSystemToUpdateList(recorder);
            group.SortSystems();
            var window = args.EqualWork || args.AtlasScale != 0 ? new WindowRate() : null;
            if (window != null) group.RateManager = window;
            var timer = Stopwatch.StartNew();
            var endFrame = new WaitForEndOfFrame();
            yield return endFrame;
            if (args.MemoryCheck)
            {
                var points = report.MemoryCheckpoints;
                // WindowRate holds tick zero until we manually advance. Match the rematch frame boundary.
                yield return null;
                yield return endFrame;
                points.Add(MemoryCheckpoint.Read("Initialized", State.Tick));
                // Keep the busiest observed close-view frame during sustained contact.
                int peak = 0;
                while (!State.Finished && timer.Elapsed.TotalSeconds < args.TimeoutSeconds)
                {
                    if (latest.LiveMobileUnits > peak && alpha > 0 && bravo > 0 && fire > 0 &&
                        latest.Tick - Math.Min(alpha, Math.Min(bravo, fire)) < 150)
                    {
                        peak = latest.LiveMobileUnits;
                        var sample = MemoryCheckpoint.Read("CloseCombat", latest.Tick, peak);
                        if (points.Count == 2) points.Add(sample);
                        else points[2] = sample;
                    }
                    Advance(false);
                    yield return endFrame;
                }
                if (!State.Finished) { report.Fail(BenchmarkStatus.Timeout, "No settlement"); yield break; }
                recorder.Unbind();
                yield return endFrame;
                points.Add(MemoryCheckpoint.Read("Settlement", State.Tick));
                if (!bootstrap.TryRematch(bootstrap.ActiveMatch))
                    throw new InvalidOperationException("Original match could not be restarted");
                recorder.Bind(bootstrap.ActiveMatch, Record);
                zoom.SetZoom(StrategicZoomMath.MaxZoom);
                // Old presentation assets use deferred Destroy. Allow a complete render after release.
                yield return null;
                yield return endFrame;
                if (State.Tick != points[1].Tick)
                    throw new InvalidOperationException("Memory checkpoints at different simulation ticks");
                points.Add(MemoryCheckpoint.Read("Rematch", State.Tick));
                report.FinishMemoryCheck();
                yield break;
            }
            while (!Ready)
            {
                if (State.Finished) { report.Fail(BenchmarkStatus.LoadNotReached, "Match ended before clash"); yield break; }
                if (timer.Elapsed.TotalSeconds >= args.TimeoutSeconds)
                { report.Fail(BenchmarkStatus.Timeout, "Clash trigger timed out"); yield break; }
                // 给回到 1 倍速后的预热和完整采样留足时间。提前结束快进时标明实际负载。
                if (args.AtlasScale != 0 && timer.Elapsed.TotalSeconds >= 180)
                {
                    report.UnavailableMetrics.Add($"Seek stopped at Tick {latest.Tick} before {AtlasSeekTick} (180 s cap)");
                    break;
                }
                Advance(true);
                if (args.Direct && latest.LiveMobileUnits < args.TargetUnits)
                { report.Fail(BenchmarkStatus.LoadNotReached, "Population fell below minimum before warmup"); yield break; }
                if (!Ready) yield return endFrame;
            }
            report.LoadReachedTick = latest.Tick;
            Time.timeScale = 1;
            if (report.StandardCameraView && !BeginCamera(world.EntityManager)) yield break;
            timer.Restart();
            int warmupTicks = (int)(report.WarmupSeconds * MatchState.TickRate);
            window?.Begin(world, warmupTicks);
            while (window != null ? latest.Tick - report.LoadReachedTick < warmupTicks :
                timer.Elapsed.TotalSeconds < report.WarmupSeconds)
            {
                if (timer.Elapsed.TotalSeconds >= args.TimeoutSeconds)
                { report.Fail(BenchmarkStatus.Timeout, "Warmup timed out"); yield break; }
                if (State.Finished) { report.Fail(BenchmarkStatus.InsufficientWindow, "Match ended during warmup"); yield break; }
                yield return endFrame;
                if (cameraActive && !CheckCamera()) yield break;
            }
            report.WarmupElapsedSeconds = timer.Elapsed.TotalSeconds;
            if (fighter != Entity.Null) initialFighterFocus = zoom.FocusLocation;
            if (args.TankCheck) report.FindTankBatchCounter();
            report.WindowStartTick = latest.Tick;
            report.LiveSeatsAtEntry = latest.LiveSeats;
            report.MobileFactionMaskAtEntry = latest.MobileFactionMask;
            report.MinLiveMobileUnits = int.MaxValue;
            report.TwoSidedCombatSustained = true;
            if (report.DiagnosticsEnabled)
                world.EntityManager.AddComponentData(bootstrap.ActiveMatch, new FlowFieldMetrics());
            report.BeginResourceWindow();
            measuring = true;
            report.StartStageCapture();
            if (args.EqualWork)
            {
                hud.SetPlaybackSpeed(args.Speed);
                window.Begin(world, report.RequestedTicks);
            }
            if (args.AtlasScale != 0) window.Begin(world, int.MaxValue);
            timer.Restart();
            double previous = 0, nextPanel = 0;
            while (!State.Finished && previous < args.TimeoutSeconds &&
                (args.EqualWork ? report.TickCount < report.RequestedTicks : previous < args.DurationSeconds))
            {
                // 预热帧已经渲染，等首个正式帧开始后再打开计数器。
                if (args.TankCheck && report.TankFrames == 0)
                    foreach (var step in BeforeNextTankRender(report.StartTankCounters)) yield return step;
                yield return endFrame;
                double now = timer.Elapsed.TotalSeconds;
                if (cameraActive && !CheckCamera()) yield break;
                if (args.TankCheck && !report.CheckTankFrame(zoom, world.EntityManager)) yield break;
                report.CaptureFrameTiming(report.FrameSamples.Count);
                var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline
                    as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                report.RecordQuality(Time.frameCount, QualitySettings.GetQualityLevel(),
                    pipeline != null ? pipeline.renderScale : -1,
                    ScalableBufferManager.widthScaleFactor, ScalableBufferManager.heightScaleFactor);
                report.RecordFrame(Time.frameCount, (now-previous)*1000, hud.LatestSnapshot.Performance.SimEcsMs);
                previous = now;
                if (report.PanelEnabled && now >= nextPanel)
                {
                    hud.ShowBenchmarkDiagnostics(report, now, false);
                    nextPanel = now + 1;
                }
                double fraction = args.EqualWork ? report.TickCount / (double)report.RequestedTicks : now / args.DurationSeconds;
                float progress = Mathf.Clamp01((float)fraction / .8f);
                if (args.View == BenchmarkView.Sweep) zoom.SetZoom(progress == 1 ? StrategicZoomMath.MinZoom : Mathf.SmoothStep(StrategicZoomMath.MaxZoom,StrategicZoomMath.MinZoom,progress));
            }
            report.StopStageCapture();
            measuring = false;
            ReleaseCamera();
            if (fighter != Entity.Null && !report.FighterMoved)
            { report.Fail(BenchmarkStatus.InvalidLoad, "Fighter displacement below one metre"); yield break; }
            if (report.DiagnosticsEnabled)
                world.EntityManager.RemoveComponent<FlowFieldMetrics>(bootstrap.ActiveMatch);
            report.WindowEndTick = latest.Tick;
            report.SummarizeTiming(previous);
            if (report.PanelEnabled && previous > 0)
                report.FinalPanelText = hud.ShowBenchmarkDiagnostics(report, previous, true);
            if (report.TickCount == 0) report.MinLiveMobileUnits = 0;
            recorder.Unbind();
            if (args.EqualWork) hud.SetPlaybackSpeed(1);
            if (previous >= args.TimeoutSeconds)
            { report.Fail(BenchmarkStatus.Timeout, "Sampling timed out"); yield break; }
            report.EvaluateWindow();
            if (args.Direct) report.ValidateScenario(args.Scenario);
            if (State.Finished) { report.Fail(BenchmarkStatus.InsufficientWindow, "Match ended during sampling"); yield break; }

            if (args.TankCheck)
            {
                // 等末帧样本提交，但不再渲染或复制一帧画面。
                foreach (var step in BeforeNextTankRender(report.FinishTankCounters)) yield return step;
                yield break;
            }
            if (args.AtlasScale != 0) yield break;

            // The final measured frame has already been presented. All readbacks and writes follow.
            Directory.CreateDirectory(args.ScreenshotDir);
            zoom.SetZoom(StrategicZoomMath.MaxZoom);
            yield return endFrame;
            yield return endFrame;
            report.CloseupScreenshot = Capture("closeup");
            report.CloseupLayout = BenchmarkLayoutAudit.Layout(hud);
            report.CloseupFraming = Framing(false);
            zoom.SetZoom(StrategicZoomMath.MinZoom);
            yield return endFrame;
            yield return endFrame;
            report.FullmapScreenshot = Capture("fullmap");
            report.FullmapLayout = BenchmarkLayoutAudit.Layout(hud);
            report.FullmapFraming = Framing(true);
            Check(report.CloseupLayout.Passed && report.FullmapLayout.Passed, "HUD layout");
            Check(report.CloseupFraming.Passed && report.FullmapFraming.Passed, "Camera framing");
            if (args.Direct) yield break;
            timer.Restart();
            while (!State.Finished && State.Tick < 36000 && timer.Elapsed.TotalSeconds < args.TimeoutSeconds)
            { Advance(false); yield return endFrame; }
            if (!State.Finished) { report.Fail(BenchmarkStatus.Timeout, "Assassination timed out"); yield break; }
            int winner = State.WinningTeam;
            bool survivingCore = false, opponentsEliminated = true;
            foreach (var seat in world.EntityManager.GetBuffer<SeatState>(bootstrap.ActiveMatch,true))
                if (seat.TeamIndex == winner) survivingCore |= seat.LiveCores > 0;
                else opponentsEliminated &= seat.LiveCores == 0 && seat.EliminationTick > 0;
            Check(survivingCore && opponentsEliminated,"Assassination outcome");
            yield return endFrame;
            yield return endFrame;
            report.VictoryBannerAudit = BenchmarkLayoutAudit.Layout(hud,true);
            report.VictoryScreenshot = Capture("victory");
            Check(report.VictoryBannerAudit.Passed,"Victory banner");
        }

        bool BeginCamera(EntityManager manager)
        {
            // 只在预热前选一次。贴地机位固定在距地图中心最近的可见陆军位置。
            bool chase = args.View == BenchmarkView.Fighter;
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<UnitIdentity>(),
                ComponentType.ReadOnly<UnitLayerLinks>(), ComponentType.ReadOnly<Health>());
            using var units = query.ToEntityArray(Allocator.Temp);
            Entity subject = Entity.Null;
            Vector2 point = default;
            float best = float.PositiveInfinity;
            foreach (var unit in units)
            {
                if (!SpectatorMotion.TryGetPose(manager, unit, out var pose, out _)) continue;
                var id = manager.GetComponentData<UnitIdentity>(unit);
                if (id.IsStructure || (chase ? id.Domain != CombatDomain.Air || id.Role != TacticalRole.AAInterceptor
                                             : id.Domain != CombatDomain.Land)) continue;
                Vector2 position = pose.Position;
                float distance = (position - zoom.FocusLocation).sqrMagnitude;
                if (distance > best || (distance == best && unit.Index >= subject.Index)) continue;
                best = distance;
                subject = unit;
                point = position;
            }
            if (subject == Entity.Null)
            {
                report.Fail(BenchmarkStatus.InvalidLoad, $"No visible subject for {args.View}");
                return false;
            }
            if (chase)
            {
                fighter = subject;
                report.FighterUnitId = manager.GetComponentData<UnitIdentity>(fighter).UnitId;
            }
            else groundAnchor = point;
            cameraActive = true;
            zoom.BeginBenchmarkView(fighter, point);
            return CheckCamera();
        }

        bool CheckCamera()
        {
            string failure = zoom.BenchmarkViewFailure(fighter, groundAnchor, out float pitch);
            if (failure != null)
            {
                report.Fail(BenchmarkStatus.InvalidLoad, $"{args.View} at tick {latest.Tick}: {failure}");
                return false;
            }
            if (measuring)
            {
                report.CameraVerifiedFrames++;
                report.CameraMaxPitch = Mathf.Max(report.CameraMaxPitch, pitch);
                if (fighter != Entity.Null)
                {
                    // 取相对首帧的最大水平位移，避免把逐帧数值抖动累加成航程。
                    report.FighterMaxDisplacement = Mathf.Max(report.FighterMaxDisplacement,
                        Vector2.Distance(zoom.FocusLocation, initialFighterFocus));
                    report.FighterMoved = report.FighterMaxDisplacement >= 1f;
                }
            }
            return true;
        }

        FramingAuditResult Framing(bool full)
        {
            using var query = bootstrap.ActiveWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<StrategicZoomSingleton>());
            return BenchmarkLayoutAudit.Framing(Camera.main,query.GetSingleton<StrategicZoomSingleton>(),bounds,full);
        }
        string Capture(string name)
        {
            string path = Path.Combine(args.ScreenshotDir,name+".png");
            var image = renderTarget ? new Texture2D(renderTarget.width, renderTarget.height, TextureFormat.RGB24, false)
                : ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                if (renderTarget)
                {
                    var previous = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = renderTarget;
                        image.ReadPixels(new Rect(0, 0, renderTarget.width, renderTarget.height), 0, 0, false);
                    }
                    finally { RenderTexture.active = previous; }
                }
                File.WriteAllBytes(path, image.EncodeToPNG());
                Check(BenchmarkLayoutAudit.ObserverTextVisible(image), name + ": missing or distorted observer text");
            }
            finally { Destroy(image); }
            return path;
        }
        void ReleaseRenderTarget()
        {
            if (previousSettings)
            {
                previousSettings.targetTexture = previousPanelTarget;
                previousSettings.clearColor = previousClearColor;
            }
            if (renderCamera) renderCamera.targetTexture = previousCameraTarget;
            if (renderTarget) { renderTarget.Release(); Destroy(renderTarget); }
            panel = null;
            renderCamera = null;
            previousSettings = null;
            previousPanelTarget = null;
            renderTarget = null;
        }

        void ReleaseCamera()
        {
            if (!cameraActive) return;
            cameraActive = false;
            if (zoom) zoom.EndBenchmarkView();
        }

        void OnDestroy() { ReleaseCamera(); report.DisposeTankCounters(); report.StopStageCapture(); ReleaseRenderTarget(); }

        void Check(bool ok,string reason) { if (!ok) report.Fail(BenchmarkStatus.RuntimeError, reason); }
    }

    // 与观战输入共用选中、追踪、失联释放和 ClearOrbit 避障，不直接写相机变换。
    public sealed partial class StrategicZoomController
    {
        internal void BeginBenchmarkView(Entity fighter, Vector2 point)
        {
            ResetBenchmarkOrbit();
            if (fighter != Entity.Null) Select(fighter, true);
            else
            {
                manualPitch = MinimumPitch;
                SetView(SpectatorView.Near, point);
            }
        }

        void ResetBenchmarkOrbit()
        {
            ClearSelection();
            orbitCenter = null;
            canOrbitBelow = false;
            manualPitch = null;
            yaw = 0;
        }

        internal void EndBenchmarkView()
        {
            ResetBenchmarkOrbit();
            if (isActiveAndEnabled && publishedWorld != null && publishedWorld.IsCreated) Recenter();
        }

        internal string BenchmarkViewFailure(Entity fighter, Vector2 groundAnchor, out float pitch)
        {
            pitch = Mathf.Asin(-transform.forward.y) * Mathf.Rad2Deg;
            if (!isActiveAndEnabled || !spectatorCamera.isActiveAndEnabled || spectatorCamera.orthographic ||
                CurrentView != SpectatorView.Near || !terrainBlob.IsCreated || publishedWorld == null ||
                !publishedWorld.IsCreated || !(pitch > 0))
                return "Near perspective unavailable";
            if (fighter != Entity.Null)
            {
                if (FollowedUnit != fighter || SelectedUnit != fighter || !IsChasing || !TryGetSelection(out var pose) ||
                    focus != (Vector3)pose.Center) return "Fighter follow lost";
            }
            // 允许避障抬升到观战近景环绕的默认俯角。
            else if (FollowedUnit != Entity.Null || SelectedUnit != Entity.Null || orbitCenter.HasValue ||
                     location != groundAnchor || new Vector2(focus.x, focus.z) != groundAnchor || pitch > 17f)
                return "Ground view lost";

            // 避障可能抬高镜头。复核最终机位，包含焦点也落在建筑包围盒内的情形。
            Vector3 eye = transform.position;
            float margin = spectatorCamera.nearClipPlane + .12f;
            ref var terrain = ref terrainBlob.Value;
            var xz = new Unity.Mathematics.float2(eye.x, eye.z);
            float y;
            bool onMap = terrain.HeightField.IsCreated ? terrain.HeightField.TryHeight(xz, out y)
                : MapQuery.TryGetSurfaceHeight(ref terrain, xz, out y);
            if (!onMap || !(eye.y > y + margin) || MapQuery.IsBallisticPathBlocked(ref terrain, focus, eye - focus, 0, 1))
                return "Camera outside terrain or clipped by terrain";
            var segment = new Ray(focus, eye - focus);
            float distance = Vector3.Distance(focus, eye);
            foreach (var pair in structures)
            {
                if (!SpectatorMotion.TryGetPose(publishedWorld.EntityManager, pair.Key, out var building, out _)) continue;
                var box = new Bounds(building.Center, Vector3.one * (pair.Value * 2.5f + 2 * margin));
                if (box.Contains(eye) || (!box.Contains(focus) && box.IntersectRay(segment, out float hit) && hit <= distance))
                    return "Camera clipped by building";
            }
            return null;
        }
    }
}
