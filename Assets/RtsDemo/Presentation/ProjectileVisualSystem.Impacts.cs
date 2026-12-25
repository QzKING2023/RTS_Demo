using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    public partial class ProjectileVisualSystem
    {
        // 每个观察刻只接收一次已发布的列表。匿名终点没有可用的弹号，同点同刻也逐条保留。
        sealed class ImpactPool
        {
            const int Limit = CanalBudget.MaxBodies / 2;
            readonly List<CombatEvent> active = new(Limit + EffectLimit);
            readonly ImpactBudget budget = new();
            readonly RectInt[] bounds = new RectInt[8];
            ParticleBatch bursts, ripples;
            bool consumed;

            internal IReadOnlyList<CombatEvent> Active => active;
            internal int Pixels => budget.Pixels;
            internal int Plumes { get; private set; }
            internal int Count => (bursts?.Count ?? 0) + (ripples?.Count ?? 0);

            public void Observe(ProjectileVisualSystem view, bool skipped)
            {
                consumed = false;
                // 多个固定步之间即使没有画面，也不能让已经失视的效果在重新获得视野后复现。
                int before = active.Count;
                for (int i = active.Count - 1; i >= 0; i--)
                    if (skipped && active[i].Kind == CombatEventKind.Death || !view.CanDisplay(active[i])) active.RemoveAt(i);
                if (active.Count != before) ClearParticles();
            }

            public void Clear()
            {
                active.Clear();
                consumed = true;
                ClearParticles();
            }

            public void ClearParticles()
            {
                Plumes = 0;
                budget.Reset(0, 0);
                bursts?.Upload(0);
                ripples?.Upload(0);
            }

            public void Dispose()
            {
                Clear();
                bursts?.Dispose();
                ripples?.Dispose();
            }

            public void Draw(ProjectileVisualSystem view, uint tick, float phase)
            {
                if (!consumed)
                {
                    consumed = true;
                    var frame = view.VisibleEvents;
                    for (int i = 0; i < frame.Count; i++)
                    {
                        var hit = frame[i];
                        if (hit.Kind is CombatEventKind.WaterEntry or CombatEventKind.Intercept or CombatEventKind.Death ||
                            hit.Kind == CombatEventKind.Impact && hit.Collision is
                                ProjectileImpact.Body or ProjectileImpact.Terrain or ProjectileImpact.Shield)
                            active.Add(hit);
                    }
                }

                var camera = view.camera;
                int width = camera.pixelWidth, height = camera.pixelHeight;
                budget.Reset(width, height);
                var projection = camera.projectionMatrix;
                var transform = camera.transform;
                // 留存粒子在当前镜头重新鉴权和排序，不让刚失视的事件占用配额或写入记录。
                var ranking = new CanalBudget.View(camera);
                int visible = 0;
                for (int i = 0; i < active.Count; i++)
                {
                    var candidate = active[i];
                    if (!view.CanDisplay(candidate) || !view.InView(candidate.Point)) continue;
                    candidate.Score = ranking.Score(candidate);
                    active[visible++] = candidate;
                }
                active.RemoveRange(visible, active.Count - visible);
                active.Sort();
                int limit = view.Budget.Impacts;
                int kept = 0, soft = 0, rings = 0;
                for (int i = 0; i < active.Count; i++)
                {
                    var hit = active[i];
                    bool death = hit.Kind == CombatEventKind.Death;
                    bool water = hit.Kind == CombatEventKind.WaterEntry;
                    bool shield = !water && hit.Collision == ProjectileImpact.Shield;
                    bool dust = !water && hit.Collision == ProjectileImpact.Terrain;
                    float life = death ? (CanalDestruction.Staged(hit.UnitType) ? 1.2f : .2f) :
                        shield ? .42f : water ? .55f : dust ? .68f : .27f;
                    float age = (tick - hit.Tick + phase) / (MatchState.TickRate * life);
                    if (age >= 1) continue;
                    if (kept >= limit) { view.Budget.Current.ImpactsSkipped++; continue; }
                    if (death && !hit.CoreAlert && kept >= limit / 2 && age >= .5f)
                    {
                        view.Budget.Current.ShortenedDeaths++;
                        continue;
                    }

                    Vector3 origin = (Vector3)hit.Point - transform.forward * .075f;
                    var center = camera.WorldToViewportPoint(origin);
                    float w = projection.m33 - projection.m32 * center.z;
                    if (w <= 0 || width <= 0 || height <= 0) continue;
                    float px = .5f * height * Mathf.Abs(projection.m11) / w;
                    float aspect = width * Mathf.Abs(projection.m00) / (height * Mathf.Abs(projection.m11));
                    float scale = Mathf.Clamp(px * (hit.Tier != StrategicMissileTier.None ? 2f : 1f), 9, 20);
                    float unit = scale / px;
                    var batch = shield ? (ripples ??= new ParticleBatch(camera, true, Limit)) :
                        (bursts ??= new ParticleBatch(camera, false, Limit * bounds.Length));
                    int start = shield ? rings : soft;
                    int count = 0;
                    float fade = 1 - age * age;
                    if (death)
                    {
                        // 与命中共用屏幕面积和粒子上限。先闪光，再让烟团错开升起。
                        float glow = Mathf.Max(0, 1 - 4 * age);
                        if (glow > 0) Add(0, 0, 1.8f * glow, 1.8f * glow, 0, PaletteToken.KineticTracer, glow);
                        // 水下阵亡只留短促闪光，不向海面冒陆地烟团。
                        for (int j = -1; !hit.UnderwaterDeath && j <= 1; j++)
                        {
                            float size = .48f + age * (j == 0 ? 1.6f : 1.1f);
                            Add(j * (.31f + .64f * age), (.32f + age * (j == 0 ? 2.6f : 1.5f)),
                                size, size, 0, PaletteToken.WreckageNeutral, .76f * fade);
                        }
                    }
                    else if (shield)
                    {
                        float diameter = 1.3f + 1.87f * (1 - fade * (1 - age));
                        Add(0, 0, diameter, diameter, 0, PaletteToken.EnergyShield, fade);
                    }
                    else if (water)
                    {
                        float plume = 1.4f * (1 - age) + 1.85f * Mathf.Sin(Mathf.PI * age);
                        Add(0, plume * .48f, .54f, plume, 0, PaletteToken.CoastFoam, fade);
                        for (int j = -3; j <= 3; j++)
                        {
                            if (j == 0) continue;
                            float rise = (1.1f - .21f * Mathf.Abs(j)) * plume;
                            Add(j * (.07f + .3f * age), rise, .16f, .58f - .38f * age,
                                j * 11, PaletteToken.CoastFoam, fade);
                        }
                    }
                    else if (dust)
                    {
                        for (int j = -2; j <= 2; j++)
                        {
                            float size = .68f + age * (1.1f - .18f * Mathf.Abs(j));
                            Add(j * (.22f + .4f * age), .16f + age * (.95f - .28f * Mathf.Abs(j)),
                                size, size * .84f, 0, j % 2 == 0 ? PaletteToken.CoastRamp : PaletteToken.CoastRim,
                                .58f * (1 - age));
                        }
                    }
                    else
                    {
                        for (int j = 0; j < 8; j++)
                        {
                            float angle = j * 45 + 13;
                            float radius = .32f + age * (j % 2 == 0 ? 1.55f : .92f);
                            Add(Mathf.Sin(angle * Mathf.Deg2Rad) * radius,
                                Mathf.Cos(angle * Mathf.Deg2Rad) * radius - .28f * age * age,
                                .13f, .61f - .39f * age, angle,
                                j % 2 == 0 ? PaletteToken.KineticTracer : PaletteToken.EnergyAccent, fade);
                        }
                    }
                    if (!budget.TryReserve(bounds, count)) { view.Budget.Current.AreaRejected++; continue; }
                    if (shield) rings += count;
                    else soft += count;
                    active[kept++] = hit;

                    // 面向相机的粒子共用命中点深度。按旋转后外接矩形逐粒计费，重叠也重复计入。
                    void Add(float x, float y, float sx, float sy, float degrees, PaletteToken token, float opacity)
                    {
                        var color = Palette.GetColor(token);
                        color.a = (byte)(color.a * opacity);
                        batch.Particles[start + count] = new ParticleSystem.Particle
                        {
                            position = origin + (transform.right * x + transform.up * y) * unit,
                            startSize3D = new Vector3(sx, sy, 1) * unit, rotation = degrees,
                            startLifetime = 1, remainingLifetime = 1, startColor = color
                        };
                        float c = Mathf.Abs(Mathf.Cos(degrees * Mathf.Deg2Rad));
                        float s = Mathf.Abs(Mathf.Sin(degrees * Mathf.Deg2Rad));
                        float dx = .5f * scale * (c * sx + s * sy) * aspect;
                        float dy = .5f * scale * (s * sx + c * sy);
                        float cx = center.x * width + x * scale * aspect, cy = center.y * height + y * scale;
                        int left = Mathf.FloorToInt(cx - dx), bottom = Mathf.FloorToInt(cy - dy);
                        bounds[count++] = new RectInt(left, bottom, Mathf.CeilToInt(cx + dx) - left,
                            Mathf.CeilToInt(cy + dy) - bottom);
                    }
                }
                active.RemoveRange(kept, active.Count - kept);
                // 残骸烟羽最后分配，不能挤掉命中反馈。每缕三个烟团，沿用同一批次和分区面积预算。
                Plumes = 0;
                foreach (var wreck in view.wrecks)
                {
                    if (!wreck.Drawn || wreck.SmokeFade <= 0) continue;
                    if (Plumes >= SmokeLimit || soft + 3 > limit * bounds.Length)
                    {
                        view.Budget.Current.PlumesSkipped++;
                        continue;
                    }
                    Vector3 origin = wreck.Center;
                    var center = camera.WorldToViewportPoint(origin);
                    center.x *= width;
                    center.y *= height;
                    float w = projection.m33 - projection.m32 * center.z;
                    if (w <= 0 || width <= 0 || height <= 0) continue;
                    float px = .5f * height * Mathf.Abs(projection.m11) / w;
                    float size = Mathf.Clamp(wreck.Extent * px * .09f, 8, 25);
                    bursts ??= new ParticleBatch(camera, false, Limit * bounds.Length);
                    for (int j = 0; j < 3; j++)
                    {
                        float t = Mathf.Repeat((1 - wreck.SmokeFade) * 2 + j / 3f, 1);
                        var offset = new Vector2(t * t * size, (.6f + 3 * t) * size);
                        float diameter = size * (.6f + t);
                        int side = Mathf.CeilToInt(diameter) + 1;
                        bounds[j] = new RectInt(Mathf.FloorToInt(center.x + offset.x - diameter * .5f),
                            Mathf.FloorToInt(center.y + offset.y - diameter * .5f), side, side);
                        var color = Palette.GetColor(PaletteToken.WreckageNeutral);
                        color.a = (byte)(155 * wreck.SmokeFade * (1 - t));
                        bursts.Particles[soft + j] = new ParticleSystem.Particle
                        {
                            position = origin + (transform.right * offset.x + transform.up * offset.y) / px,
                            startSize3D = Vector3.one * (diameter / px), startColor = color,
                            startLifetime = 1, remainingLifetime = 1
                        };
                    }
                    if (!budget.TryReserve(bounds, 3)) { view.Budget.Current.AreaRejected++; continue; }
                    soft += 3;
                    Plumes++;
                }
                bursts?.Upload(soft);
                ripples?.Upload(rings);
            }
        }

        // 每种材质共用一个暂停的粒子系统。显示帧覆盖活粒子，避免 Unity 时钟自行推进或重复 Emit。
        sealed class ParticleBatch
        {
            public readonly ParticleSystem.Particle[] Particles;
            readonly ParticleSystem system;
            readonly Material surface;
            readonly ParticleSystemRenderer renderer;
            readonly Camera owner;

            public ParticleBatch(Camera camera, bool ring, int capacity)
            {
                owner = camera;
                Particles = new ParticleSystem.Particle[capacity];
                var go = new GameObject(ring ? "Canal shield ripples" : "Canal impacts")
                    { hideFlags = HideFlags.HideAndDontSave };
                system = go.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = system.main;
                main.playOnAwake = false;
                main.startSize3D = true;
                main.maxParticles = capacity;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = system.emission;
                emission.enabled = false;
                renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.alignment = ParticleSystemRenderSpace.View;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                surface = new Material(Resources.Load<Shader>("CanalImpact"));
                surface.SetFloat("_Ripple", ring ? 1 : 0);
                renderer.sharedMaterial = surface;
                system.Play(false);
                system.Pause(false);
                renderer.forceRenderingOff = true;
                RenderPipelineManager.beginCameraRendering += Begin;
                RenderPipelineManager.endCameraRendering += End;
            }

            // 场景中的粒子系统也必须像弹体一样只交给所属的观战相机。
            void Begin(ScriptableRenderContext context, Camera camera) => renderer.forceRenderingOff = camera != owner;
            void End(ScriptableRenderContext context, Camera camera) => renderer.forceRenderingOff = true;

            public int Count => system.particleCount;
            public void Upload(int count)
            {
                if (count > 0 || system.particleCount > 0) system.SetParticles(Particles, count);
            }

            public void Dispose()
            {
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= End;
                Release(system.gameObject);
                Release(surface);
            }
        }

        internal sealed class ImpactBudget
        {
            const int Tile = 128;
            int width, height, columns;
            int[] used = System.Array.Empty<int>();
            public int Pixels { get; private set; }

            public void Reset(int x, int y)
            {
                width = x;
                height = y;
                columns = (x + Tile - 1) / Tile;
                int length = columns * ((y + Tile - 1) / Tile);
                if (length > used.Length) used = new int[length];
                else if (Pixels > 0) System.Array.Clear(used, 0, used.Length);
                Pixels = 0;
            }

            public bool TryReserve(RectInt[] rects, int count)
            {
                int before = Pixels;
                for (int i = 0; i < count; i++)
                {
                    if (Charge(rects[i], 1)) continue;
                    for (int j = 0; j <= i; j++) Charge(rects[j], -1);
                    return false;
                }
                return Pixels > before;
            }

            bool Charge(RectInt rect, int sign)
            {
                int x0 = math.max(rect.xMin, 0), y0 = math.max(rect.yMin, 0);
                int x1 = math.min(rect.xMax, width), y1 = math.min(rect.yMax, height);
                if (x0 >= x1 || y0 >= y1) return true;
                bool fits = true;
                for (int y = y0 / Tile * Tile; y < y1; y += Tile)
                for (int x = x0 / Tile * Tile; x < x1; x += Tile)
                {
                    int area = (math.min(x + Tile, x1) - math.max(x, x0)) *
                        (math.min(y + Tile, y1) - math.max(y, y0));
                    int index = y / Tile * columns + x / Tile;
                    used[index] += sign * area;
                    Pixels += sign * area;
                    fits &= used[index] * 2 <= math.min(Tile, width - x) * math.min(Tile, height - y);
                }
                return fits && Pixels * 100L <= width * (long)height * 15;
            }
        }

        ImpactPool impacts;
        internal IReadOnlyList<CombatEvent> ActiveImpacts => impacts.Active;
        internal int WreckPlumes => impacts.Plumes;
        internal int ImpactPixels => impacts.Pixels;
        internal int ImpactParticleCount => impacts.Count;
    }
}
