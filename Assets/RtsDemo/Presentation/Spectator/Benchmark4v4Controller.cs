using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation
{
    public sealed class Benchmark4v4Controller : MonoBehaviour
    {
        BenchmarkArguments args;
        readonly BenchmarkReportData report = new();
        readonly List<double> frames = new(), ecs = new();
        SpectatorBootstrap bootstrap;
        SpectatorHudController hud;
        StrategicZoomController zoom;
        FixedStepSimulationSystemGroup group;
        ClashTickRecorderSystem recorder;
        ClashTickSample latest;
        uint alpha, bravo, fire;
        bool measuring;
        long count, mobileSum;
        Bounds bounds;
        RenderTexture renderTarget, previousCameraTarget, previousPanelTarget;
        Camera renderCamera;
        PanelRenderer panel;
        PanelSettings previousSettings;
        bool previousClearColor;
        MatchState State => bootstrap.ActiveWorld.EntityManager.GetComponentData<MatchState>(bootstrap.ActiveMatch);
        bool Ready => latest.LiveMobileUnits >= args.TargetUnits && latest.LiveSeats == 8 && latest.MobileFactionMask == 7 &&
            latest.TickPeakInFlightProjectiles > 0 && alpha > 0 && bravo > 0 && latest.Tick-alpha < 30 && latest.Tick-bravo < 30;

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
                Application.Quit(2);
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
                catch (Exception e) { report.FailureReasons.Add(e.ToString()); break; }
                yield return step;
                if (step is WaitForEndOfFrame && renderTarget)
                {
                    // Select the display explicitly: a null destination can resolve to the main camera target.
                    renderCamera.targetTexture = null;
                    try { Graphics.Blit(renderTarget, (RenderTexture)null); }
                    catch (Exception e) { report.FailureReasons.Add(e.ToString()); break; }
                    finally { renderCamera.targetTexture = renderTarget; }
                }
            }
            ReleaseRenderTarget();
            recorder?.Unbind();
            report.Passed = report.FailureReasons.Count == 0;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(args.ReportPath));
                File.WriteAllText(args.ReportPath, JsonUtility.ToJson(report, true));
            }
            catch (Exception e) { UnityEngine.Debug.LogException(e); report.Passed = false; }
            Application.Quit(report.Passed ? 0 : 1);
        }

        void Record(ClashTickSample sample)
        {
            latest = sample;
            if (sample.DamageDealtByTeam.x > 0) alpha = sample.Tick;
            if (sample.DamageDealtByTeam.y > 0) bravo = sample.Tick;
            if (sample.ShotsFired > 0) fire = sample.Tick;
            if (!measuring) return;
            count++;
            mobileSum += sample.LiveMobileUnits;
            report.MinLiveMobileUnits = Math.Min(report.MinLiveMobileUnits, sample.LiveMobileUnits);
            report.MaxLiveMobileUnits = Math.Max(report.MaxLiveMobileUnits, sample.LiveMobileUnits);
            report.MaxStructures = Math.Max(report.MaxStructures, sample.LiveStructures);
            report.MaxWreckage = Math.Max(report.MaxWreckage, sample.WreckageCount);
            report.PeakInFlightProjectiles = Math.Max(report.PeakInFlightProjectiles, sample.TickPeakInFlightProjectiles);
            report.TwoSidedCombatSustained &= sample.LiveSeats == 8 && sample.MobileFactionMask == 7 &&
                sample.Tick-alpha < 150 && sample.Tick-bravo < 150 && sample.Tick-fire < 150;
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
            Directory.CreateDirectory(args.ScreenshotDir);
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
            bootstrap.LaunchMatch(MatchLaunchConfig.CreateDefault(4,MapPreset.TwinStraits,args.Seed));
            zoom = Camera.main.GetComponent<StrategicZoomController>();
            // ConfigureCameraBounds centers the camera on a battlefield whose minimum is the origin.
            bounds = new Bounds(zoom.FocusPoint, 2 * zoom.FocusPoint);
            zoom.InputBlocked = true;
            zoom.SetZoom(StrategicZoomMath.MaxZoom);
            var world = bootstrap.ActiveWorld;
            group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            recorder = world.GetOrCreateSystemManaged<ClashTickRecorderSystem>();
            recorder.Bind(bootstrap.ActiveMatch, Record);
            group.AddSystemToUpdateList(recorder);
            group.SortSystems();
            var timer = Stopwatch.StartNew();
            var endFrame = new WaitForEndOfFrame();
            yield return endFrame;
            while (!Ready)
            {
                if (State.Finished || timer.Elapsed.TotalSeconds >= args.TimeoutSeconds) throw new TimeoutException("Clash trigger not reached");
                Advance(true);
                if (!Ready) yield return endFrame;
            }
            Time.timeScale = 1;
            yield return endFrame;
            yield return endFrame;
            report.WindowStartTick = latest.Tick;
            report.LiveSeatsAtEntry = latest.LiveSeats;
            report.MobileFactionMaskAtEntry = latest.MobileFactionMask;
            report.MinLiveMobileUnits = latest.LiveMobileUnits;
            report.TwoSidedCombatSustained = true;
            measuring = true;
            timer.Restart();
            double previous = 0, ecsSum = 0;
            bool fullCaptured = false;
            report.CloseupScreenshot = Capture("closeup");
            report.CloseupLayout = BenchmarkLayoutAudit.Layout(hud);
            report.CloseupFraming = Framing(false);
            while (previous < args.DurationSeconds)
            {
                yield return endFrame;
                double now = timer.Elapsed.TotalSeconds;
                frames.Add((now-previous)*1000);
                previous = now;
                double ms = hud.LatestSnapshot.Performance.SimEcsMs;
                ecs.Add(ms);
                ecsSum += ms;
                if (!fullCaptured && zoom.ZoomPercent == StrategicZoomMath.MinZoom)
                {
                    report.FullmapScreenshot = Capture("fullmap");
                    report.FullmapLayout = BenchmarkLayoutAudit.Layout(hud);
                    report.FullmapFraming = Framing(true);
                    fullCaptured = true;
                }
                float progress = Mathf.Clamp01((float)(now/args.DurationSeconds)/.8f);
                zoom.SetZoom(progress == 1 ? StrategicZoomMath.MinZoom : Mathf.SmoothStep(StrategicZoomMath.MaxZoom,StrategicZoomMath.MinZoom,progress));
            }
            measuring = false;
            report.WindowEndTick = latest.Tick;
            report.WallElapsedSeconds = previous;
            report.SimElapsedSeconds = (latest.Tick-report.WindowStartTick)/(double)MatchState.TickRate;
            report.ClockDriftSeconds = report.SimElapsedSeconds-previous;
            report.AvgLiveMobileUnits = count == 0 ? 0 : mobileSum/(double)count;
            report.Frames = FrameTimingSummary.From(frames);
            report.AvgSimEcsMs = ecsSum/ecs.Count;
            report.P95SimEcsMs = FrameTimingSummary.From(ecs).P95Ms;
            Check(count > 0 && report.MinLiveMobileUnits >= args.TargetUnits, "Mobile population");
            Check(report.Frames.PercentWithinBudget >= 95 && report.Frames.P95Ms <= 33.3, "Frame budget");
            Check(Math.Abs(report.ClockDriftSeconds) <= 1.5, "Clock drift");
            Check(report.TwoSidedCombatSustained && report.PeakInFlightProjectiles > 0, "Combat continuity");
            Check(report.CloseupLayout.Passed && report.FullmapLayout?.Passed == true, "HUD layout");
            Check(report.CloseupFraming.Passed && report.FullmapFraming?.Passed == true, "Camera framing");
            recorder.Unbind();
            timer.Restart();
            while (!State.Finished && State.Tick < 36000 && timer.Elapsed.TotalSeconds < args.TimeoutSeconds)
            { Advance(false); yield return endFrame; }
            if (!State.Finished) { Check(false,"Assassination timed out"); yield break; }
            int winner = State.WinningTeam;
            bool survivingCore = false, opponentsEliminated = true;
            foreach (var seat in world.EntityManager.GetBuffer<SeatState>(bootstrap.ActiveMatch,true))
                if (seat.TeamIndex == winner) survivingCore |= seat.LiveCores > 0;
                else opponentsEliminated &= seat.LiveCores == 0 && seat.EliminationTick > 0;
            Check(survivingCore && opponentsEliminated,"Assassination outcome");
            yield return endFrame;
            yield return endFrame;
            report.VictoryBannerAudit = BenchmarkLayoutAudit.Layout(hud,true);
            Capture("victory");
            Check(report.VictoryBannerAudit.Passed,"Victory banner");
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

        void OnDestroy() => ReleaseRenderTarget();

        void Check(bool ok,string reason) { if (!ok) report.FailureReasons.Add(reason); }
    }
}
