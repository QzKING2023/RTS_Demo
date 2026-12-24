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
            public List<string> DaylightSelections = new();
            public List<Observation> Events = new();
        }

        [Serializable]
        sealed class Observation
        {
            public string Name, Match, View, Sha256, Clock;
            public uint Tick, HudTick;
            public int Frame, CameraFrame, Team;
            public int FocusSeat = -1;
            public float Speed, X, Y;
            public bool Paused;
            public string Title, Settings, Alpha, Bravo;
        }

        readonly Report report = new();
        readonly bool single = Array.IndexOf(Environment.GetCommandLineArgs(), "-atlasSingleDuel") >= 0;
        readonly SpectatorBootstrap game;
        readonly string directory;
        readonly WaitForEndOfFrame rendered = new();
        SpectatorHudController hud;
        StrategicZoomController camera;
        Camera view;
        PanelSettings panel;
        RenderTexture display;
        RenderPipeline.StandardRequest request;
        int cameraFrame = -1, automaticFrame = -1;
        bool submitting;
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
                if (display && next == rendered)
                {
                    // 在本帧 UI Toolkit 绘制之前让原摄像机提交战场。窗口正常呈现时由 Unity 自动完成。
                    yield return null;
                    if (automaticFrame < Time.frameCount - 1)
                    {
                        submitting = true;
                        try { RenderPipeline.SubmitRenderRequest(view, request); }
                        catch (Exception e) { report.Error = e.ToString(); break; }
                        finally { submitting = false; }
                    }
                }
                yield return next;
            }
            if (motion != null) motion.Observed -= Observe;
            if (display)
            {
                RenderPipelineManager.endCameraRendering -= Drawn;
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
            // Windows 隐藏窗口可能没有可读的后缓冲区。主相机和原观战面板改用同一张原尺寸纹理。
            report.Width = Screen.width;
            report.Height = Screen.height;
            Require(!view.targetTexture && !panel.targetTexture, "主相机或观战面板已另有输出目标。");
            clearColor = panel.clearColor;
            display = new RenderTexture(report.Width, report.Height, 24, RenderTextureFormat.ARGB32);
            Require(display.Create(), "无法创建实机画面。");
            panel.clearColor = false;
            panel.targetTexture = display;
            view.targetTexture = display;
            request = new RenderPipeline.StandardRequest { destination = display };
            RenderPipelineManager.endCameraRendering += Drawn;
            Debug.Log($"Atlas duel camera + panel {display.width}x{display.height} frame={Time.frameCount} tick={match.Tick}");
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            do
            {
                yield return rendered;
                Require(Time.realtimeSinceStartupAsDouble < deadline,
                    $"未能显示开局。frame={Time.frameCount} tick={match.Tick} hud={hud.Root != null}");
            } while (hud.Root == null || match.Tick < 15);
            yield return rendered;
            if (single)
            {
                Require(match.SeatsPerTeam == 1, "单局战术对照只用于 1v1。");
                Submit("speed-4-btn");
                Require(Time.timeScale == 4, "四倍速没有生效。");
                while (!match.Finished) yield return rendered;
                yield return rendered;
                yield return rendered;
                CheckResult();
                yield break;
            }
            Capture("opening");
            Submit("pause-btn");
            uint paused = match.Tick;
            double resume = Time.realtimeSinceStartupAsDouble + .3;
            do yield return rendered; while (Time.realtimeSinceStartupAsDouble < resume);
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
                       (match.Tick < 600 || Array.Exists(match.Seats, s => s.Mined == 0)))
                    yield return rendered;
                // 首分钟采矿是无干扰开局的检查点。普通实战保留当时的受损和伤亡，不因延误截断后续战果。
                if (match.SeatsPerTeam == 1)
                    Require(Array.TrueForAll(match.Seats, s => s.FirstIncome is > 0 and <= 1800),
                        "单挑仍有席位在第一分钟未获得采矿收入。");
                Capture("mining");
                if (number == 1)
                {
                    Submit("intel-bravo-btn");
                    Submit("view-near-btn");
                    Focus(match.Seats[match.SeatsPerTeam]);
                    // 切换队伍和缩放后，先等 ECS 表现系统刷新单位，再让相机绘制。
                    yield return rendered;
                    yield return rendered;
                    CheckTeam(1, SpectatorView.Near);
                    Capture("bravo");
                    Submit("view-map-btn");
                }
                Submit("intel-all-btn");
                while (!match.Finished && (!Array.Exists(match.Seats, s => s.Team == 0 && s.FirstLoss > 0) ||
                                          !Array.Exists(match.Seats, s => s.Team == 1 && s.FirstLoss > 0)))
                    yield return rendered;
                Require(!match.Finished, "正式终局前未观察到双方战损。");
                Capture("battle");

                // 全知观战时将镜头移向实际受到攻击的核心。只移动镜头，不向对局写入目标。
                DuelMatchRecord.Seat damaged;
                bool tactical = false;
                do
                {
                    while ((damaged = Array.Find(match.Seats, s => s.Health.Count > 1 && s.LiveCores > 0)) == null &&
                           !match.Finished)
                        yield return rendered;
                    Require(!match.Finished, "终局前没有可供复核的核心受击画面。");
                    if (!tactical) Submit("view-tactical-btn");
                    tactical = true;
                    Focus(damaged);
                    yield return rendered;
                    yield return rendered;
                    Require(!match.Finished, "取景时对局已结算。");
                } while (damaged.LiveCores == 0);
                Capture("core", damaged.Index);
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
            Require(first.Winner == match.Winner && first.Tick == match.Tick && first.Shots == match.Shots,
                "重开后实机记录与首局不一致。");
            for (int i = 0; i < match.Seats.Length; i++)
                Require(JsonUtility.ToJson(first.Seats[i]) == JsonUtility.ToJson(match.Seats[i]),
                    $"重开后 S{match.Seats[i].Index + 1} 的账目或核心变化与首局不一致。");
        }

        void StartRecording()
        {
            match = new DuelMatchRecord(Manager, game.ActiveMatch, game.CurrentConfig);
            report.Matches.Add(match);
            report.DaylightSelections.Add($"{game.CurrentConfig.DaylightOverride}/{game.CurrentConfig.SelectedDaylight}");
            lastProgress = Time.realtimeSinceStartupAsDouble;
        }

        void Drawn(ScriptableRenderContext context, Camera drawn)
        {
            if (drawn != view) return;
            cameraFrame = Time.frameCount;
            if (!submitting) automaticFrame = cameraFrame;
        }

        // 前五分钟每十秒记录一次存活车辆的位置与最近开火时刻，供赛后对照。
        void LogOpening()
        {
            using var query = Manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose),
                typeof(UnitSeatTeam), typeof(SimId), typeof(Health), typeof(WeaponState));
            using var units = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var entity in units)
            {
                var type = Manager.GetComponentData<UnitIdentity>(entity).UnitId;
                if (type is not (111 or 113 or 123 or 124) || Manager.GetComponentData<Health>(entity).Current <= 0)
                    continue;
                var pose = Manager.GetComponentData<UnitPose>(entity).Position;
                var weapon = Manager.GetComponentData<WeaponState>(entity);
                var seat = Manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex;
                var id = Manager.GetComponentData<SimId>(entity).Value;
                Debug.Log(FormattableString.Invariant($"Fjord tick={match.Tick} seat={seat} unit={type} id={id} x={pose.x:F1} z={pose.y:F1} lastFire={weapon.LastFireTick}"));
            }
        }

        void Observe()
        {
            try
            {
                uint before = match.Tick;
                match.Observe();
                if (before == match.Tick) return;
                if (single && match.Tick <= 9000 && match.Tick % 300 == 0) LogOpening();
                lastProgress = Time.realtimeSinceStartupAsDouble;
                if (match.Tick == 1 || match.Tick % 3000 == 0 || match.Finished)
                {
                    // 若验证窗口先结束，仍可从播放器日志确认最后观察到的战况。只有正式结算才有胜方。
                    var summary = Array.ConvertAll(match.Seats, seat =>
                    {
                        uint fired = 0;
                        foreach (var attack in seat.CoreAttacks) fired += attack.Fires;
                        return $"S{seat.Index + 1} hp={seat.Health[^1].Health} built={seat.Built} " +
                               $"lost={seat.Lost} focusedFire={fired} experimental={seat.ExperimentalBuilt}";
                    });
                    Debug.Log($"Atlas duel {match.Match} frame={Time.frameCount} tick={match.Tick} " +
                              $"winner={match.Winner} " + string.Join(" | ", summary));
                }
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
                    snapshot.ObserverTeam == team, "实际队伍视角或战略缩放不符。");
            for (int i = 0; i < MatchLaunchConfig.SeatCount; i++)
                Require(snapshot.Seats[i].Enabled == (i / 4 == team && i % 4 < match.SeatsPerTeam),
                    $"队伍视角下 S{i + 1} 的可见性不符。");
        }

        void CheckRestart()
        {
            match.CheckOpening(report.Matches[0]);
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
            foreach (var seat in match.Seats)
            {
                var actual = hud.LatestSnapshot.Seats[seat.Index];
                Require(actual.Enabled && actual.TeamIndex == seat.Team && actual.LiveCores == seat.LiveCores &&
                        actual.EliminationTick == seat.Eliminated && actual.Ledger.UnitsBuilt == seat.Built &&
                        actual.Ledger.Lost == seat.Lost && actual.Ledger.Killed == seat.Killed &&
                        actual.Ledger.TotalDamageDealt == seat.Damage, $"结算页 S{seat.Index + 1} 与逐刻账目不符。");
            }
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
                Name = name, Match = match.Match, Tick = match.Tick, Frame = Time.frameCount, CameraFrame = cameraFrame,
                Team = Playback.ObserverTeamIndex, Speed = Playback.Speed, Paused = Playback.IsPaused,
                View = camera.CurrentView.ToString()
            };
            report.Events.Add(entry);
            return entry;
        }

        string Label(string name) => Root.Q<Label>(name).text;
        void Capture(string name, int focusSeat = -1)
        {
            if (!match.Finished)
                Require(Root.Q("victory-banner").resolvedStyle.display == DisplayStyle.None, "未决时出现结算页。");
            string file = $"{report.Matches.Count}-{name}.png";
            var frame = Mark(file);
            frame.FocusSeat = focusSeat;
            // 观战界面的 Update 先于本帧模拟推进。保留两者原值，不补帧、不暂停对齐。
            frame.HudTick = hud.LatestSnapshot.Tick;
            frame.Clock = Label("match-clock");
            Require(hud.LatestSnapshot.Match == game.ActiveMatch && frame.HudTick <= frame.Tick &&
                    frame.Clock == SpectatorFormatters.FormatClock(hud.LatestSnapshot.MatchTimeSeconds),
                "界面时间与实际采样不符。");
            if (name == "victory")
            {
                frame.Title = Label("victory-title");
                frame.Settings = Label("victory-settings");
                frame.Alpha = Label("victory-alpha");
                frame.Bravo = Label("victory-bravo");
            }
            Require(Screen.width == report.Width && Screen.height == report.Height, "截图尺寸发生变化。");
            Require(frame.CameraFrame == frame.Frame, "当前画面没有主相机的渲染回调。");
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                // 等 UI Toolkit 和战场都已渲染完毕，读取播放器本帧的显示缓冲区。
                RenderTexture.active = display;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0, false);
                // 面板可能单独更新。只看顶栏会漏掉隐藏窗口没有绘制战场的情况。
                int blank = 0;
                for (int y = 5; y < 15; y++)
                for (int x = 5; x < 15; x++)
                    if (image.GetPixel(image.width * x / 20, image.height * y / 20).maxColorComponent < .02f) blank++;
                Require(blank < 20, "战场中央没有正常绘制。");
                var png = image.EncodeToPNG();
                Save(file, png);
                using var sha = SHA256.Create();
                frame.Sha256 = BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "");
                Debug.Log($"Atlas duel {report.Build} {match.Seed} {match.Match} tick={match.Tick} {file} " +
                    $"hudTick={frame.HudTick} clock={frame.Clock}");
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
