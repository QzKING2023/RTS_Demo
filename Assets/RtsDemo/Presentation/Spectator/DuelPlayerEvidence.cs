using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation
{
    // 只由显式 -atlasDuelEvidence 启动。比赛照常由 Unity 的固定步长循环推进。
    internal sealed class DuelPlayerEvidence
    {
        [Serializable]
        sealed class Report
        {
            public string Commit, Build, UnityVersion, Platform, Graphics, Status = "Error", Error;
            public bool Development;
            public int ProcessId, Width, Height;
            public uint DraftSeed;
            public List<DuelMatchRecord> Matches = new();
            public List<Observation> Events = new();
        }

        [Serializable]
        sealed class Observation
        {
            public string Name, Match, View, Sha256;
            public uint Tick;
            public int Frame, Team;
            public float Speed, X, Y;
            public bool Paused;
            public string Title, Settings, Alpha, Bravo;
        }

        readonly Report report = new();
        readonly SpectatorBootstrap game;
        readonly string directory;
        readonly WaitForEndOfFrame rendered = new();
        SpectatorHudController hud;
        StrategicZoomController camera;
        Camera view;
        PanelSettings panel;
        RenderTexture display;
        bool clearColor;
        UnitMotionSystem motion;
        DuelMatchRecord match;
        Exception observationError;
        bool ownsDirectory;
        double lastProgress;
        SpectatorPlaybackState Playback => game.PlaybackState;
        VisualElement Root => hud.Root;
        EntityManager Manager => game.ActiveWorld.EntityManager;

        public DuelPlayerEvidence(SpectatorBootstrap game, string directory)
        {
            this.game = game;
            this.directory = directory;
        }

        public IEnumerator Run()
        {
            var steps = Steps();
            while (true)
            {
                object next;
                try
                {
                    if (display && Application.isFocused)
                    {
                        view.targetTexture = null;
                        try { Graphics.Blit(display, (RenderTexture)null); }
                        finally { view.targetTexture = display; }
                    }
                    if (observationError != null) throw observationError;
                    if (match != null && !match.Finished && match.Tick == DuelMatchRecord.Limit)
                    {
                        report.Status = "Unresolved";
                        throw new InvalidOperationException($"第 {match.Tick} 刻仍未决。");
                    }
                    if (match != null && Time.realtimeSinceStartupAsDouble - lastProgress > 120)
                        throw new TimeoutException("连续两分钟未观察到新模拟刻。");
                    if (!steps.MoveNext())
                    {
                        report.Status = "Completed";
                        break;
                    }
                    next = steps.Current;
                }
                catch (Exception e) { report.Error = e.ToString(); break; }
                yield return next;
            }
            if (motion != null) motion.Observed -= Observe;
            if (display)
            {
                view.targetTexture = null;
                panel.targetTexture = null;
                panel.clearColor = clearColor;
                display.Release();
                UnityEngine.Object.Destroy(display);
            }
            int exit = report.Status == "Completed" ? 0 : report.Status == "Unresolved" ? 3 : 2;
            try
            {
                if (ownsDirectory)
                    Save("report.json", System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(report, true)));
            }
            catch (Exception e) { Debug.LogException(e); exit = 2; }
            if (report.Error != null) Debug.LogError(report.Error);
            Application.Quit(exit);
        }

        IEnumerator Steps()
        {
            Require(!Directory.Exists(directory) && !File.Exists(directory), "输出目录已存在。");
            Directory.CreateDirectory(directory);
            ownsDirectory = true;
            report.Platform = Application.platform.ToString();
            report.Development = Debug.isDebugBuild;
            report.Graphics = SystemInfo.graphicsDeviceType.ToString();
            report.Build = Application.buildGUID;
            report.UnityVersion = Application.unityVersion;
            using (var process = System.Diagnostics.Process.GetCurrentProcess()) report.ProcessId = process.Id;
            Require(Application.platform == RuntimePlatform.WindowsPlayer && !Application.isBatchMode &&
                    IntPtr.Size == 8 && !report.Development && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null,
                "请使用普通渲染的非开发版 Windows x64 独立包。");
            report.Commit = File.ReadAllText(Path.Combine(Application.dataPath, "revision.txt")).Trim();
            Require(report.Commit.Length == 40, "缺少构建提交号。");
            Application.runInBackground = true;
            motion = game.ActiveWorld.GetExistingSystemManaged<UnitMotionSystem>();
            motion.Observed += Observe;
            StartRecording();
            yield return null;
            hud = UnityEngine.Object.FindAnyObjectByType<SpectatorHudController>();
            view = Camera.main;
            camera = view.GetComponent<StrategicZoomController>();
            panel = hud.GetComponent<PanelRenderer>().panelSettings;
            // Windows 隐藏窗口可能没有可读的后缓冲区。主相机和原观战面板仍在各自正常的渲染阶段绘制。
            report.Width = Screen.width;
            report.Height = Screen.height;
            Require(!view.targetTexture && !panel.targetTexture, "主相机或观战面板已另有输出目标。");
            clearColor = panel.clearColor;
            display = new RenderTexture(report.Width, report.Height, 24, RenderTextureFormat.ARGB32);
            Require(display.Create(), "无法创建实机画面。");
            panel.clearColor = false;
            panel.targetTexture = display;
            view.targetTexture = display;
            int began = 0, ended = 0;
            void Begin(ScriptableRenderContext _, Camera c) { if (c == view) began++; }
            void End(ScriptableRenderContext _, Camera c) { if (c == view) ended++; }
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            Debug.Log($"Atlas duel camera + panel {display.width}x{display.height} frame={Time.frameCount} tick={match.Tick}");
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            do
            {
                yield return rendered;
                Require(Time.realtimeSinceStartupAsDouble < deadline,
                    $"未能显示开局。frame={Time.frameCount} tick={match.Tick} hud={hud.Root != null}");
            } while (hud.Root == null || match.Tick < 15);
            yield return rendered;
            Capture("opening");
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-inspectDuelCamera") >= 0)
            {
                Debug.Log($"Duel render before: camera={view.enabled} frame={Time.frameCount} began={began} ended={ended} pipeline={RenderPipelineManager.currentPipeline}");
                yield return null;
                RenderPipeline.SubmitRenderRequest(view, new RenderPipeline.StandardRequest { destination = display });
                Debug.Log($"Duel render request: frame={Time.frameCount} began={began} ended={ended} pipeline={RenderPipelineManager.currentPipeline}");
                yield return rendered;
                Capture("requested");
                Debug.Log($"Duel render after: frame={Time.frameCount} began={began} ended={ended} pipeline={RenderPipelineManager.currentPipeline}");
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= End;
                throw new InvalidOperationException("本次仅比较同一主相机提交渲染请求前后的实际画面。观察结束，不计胜负。");
            }
            Submit("pause-btn");
            uint paused = match.Tick;
            yield return new WaitForSecondsRealtime(.3f);
            yield return rendered;
            Require(Playback.IsPaused && Time.timeScale == 0 && paused == match.Tick, "暂停时模拟仍在推进。");
            Capture("paused");
            Submit("pause-btn");
            while (match.Tick == paused) yield return rendered;
            Require(!Playback.IsPaused && Time.timeScale == 1, "常速恢复失败。");
            Submit("speed-4-btn");
            Require(Time.timeScale == 4, "四倍速没有生效。");
            Submit("intel-alpha-btn");
            Submit("view-tactical-btn");
            Focus(match.Seats[0]);
            yield return rendered;
            CheckTeam(0, SpectatorView.Tactical);

            for (int number = 1; number <= 2; number++)
            {
                while (!match.Finished && match.Tick < 1800 &&
                       (match.Tick < 600 || match.Seats[0].Mined == 0 || match.Seats[1].Mined == 0))
                    yield return rendered;
                Require(match.Seats[0].Mined > 0 && match.Seats[1].Mined > 0, "未观察到双方采矿收入。");
                Capture("mining");
                if (number == 1)
                {
                    Submit("intel-bravo-btn");
                    Submit("view-near-btn");
                    Focus(match.Seats[1]);
                    yield return rendered;
                    CheckTeam(1, SpectatorView.Near);
                    Capture("bravo");
                    Submit("view-map-btn");
                }
                Submit("intel-all-btn");
                while (!match.Finished && (match.Seats[0].FirstLoss == 0 || match.Seats[1].FirstLoss == 0))
                    yield return rendered;
                Capture("battle");

                // 全知观战时将镜头移向实际受到攻击的核心。只移动镜头，不向对局写入目标。
                while (!match.Finished && match.Seats[0].Health.Count == 1 && match.Seats[1].Health.Count == 1)
                    yield return rendered;
                if (!match.Finished)
                {
                    Submit("view-tactical-btn");
                    Focus(match.Seats[0].Health.Count > 1 ? match.Seats[0] : match.Seats[1]);
                    yield return rendered;
                    if (!match.Finished) Capture("core");
                }
                Submit("intel-bravo-btn");
                while (!match.Finished) yield return rendered;
                yield return rendered;
                yield return rendered;
                CheckResult();
                Capture("victory");
                if (number == 2) break;

                Submit("pause-btn");
                Submit("victory-config-btn");
                yield return rendered;
                Submit("seed-random-btn");
                yield return rendered;
                report.DraftSeed = hud.GetDraftConfig().Seed;
                Require(report.DraftSeed != match.Seed && hud.IsMatchmakerOpen, "设置草稿未更改。");
                Capture("draft");
                Submit("modal-close-btn");
                yield return rendered;
                Require(!hud.IsMatchmakerOpen && Playback.IsPaused, "未能在暂停时取消设置。");
                var previous = game.ActiveMatch;
                motion.Observed -= Observe;
                Submit("victory-rematch-btn");
                Require(!Manager.Exists(previous) && previous != game.ActiveMatch, "原对局未被替换。");
                StartRecording();
                motion.Observed += Observe;
                CheckRestart();
                yield return rendered;
                yield return rendered;
                Capture("opening");
            }
            var first = report.Matches[0];
            Require(first.Winner == match.Winner && first.Tick == match.Tick && first.Shots == match.Shots &&
                    first.Seed == match.Seed && first.Coordinates == match.Coordinates &&
                    JsonUtility.ToJson(first.Seats[0]) == JsonUtility.ToJson(match.Seats[0]) &&
                    JsonUtility.ToJson(first.Seats[1]) == JsonUtility.ToJson(match.Seats[1]),
                "重开后实机记录与首局不一致。");
        }

        void StartRecording()
        {
            match = new DuelMatchRecord(Manager, game.ActiveMatch, game.CurrentConfig);
            report.Matches.Add(match);
            lastProgress = Time.realtimeSinceStartupAsDouble;
        }

        void Observe()
        {
            try
            {
                uint before = match.Tick;
                match.Observe();
                if (before == match.Tick) return;
                lastProgress = Time.realtimeSinceStartupAsDouble;
                if (match.Tick is 1 or 15 or 60 || match.Tick % 3000 == 0)
                    Debug.Log($"Atlas duel {match.Match} frame={Time.frameCount} tick={match.Tick} " +
                        $"splashDone={SplashScreen.isFinished} hud={hud && hud.Root != null} display={display != null}");
            }
            catch (Exception e) { observationError ??= e; }
        }

        void Focus(DuelMatchRecord.Seat seat)
        {
            var p = Manager.GetComponentData<UnitPose>(seat.Core).Position;
            camera.FocusWorldPosition(new Vector2(p.x, p.y));
        }

        void CheckTeam(int team, SpectatorView view)
        {
            var snapshot = hud.LatestSnapshot;
            Require(Playback.ObserverTeamIndex == team && camera.CurrentView == view &&
                    snapshot.ObserverTeam == team && snapshot.Seats[team * 4].Enabled &&
                    !snapshot.Seats[(1 - team) * 4].Enabled, "实际队伍视角或战略缩放不符。");
        }

        void CheckRestart()
        {
            CheckTeam(1, SpectatorView.FullMap);
            Require(Playback.Speed == 4 && Time.timeScale == 4 && !Playback.IsPaused &&
                    !hud.IsMatchmakerOpen && !hud.IsAnalyticsDrawerOpen && camera.SelectedUnit == Entity.Null &&
                    camera.FollowedUnit == Entity.Null && hud.LatestSnapshot.Match == game.ActiveMatch &&
                    !hud.LatestSnapshot.Finished && hud.LatestSnapshot.Tick == 0 &&
                    hud.AnalyticsState.Entries.Count == 0 && hud.TimeSeries.Count == 1 &&
                    hud.TimeSeries.GetSample(0).Tick == 0 && Label("match-clock") == "00:00" &&
                    Label("victory-title") == "" && Label("victory-alpha") == "" &&
                    Label("victory-bravo") == "" && Label("victory-settings") == "", "重开时发现上局状态残留。");
            Mark("restart");
        }

        void CheckResult()
        {
            Require(match.Winner is 0 or 1 && hud.LatestSnapshot.HasWinner && hud.LatestSnapshot.Tick == match.Tick &&
                    hud.LatestSnapshot.WinningTeam == match.Winner && hud.IsAnalyticsDrawerOpen &&
                    Root.Q("victory-banner").resolvedStyle.display == DisplayStyle.Flex, "未显示正式胜负和战报。");
            var winner = match.Seats[match.Winner];
            var loser = match.Seats[1 - match.Winner];
            Require(winner.LiveCores == 1 && winner.Eliminated == 0 && winner.Health[^1].Health > 0 &&
                    loser.LiveCores == 0 && loser.Eliminated == match.Tick && loser.Health[^1].Health == 0 &&
                    Manager.HasComponent<Wreckage>(loser.Core), "最后一座指挥核心被毁与席位出局不符。");
            foreach (string name in new[] { "victory-title", "victory-settings", "victory-alpha", "victory-bravo",
                         "victory-rematch-btn", "victory-config-btn" })
            {
                var text = Root.Q<TextElement>(name);
                Require(!text.isElided && text.visible && !string.IsNullOrEmpty(text.text) &&
                        Root.worldBound.Contains(text.worldBound.min) && Root.worldBound.Contains(text.worldBound.max),
                    $"结算内容不可见或被截断。{name}");
            }
            Pick("victory-rematch-btn");
        }

        Button Pick(string name)
        {
            var button = Root.Q<Button>(name);
            Require(button != null && button.enabledInHierarchy && button.visible &&
                    button.panel.Pick(button.worldBound.center) == button, $"无法在面板上拾取按钮。{name}");
            return button;
        }

        void Submit(string name)
        {
            var button = Pick(name);
            var center = button.worldBound.center;
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
            var action = Mark(name);
            action.X = center.x;
            action.Y = center.y;
        }

        Observation Mark(string name)
        {
            var entry = new Observation
            {
                Name = name, Match = match.Match, Tick = match.Tick, Frame = Time.frameCount,
                Team = Playback.ObserverTeamIndex, Speed = Playback.Speed, Paused = Playback.IsPaused,
                View = camera.CurrentView.ToString()
            };
            report.Events.Add(entry);
            return entry;
        }

        string Label(string name) => Root.Q<Label>(name).text;
        void Capture(string name)
        {
            if (!match.Finished)
                Require(Root.Q("victory-banner").resolvedStyle.display == DisplayStyle.None, "未决时出现结算页。");
            string file = $"{report.Matches.Count}-{name}.png";
            var frame = Mark(file);
            if (name == "victory")
            {
                frame.Title = Label("victory-title");
                frame.Settings = Label("victory-settings");
                frame.Alpha = Label("victory-alpha");
                frame.Bravo = Label("victory-bravo");
            }
            Require(Screen.width == report.Width && Screen.height == report.Height, "截图尺寸发生变化。");
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                // 等 UI Toolkit 和战场都已渲染完毕，读取播放器本帧的显示缓冲区。
                RenderTexture.active = display;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0, false);
                var first = image.GetPixel(0, 0);
                bool hasContent = false;
                for (int y = 20; y < image.height && !hasContent; y += 40)
                for (int x = 20; x < image.width; x += 40)
                    if (image.GetPixel(x, y) != first) { hasContent = true; break; }
                Require(hasContent, "末帧没有渲染内容。");
                var png = image.EncodeToPNG();
                Save(file, png);
                using var sha = SHA256.Create();
                frame.Sha256 = BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "");
                Debug.Log($"Atlas duel {report.Build} {match.Seed} {match.Match} tick={match.Tick} {file}");
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.Destroy(image);
            }
        }

        void Save(string file, byte[] bytes)
        {
            using var stream = File.Open(Path.Combine(directory, file), FileMode.CreateNew);
            stream.Write(bytes, 0, bytes.Length);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
