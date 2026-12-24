// 由 build-windows.ps1 -Film 临时编入观战程序集。只在全知视角取景，沿用正式模拟与胜负判定。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RtsDemo.Core;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Process = System.Diagnostics.Process;

namespace RtsDemo.Presentation
{
    internal sealed class AtlasFilm
    {
        const int Width = 1920, Height = 1080, Fps = 30;
        readonly SpectatorBootstrap game;
        readonly string folder;
        readonly WaitForEndOfFrame rendered = new();
        EntityManager Manager => game.ActiveWorld.EntityManager;
        MatchState State => Manager.GetComponentData<MatchState>(game.ActiveMatch);
        Camera view;
        RenderTexture target;
        PanelSettings panel;
        Texture2D frame;
        Process encoder;
        Stream input;
        byte[] pixels;
        bool manual, previousClear;
        int automaticFrame = -1, lastDraw = -1;
        StrategicZoomController lens;
        StreamWriter track;
        int frames;
        readonly Director director = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-atlasFilm");
            if (i < 0) return;
            var host = UnityEngine.Object.FindAnyObjectByType<SpectatorBootstrap>();
            if (!host || i + 1 >= args.Length || Array.IndexOf(args, "-atlasDuelEvidence") >= 0 ||
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RTS_SPEC_RUN")))
            {
                Debug.LogError("录像入口需要受管的普通观战场景。");
                Application.Quit(2);
                return;
            }
            var film = new AtlasFilm(host, args[i + 1]);
            host.StartCoroutine(film.Run());
        }

        AtlasFilm(SpectatorBootstrap host, string directory)
        {
            game = host;
            folder = directory;
        }

        IEnumerator Run()
        {
            var take = Capture();
            int exit = 2;
            while (true)
            {
                object next;
                try
                {
                    if (!take.MoveNext()) { exit = 0; break; }
                    next = take.Current;
                }
                catch (Exception error) { Debug.LogException(error); break; }
                yield return next;
            }
            try
            {
                RenderPipelineManager.endCameraRendering -= Drawn;
                if (view) view.targetTexture = null;
                if (panel) { panel.targetTexture = null; panel.clearColor = previousClear; }
                if (target) target.Release();
                track?.Dispose();
                input?.Dispose();
                if (encoder != null)
                {
                    if (!encoder.WaitForExit(20000) || encoder.ExitCode != 0) exit = 2;
                    encoder.Dispose();
                }
            }
            catch (Exception error) { Debug.LogException(error); exit = 2; }
            Application.Quit(exit);
        }

        void Drawn(ScriptableRenderContext context, Camera cam)
        {
            if (cam != view) return;
            lastDraw = Time.frameCount;
            if (!manual) automaticFrame = lastDraw;
        }

        IEnumerator Capture()
        {
            if (Debug.isDebugBuild || !Path.IsPathFullyQualified(folder) || !Directory.Exists(folder) ||
                game.PlaybackState.ObserverTeamIndex != -1 || State.Tick != 0)
                throw new InvalidOperationException("录像需要未开始的全知普通对局。");
            // 用原有战报构造器只核对第零刻配置，不安装逐刻取证回调。
            var opening = new DuelMatchRecord(Manager, game.ActiveMatch, game.CurrentConfig);
            File.WriteAllText(Path.Combine(folder, "opening.json"), JsonUtility.ToJson(opening, true));
            var config = game.CurrentConfig;
            File.WriteAllText(Path.Combine(folder, "daylight.txt"),
                $"Selected={config.SelectedDaylight}\nOverride={config.DaylightOverride}\n");
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.captureFramerate = Fps;
            game.PlaybackState.IsPaused = true;
            game.PlaybackState.ApplyTimeScale();
            yield return null;
            var hud = UnityEngine.Object.FindAnyObjectByType<SpectatorHudController>();
            view = Camera.main;
            lens = view.GetComponent<StrategicZoomController>();
            panel = hud.GetComponent<PanelRenderer>().panelSettings;
            previousClear = panel.clearColor;
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            if (!target.Create()) throw new InvalidOperationException("无法创建观战画面。");
            panel.clearColor = false;
            panel.targetTexture = target;
            view.targetTexture = target;
            var request = new RenderPipeline.StandardRequest { destination = target };
            RenderPipelineManager.endCameraRendering += Drawn;
            lens.SetView(SpectatorView.FullMap);
            BeginMovie();
            int warm = 0, victoryFrames = 0;
            int speed = opening.SeatsPerTeam == 1 ? 1 : 2;
            double begin = Time.realtimeSinceStartupAsDouble;
            double progress = begin;
            uint lastTick = 0;
            int seconds = int.Parse(Environment.GetEnvironmentVariable("RTS_FILM_SECONDS"), CultureInfo.InvariantCulture);
            while (true)
            {
                yield return null;
                // 沿用 DuelPlayerEvidence 的取景顺序。隐藏窗口可能不提交主相机，面板仍由 UI Toolkit 绘制。
                if (automaticFrame < Time.frameCount - 1)
                {
                    manual = true;
                    try { RenderPipeline.SubmitRenderRequest(view, request); }
                    finally { manual = false; }
                }
                yield return rendered;
                var state = State;
                if (state.Tick != lastTick)
                {
                    lastTick = state.Tick;
                    progress = Time.realtimeSinceStartupAsDouble;
                }
                if (Time.realtimeSinceStartupAsDouble - progress > 90 ||
                    (frames == 0 && Time.realtimeSinceStartupAsDouble - begin > 45))
                    throw new TimeoutException("未能取得有效的新画面、比赛进度或结算页。");
                if (Time.realtimeSinceStartupAsDouble - begin > seconds || (!state.Finished && state.Tick >= DuelMatchRecord.Limit))
                    throw new TimeoutException($"录像时间已到，第 {state.Tick} 刻未决。");
                if (warm < 6 || hud.Root == null)
                {
                    if (++warm >= 6 && hud.Root != null)
                    {
                        hud.LockBenchmarkInput();
                        hud.SetPlaybackSpeed(speed);
                    }
                    continue;
                }
                if (game.PlaybackState.ObserverTeamIndex != -1) throw new InvalidOperationException("全知视角已切换。");
                if (lastDraw != Time.frameCount)
                {
                    // 窗口可见状态改变时丢弃未绘制的帧，下一帧重新主动提交。
                    automaticFrame = -1;
                    continue;
                }
                WriteFrame(state);
                if (frames % 300 == 0)
                {
                    track.Flush();
                    Debug.Log($"Film frame={frames} tick={state.Tick} shots={state.NextShotId} focus={director.Kind}");
                }
                if (state.Finished)
                {
                    if (hud.LatestSnapshot.HasWinner && hud.LatestSnapshot.Tick == state.Tick &&
                        hud.LatestSnapshot.WinningTeam == state.WinningTeam && hud.IsAnalyticsDrawerOpen &&
                        hud.Root.Q("victory-banner")?.resolvedStyle.display == DisplayStyle.Flex)
                    {
                        if (++victoryFrames >= 5 * Fps)
                        {
                            var receipt = new Result { tick = state.Tick, winner = state.WinningTeam, shots = state.NextShotId,
                                frames = frames, speed = speed, seed = opening.Seed, seats = opening.SeatsPerTeam,
                                map = opening.Map, build = Application.buildGUID, tableFrames = victoryFrames };
                            File.WriteAllText(Path.Combine(folder, "finish.json"), JsonUtility.ToJson(receipt, true));
                            Debug.Log($"Film complete tick={state.Tick} winner={state.WinningTeam} frames={frames}");
                            yield break;
                        }
                    }
                    continue;
                }
                director.Aim(Manager, state, opening, frames, lens);
            }
        }

        [Serializable]
        sealed class Result
        {
            public int frames, speed, seats, winner, tableFrames;
            public uint tick, shots, seed;
            public string map, build;
        }

        void BeginMovie()
        {
            frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            pixels = new byte[Width * Height * 3];
            track = new StreamWriter(Path.Combine(folder, "camera.csv"));
            track.WriteLine("frame,tick,x,z,zoom,shot,totalShots,fire,coreDamage");
            var info = new System.Diagnostics.ProcessStartInfo {
                FileName = Environment.GetEnvironmentVariable("RTS_FILM_FFMPEG"),
                WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true,
                Arguments = $"-hide_banner -loglevel error -nostdin -n -f rawvideo -pix_fmt rgb24 -s {Width}x{Height} -r {Fps} -i pipe:0 " +
                    "-vf vflip,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p -an -c:v libx264 -threads 6 " +
                    "-preset veryfast -crf 17 -g 60 -colorspace bt709 -color_primaries bt709 -color_trc bt709 -f matroska take.mkv"
            };
            encoder = Process.Start(info);
            input = encoder.StandardInput.BaseStream;
        }

        void WriteFrame(MatchState state)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                frame.GetRawTextureData<byte>().CopyTo(pixels);
            }
            finally { RenderTexture.active = previous; }
            input.Write(pixels, 0, pixels.Length);
            var p = lens.FocusLocation;
            track.WriteLine(FormattableString.Invariant($"{frames},{state.Tick},{p.x:F4},{p.y:F4},{lens.ZoomPercent:F6},{director.Kind},{state.NextShotId},{director.Fire},{director.CoreDamage}"));
            frames++;
        }

        // 用全知观战中实际存活、最近开火或核心受击的单位选镜头。每次切镜后跟随同一主体，
        // 远距离战线直接切换，避免在空地上快速横扫。相机位置与缩放逐帧另存，供改造后复拍。
        sealed class Director
        {
            struct Subject
            {
                public uint Id;
                public ushort Type;
                public byte Team;
                public Vector2 Point;
                public bool Core, Structure, Firing, Hurt, Aircraft;
                public float Hp;
            }

            public string Kind { get; private set; } = "overview";
            public int Fire { get; private set; }
            public int CoreDamage { get; private set; }
            readonly List<Subject> units = new();
            readonly Dictionary<uint, float> health = new();
            readonly Dictionary<uint, uint> hit = new();
            uint focus;
            int changeAt, nextMap = 58 * Fps, cuts;
            float targetZoom = .62f;
            Vector2 target;

            public void Aim(EntityManager manager, MatchState state, DuelMatchRecord start, int frame,
                StrategicZoomController lens)
            {
                int openingEnd = 16 * Fps;
                if (frame < openingEnd)
                {
                    if (frame <= 4 * Fps) return;
                    var home = start.Seats[0];
                    Kind = "base";
                    float t = Mathf.SmoothStep(0, 1, (frame - 4f * Fps) / (5 * Fps));
                    lens.FocusWorldPosition(new Vector2(home.X, home.Z + 1));
                    lens.SetZoom(Mathf.Lerp(.15f, .64f, t) + .05f * (frame - 4 * Fps) / (12 * Fps));
                    return;
                }

                if (frame % 5 == 0)
                {
                    Scan(manager, state.Tick);
                    Plan(frame, lens);
                }
                if (Kind == "overview") return;
                var delta = Vector2.ClampMagnitude((target - lens.FocusLocation) * .09f, .27f);
                lens.FocusWorldPosition(lens.FocusLocation + delta);
                lens.SetZoom(Mathf.MoveTowards(lens.ZoomPercent, targetZoom, .0022f));
            }

            void Scan(EntityManager manager, uint tick)
            {
                units.Clear();
                Fire = CoreDamage = 0;
                using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose),
                    typeof(UnitSeatTeam), typeof(SimId), typeof(Health));
                using var entities = query.ToEntityArray(Allocator.Temp);
                foreach (var e in entities)
                {
                    float hp = manager.GetComponentData<Health>(e).Current;
                    if (hp <= 0 || manager.HasComponent<EmbarkedState>(e)) continue;
                    var unit = manager.GetComponentData<UnitIdentity>(e);
                    var p = manager.GetComponentData<UnitPose>(e).Position;
                    var id = manager.GetComponentData<SimId>(e).Value;
                    bool fire = false, hurt = false;
                    if (manager.HasComponent<WeaponState>(e))
                    {
                        var gun = manager.GetComponentData<WeaponState>(e);
                        fire = gun.ShotCount > 0 && tick - gun.LastFireTick <= 45;
                        for (int i = 0; i < gun.Additional.Length && !fire; ++i)
                            fire = gun.Additional[i].ShotCount > 0 && tick - gun.Additional[i].LastFireTick <= 45;
                    }
                    if (unit.IsCommandCore)
                    {
                        if (health.TryGetValue(id, out var old) && hp < old) hit[id] = tick;
                        health[id] = hp;
                        hurt = hit.TryGetValue(id, out uint t) && tick - t < 90;
                        if (hurt) CoreDamage++;
                    }
                    if (fire) Fire++;
                    units.Add(new Subject { Id = id, Team = manager.GetComponentData<UnitSeatTeam>(e).TeamIndex,
                        Type = unit.UnitId, Point = new Vector2(p.x, p.y), Hp = hp, Core = unit.IsCommandCore,
                        Structure = unit.IsStructure, Firing = fire, Hurt = hurt, Aircraft = unit.Domain == CombatDomain.Air });
                }
            }

            void Plan(int frame, StrategicZoomController lens)
            {
                if (units.Count == 0) return;
                if (frame >= nextMap && CoreDamage == 0 && Fire < 6)
                {
                    Kind = "overview";
                    lens.SetView(SpectatorView.FullMap);
                    changeAt = frame + 5 * Fps;
                    nextMap = frame + 62 * Fps;
                    focus = 0;
                    return;
                }
                if (Kind == "overview" && frame < changeAt && CoreDamage == 0) return;
                Subject locked = default;
                bool haveLock = false;
                foreach (var u in units)
                    if (u.Id == focus && cuts > 0) { locked = u; haveLock = true; break; }
                bool alarm = CoreDamage > 0 && (!haveLock || !locked.Hurt);
                bool firstFire = Fire > 0 && (Kind == "industry" || Kind == "advance");
                bool cut = frame >= changeAt || alarm ||
                    (firstFire && frame >= changeAt - 6 * Fps) || (!haveLock && frame >= changeAt - 5 * Fps);
                if (cut)
                {
                    float best = float.MinValue;
                    foreach (var u in units)
                    {
                        if (u.Aircraft && !u.Core) continue;
                        float score = u.Hurt ? 2000 + Mathf.Max(0, 4500 - u.Hp) * .1f :
                            u.Firing ? 120 : u.Type == 122 ? 42 : u.Type == 108 ? 14 :
                            u.Core ? 5 : u.Structure ? 1 : 12;
                        if (u.Type == 122 && u.Firing) score += 45;
                        if (u.Team == (cuts + 1) % 2) score += 6;
                        if (cuts == 0 && u.Team == 1 && u.Type == 108) score += 70;
                        if (cuts % 5 == 2 && u.Type == 108 && Fire == 0) score += 35;
                        if (!u.Structure || u.Firing || u.Type == 108)
                            foreach (var v in units)
                            {
                                if ((u.Point - v.Point).sqrMagnitude > 17 * 17) continue;
                                score += v.Team != u.Team ? 5 : v.Firing ? 3 : !v.Structure ? 1 : .1f;
                            }
                        if (cuts > 0 && (u.Point - lens.FocusLocation).sqrMagnitude < 22 * 22) score -= 18;
                        if (u.Id == focus) score -= 8;
                        if (score > best) { best = score; locked = u; }
                    }
                    if (best == float.MinValue) return;
                    cuts++;
                    focus = locked.Id;
                    changeAt = frame + (8 + cuts % 4) * Fps;
                    Kind = locked.Hurt ? "assault" : locked.Type == 122 ? "titan" :
                        locked.Firing ? "volley" : locked.Structure ? "industry" : "advance";
                }
                else if (!haveLock) return;

                Vector2 offset = Vector2.zero;
                float weight = 0;
                foreach (var v in units)
                {
                    var d = v.Point - locked.Point;
                    if (d.sqrMagnitude > 26 * 26 || v.Id == focus || v.Aircraft) continue;
                    float w = v.Team != locked.Team ? 4 : v.Firing ? 2 : v.Structure ? .15f : .5f;
                    weight += w;
                    offset += d * w;
                }
                target = locked.Point + Vector2.ClampMagnitude(offset / (weight + 1), 4.5f);
                if (locked.Structure) target.y += 1;
                targetZoom = locked.Hurt || locked.Type == 122 ? .57f : cuts % 3 == 0 ? .81f :
                    locked.Structure ? .67f : cuts % 3 == 1 ? .62f : .56f;
                if (!cut) return;
                lens.FocusWorldPosition(target);
                lens.SetZoom(Mathf.Max(.55f, targetZoom - .045f));
            }
        }
    }
}
