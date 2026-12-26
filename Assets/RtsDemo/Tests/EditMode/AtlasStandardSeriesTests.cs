using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasStandardSeriesTests
    {
        [Serializable]
        internal sealed class Frame
        {
            public string token, rules, maps, baseline, tested, map, position;
            public long until;
            public int segment, seconds, tickRate, winner;
            public uint seed, ticks, tick;
            public string ruleset, mapVersion, teacher, opening, stop;
            public bool finished;
            public Seat[] seats;
        }

        [Serializable]
        internal sealed class Seat
        {
            public int seat, team, live;
            public string profile, faction, coreForm;
            public int[] original, anchor;
            public float[] reference, spawn;
            public float hp, startingMass, startingEnergy;
            public uint core, lost, lostCore, eliminated, lastCore;
            public double damageDealt;
            public List<Command> decisions = new();
            public List<Command> tasks = new();
            public List<Account> economy = new();
            public List<Delivery> completed = new();
            public List<Move> advance = new();
            public List<Hit> hits = new();
            [NonSerialized] public Entity entity;
            [NonSerialized] public float2 start;
            [NonSerialized] public AtlasCoreForm observedForm;

            internal void Settle(SeatState row, float health)
            {
                Assert.That((int)row.TeamIndex, Is.EqualTo(team));
                live = row.LiveCores;
                eliminated = row.EliminationTick;
                lastCore = row.LastCoreId;
                hp = health;
                coreForm = observedForm.ToString();
            }

            internal void Record(AiDoctrineEvent e)
            {
                if (e.EventKind == AiEventKind.ObjectiveAssigned)
                {
                    if (tasks.Count == 0 || e.Tick >= tasks.Last().tick + 30 * MatchState.TickRate)
                        tasks.Add(new Command { tick = e.Tick, actor = e.ActorSimId, task = e.Objective.ToString(),
                            action = e.EventKind.ToString(), goal = Cell(e.TargetCell) });
                }
                else if (e.EventKind is AiEventKind.ConstructionOrdered or AiEventKind.ProductionOrdered or AiEventKind.TierRequested)
                    decisions.Add(new Command { tick = e.Tick, actor = e.ActorSimId, order = e.OrderId,
                        action = e.EventKind.ToString(), goal = Cell(e.TargetCell) });
            }
        }

        [Serializable]
        internal sealed class Command
        {
            public uint tick, actor, order;
            public string action, task;
            public int[] goal;
        }

        [Serializable]
        internal sealed class Account
        {
            public uint tick;
            public int active;
            public float rate, coreRate, spent, mass, energy;
            public double mined;
        }

        [Serializable]
        internal sealed class Delivery
        {
            public uint tick, order, producer, unit, sim, delivered;
            public string kind, tier, form, weapon;
        }

        [Serializable]
        internal sealed class Move
        {
            public uint sim, unit, depart, tick;
            public string role;
            public float[] home, away;
        }

        [Serializable]
        internal sealed class Hit
        {
            public uint tick, source, shot, target;
            public int enemy;
            public string kind;
            public float damage;
        }

        static float[] Point(float2 p) => new[] { p.x, p.y };
        static int[] Cell(int2 c) => new[] { c.x, c.y };
        static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        [Serializable]
        sealed class Budget
        {
            public int version;
            public Run[] runs;
        }

        [Serializable]
        sealed class Run
        {
            public string kind, token, revision, root;
            public int segment;
            public double deadline;
        }

        internal static string CommonGitDirectory()
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            string git = Path.Combine(project, ".git");
            if (File.Exists(git))
            {
                string file = File.ReadAllText(git);
                StringAssert.StartsWith("gitdir: ", file);
                git = Path.GetFullPath(Path.Combine(project, file.Substring(8).Trim()));
                git = Path.GetFullPath(Path.Combine(git, File.ReadAllText(Path.Combine(git, "commondir")).Trim()));
            }
            return git;
        }

        static void CheckClaim(Frame frame)
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            string specs = Path.Combine(CommonGitDirectory(), "rts-specs");
            Assert.That(File.ReadAllText(Path.Combine(specs, "validation.busy")), Is.EqualTo(frame.token));
            string spec = Environment.GetEnvironmentVariable("RTS_SPEC_ID");
            StringAssert.IsMatch(@"^(?:local-[a-z0-9-]+|[1-9][0-9]*)$", spec);
            var budget = JsonUtility.FromJson<Budget>(File.ReadAllText(Path.Combine(specs, spec, "state.json")));
            Assert.That(budget.version, Is.EqualTo(2));
            var run = budget.runs.Last();
            Assert.That((run.kind, run.token, run.revision, run.segment),
                Is.EqualTo(("atlas-standard-series", frame.token, frame.tested, frame.segment)));
            Assert.That(Path.GetFullPath(run.root), Is.EqualTo(Path.GetFullPath(project)).IgnoreCase);
            Assert.That(frame.until, Is.EqualTo((long)((run.deadline - 45) * 1000)).Within(1));
        }

        internal static string Stop(MatchState state, uint limit, long until)
        {
            if (state.Finished) return "finished";
            if (state.Tick >= limit) return "tick_limit";
            return Now >= until ? "time_limit" : null;
        }

        [Test, Timeout(900000)]
        public void CaptureOne()
        {
            string root = Environment.GetEnvironmentVariable("RTS_ATLAS_SERIES_OUT");
            if (root == null)
            {
                Assert.That(Stop(new MatchState { Tick = 90000 }, 90000, long.MaxValue), Is.EqualTo("tick_limit"));
                Assert.That(Stop(default, 90000, 0), Is.EqualTo("time_limit"));
                Assert.That(Stop(new MatchState { Finished = true, Tick = 90000 }, 90000, 0), Is.EqualTo("finished"));
                return;
            }
            Assert.That(Path.IsPathFullyQualified(root) && Directory.Exists(root), Is.True);
            Assert.That(Directory.GetFileSystemEntries(root), Is.Empty);
            var folder = Directory.GetParent(root).FullName;
            string claim = Path.Combine(folder, "series.json");
            var frame = JsonUtility.FromJson<Frame>(File.ReadAllText(claim));
            Assert.That(frame.token, Is.EqualTo(Environment.GetEnvironmentVariable("RTS_SPEC_RUN")));
            Assert.That(Path.GetFileName(folder), Is.EqualTo(frame.token));
            CheckClaim(frame);
            Assert.That(Path.GetFullPath(root), Is.EqualTo(Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", "Builds", "AI-checks", frame.token, "records"))).IgnoreCase);
            Assert.That(frame.segment, Is.InRange(1, 8));
            int index = frame.segment - 1;
            bool fjord = index >= 4;
            var id = fjord ? CompetitiveMapId.CanisFjord1v1 : CompetitiveMapId.IsisCaldera2v2;
            Assert.That((frame.map, frame.seed, frame.position, frame.ticks, frame.seconds),
                Is.EqualTo((id.ToString(), index % 4 < 2 ? 17u : 73u, index % 2 == 0 ? "original" : "swapped", 90000u, 900)));
            Assert.That(frame.until - Now, Is.InRange(1L, 855000L));
            File.Move(claim, Path.Combine(folder, "claimed.json"));
            RunMatch(root, frame);
            Assert.That(frame.finished, Is.True, frame.stop);
        }

        internal static void RunMatch(string root, Frame frame, AtlasSimPerfTests.Measurement perf = null)
        {
            bool fjord = frame.map == CompetitiveMapId.CanisFjord1v1.ToString();
            var id = fjord ? CompetitiveMapId.CanisFjord1v1 : CompetitiveMapId.IsisCaldera2v2;
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog.Definitions.Count(d => d.Faction == Faction.Atlas), Is.EqualTo(71));
            using var definitions = UnitCatalogBlob.Create(catalog, Allocator.Persistent);
            Assert.That(definitions.Value.TryGetById(108, out var factory), Is.True);
            Assert.That(AtlasBuilding.QuoteUpgrade(108, TechTier.T2, out float mass, out float energy, out float work), Is.True);
            Assert.That((mass, energy, work / factory.Economy.BuildPower), Is.EqualTo((800f, 2880f, 40f)));

            var config = MatchLaunchConfig.CreateAtlasMatch(fjord ? 1 : 2, frame.seed);
            if (perf != null) config.AtlasOpening = AtlasOpeningVersion.Encounters;
            config.AtlasProfileMode = AtlasProfileMode.Standard;
            Assert.That(config.MapPreset, Is.EqualTo(fjord ? MapPreset.CanisFjord : MapPreset.IsisCaldera));
            Assert.That(config.Scenario, Is.Null);
            var map = config.BuildMap();
            var setup = config.BuildMatchSetup(map, definitions);
            var anchors = CompetitiveMaps.Get(id).SeatAnchors;
            CollectionAssert.AreEquivalent(fjord ? new byte[] { 0, 4 } : new byte[] { 0, 1, 4, 5 },
                setup.Seats.Select(s => s.SeatIndex));
            var original = setup.Seats.ToDictionary(s => s.SeatIndex, s => s.Anchor);
            for (int i = 0; i < setup.Seats.Length; i++)
            {
                ref var s = ref setup.Seats[i];
                Assert.That(s.Anchor, Is.EqualTo(anchors[s.SeatIndex % 4].ForTeam(s.TeamIndex)));
                if (frame.position == "swapped") s.Anchor = original[(byte)(s.SeatIndex ^ 4)];
            }

            using var world = new World("Atlas Standard Series");
            using var runtime = new SpectatorMatchRuntime(world, catalog);
            runtime.Launch(config, map, setup);
            var manager = world.EntityManager;
            var match = runtime.Match;
            var state = manager.GetComponentData<MatchState>(match);
            Assert.That((state.Tick, state.Seed, state.Finished), Is.EqualTo((0u, frame.seed, false)));
            var stamp = MapPresetSpec.ReleaseFor(config.MapPreset, runtime.MapBlob.Value.HeightField.IsCreated);
            Assert.That(stamp, Is.EqualTo(fjord ? AtlasFormalRelease.ContinuousFjord : AtlasFormalRelease.ContinuousIsis));
            frame.ruleset = stamp.RulesetVersion;
            frame.mapVersion = stamp.MapVersion;
            frame.teacher = stamp.BaselineTeacherVersion;
            frame.tickRate = MatchState.TickRate;
            frame.opening = manager.GetComponentData<AtlasOpeningPolicy>(match).Version.ToString();
            Assert.That(frame.opening, Is.EqualTo("Encounters"));
            Assert.That(manager.GetComponentData<StrategicAiSeed>(match).Value, Is.EqualTo(frame.seed));
            var controlled = manager.GetBuffer<AiControlledSeat>(match, true).AsNativeArray().ToArray();
            CollectionAssert.AreEquivalent(original.Keys, controlled.Select(s => s.SeatIndex));
            var policy = manager.GetComponentData<AtlasProfilePolicy>(match);
            var seats = new Dictionary<int, Seat>();
            Assert.That(definitions.Value.TryGetById(175, out var core), Is.True);
            var blob = runtime.MapBlob;
            foreach (var row in manager.GetBuffer<SeatState>(match, true))
            {
                byte n = row.SeatIndex;
                var s = setup.Seats.Single(x => x.SeatIndex == n);
                var mode = policy.GetMode(n);
                Assert.That(mode, Is.EqualTo(AtlasProfileMode.Standard));
                Assert.That(AtlasSeatProfile.Resolve(frame.seed, n, mode).Archetype, Is.EqualTo(mode));
                Assert.That((row.Faction, (int)row.TeamIndex, row.LiveCores), Is.EqualTo((Faction.Atlas, n / 4, 1)));
                seats.Add(n, new Seat { seat = n, team = row.TeamIndex, faction = row.Faction.ToString(),
                    startingMass = s.StartingMass, startingEnergy = s.StartingEnergy,
                    profile = mode.ToString(), original = Cell(original[n]), anchor = Cell(s.Anchor),
                    reference = Point(Reference(ref blob.Value, core, original[n])) });
            }
            frame.seats = seats.Values.ToArray();
            using var units = manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(UnitSeatTeam),
                typeof(UnitPose), typeof(Health));
            using (var entities = units.ToEntityArray(Allocator.Temp))
            foreach (var entity in entities)
            {
                var identity = manager.GetComponentData<UnitIdentity>(entity);
                if (!identity.IsCommandCore) continue;
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                var seat = seats[owner.SeatIndex];
                Assert.That((identity.UnitId, identity.Tier, (int)owner.TeamIndex, seat.core),
                    Is.EqualTo(((ushort)175, TechTier.T1, seat.team, 0u)));
                seat.entity = entity;
                seat.core = manager.GetComponentData<SimId>(entity).Value;
                seat.start = manager.GetComponentData<UnitPose>(entity).Position;
                seat.spawn = Point(seat.start);
                int slot = frame.position == "swapped" ? seat.seat ^ 4 : seat.seat;
                CollectionAssert.AreEqual(seats[slot].reference, seat.spawn);
            }
            Assert.That(seats.Count, Is.EqualTo(original.Count));
            Assert.That(seats.Values.All(s => s.core > 0), Is.True);
            var cores = seats.Values.ToDictionary(s => s.core);
            manager.AddBuffer<ProjectileEvidence>(match);
            manager.AddBuffer<BattlefieldLoss>(match);
            if (!manager.HasBuffer<CombatSample>(match)) manager.AddBuffer<CombatSample>(match);
            var topology = world.CreateSystem(typeof(LatticeTopologySystem));
            var ai = world.GetOrCreateSystemManaged<StrategicAiSystem>();
            var economy = world.CreateSystem(typeof(EconomySystem));
            var combat = world.CreateSystem(typeof(LandCombatSystem));
            var outcomes = world.GetOrCreateSystemManaged<DoctrineOutcomeSystem>();
            bool full = perf == null || perf.Full;
            bool probe = perf?.Probe == true;
            var recorder = full ? new Recorder(seats, cores, definitions) : null;
            var home = full ? new Dictionary<(int seat, uint sim), (uint tick, float2 pos)>() : null;
            int emitted = 0;
            using var log = full ? new StreamWriter(Path.Combine(root, "progress.log")) : null;
            log?.WriteLine(JsonUtility.ToJson(frame));
            log?.Flush();
            perf?.Start(frame, manager, match);
            while ((frame.stop = Stop(state, frame.ticks, frame.until)) == null)
            {
                uint tick = state.Tick + 1;
                perf?.BeginStep();
                world.SetTime(new TimeData(tick / (double)MatchState.TickRate, 1f / MatchState.TickRate));
                topology.Update(world.Unmanaged);
                using (probe ? HeadlessDiagnostics.Measure(ManagedStage.AiUpdate) : default)
                    ai.Update();
                economy.Update(world.Unmanaged);
                if (full)
                {
                    perf?.BeginEvidence();
                    recorder.BeforeCombat(manager);
                    perf?.EndEvidence(beforeCombat: true);
                }
                combat.Update(world.Unmanaged);
                perf?.BeginOutcomes();
                outcomes.Update();
                perf?.EndStep();
                state = manager.GetComponentData<MatchState>(match);
                if (state.Tick != tick) Assert.Fail($"第 {tick} 刻未按单步推进。");
                if (full)
                {
                    perf?.BeginEvidence();
                    bool loss = recorder.Combat(manager, match, tick);
                    if (tick % MatchState.TickRate == 0 || loss || Stop(state, frame.ticks, frame.until) != null)
                    {
                        recorder.Observe(manager, match, tick, ref emitted);
                        if (tick % (5 * MatchState.TickRate) == 0 || state.Finished)
                            Front(manager, units, seats, home, tick);
                        if (loss || tick % (60 * MatchState.TickRate) == 0)
                        {
                            foreach (var s in frame.seats)
                                log.WriteLine($"seat={s.seat} decisions={s.decisions.Count} tasks={s.tasks.Count} " +
                                    $"lost={s.lost} economy={JsonUtility.ToJson(s.economy.Last())}");
                            log.Flush();
                        }
                    }
                    perf?.EndEvidence();
                }
                perf?.Sample(manager, match, units, tick);
            }
            frame.tick = state.Tick;
            frame.winner = state.WinningTeam;
            frame.finished = state.Finished;
            if (!full) return;
            foreach (var row in manager.GetBuffer<SeatState>(match, true))
            {
                var seat = seats[row.SeatIndex];
                seat.Settle(row, manager.HasComponent<Health>(seat.entity) ? manager.GetComponentData<Health>(seat.entity).Current : 0);
            }
            foreach (var ledger in manager.GetBuffer<SeatLedger>(match, true))
                seats[ledger.SeatIndex].damageDealt = ledger.TotalDamageDealt;
            perf?.SaveTiming(units, frame.tick);
            WriteFinal(root, frame);
        }

        internal static void WriteFinal(string root, Frame frame)
        {
            string path = Path.Combine(root, "final.json");
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(frame));
            File.Move(path + ".tmp", path);
        }

        // 核心是各席首个部署单位。按原始锚点找最近的合法格，保持生成器的行优先平局顺序。
        static float2 Reference(ref MapBlueprintBlob map, UnitDefinitionBlob core, int2 anchor)
        {
            float best = float.PositiveInfinity;
            float2 result = default;
            for (int y = 0; y < map.Size.y; y++)
            for (int x = 0; x < map.Size.x; x++)
            {
                float2 cell = new float2(x, y);
                float distance = math.distancesq(cell, anchor);
                if (distance >= best) continue;
                var site = UnitPlacement.At(ref map, core, (cell + .5f) * map.CellSize);
                if (!site.Allowed || !BuildingGrid.FitsDeposit(ref map, 175, BuildingGrid.At(175, site.Center.xz, map.CellSize)))
                    continue;
                best = distance;
                result = site.Center.xz;
            }
            Assert.That(math.isfinite(best), Is.True);
            return result;
        }

        internal sealed class Recorder
        {
            readonly Dictionary<int, Seat> seats;
            readonly Dictionary<uint, Seat> cores;
            readonly BlobAssetReference<UnitCatalogBlob> definitions;
            readonly HashSet<uint> completed = new();
            readonly Dictionary<uint, float> beams = new();
            readonly List<CombatSample> pending = new();

            internal Recorder(Dictionary<int, Seat> seats, Dictionary<uint, Seat> cores,
                BlobAssetReference<UnitCatalogBlob> definitions)
            {
                this.seats = seats;
                this.cores = cores;
                this.definitions = definitions;
            }

            // 专精在经济结算时生效。本刻战斗可能直接销毁核心。
            internal void BeforeCombat(EntityManager manager)
            {
                foreach (var seat in seats.Values)
                    if (seat.lost == 0)
                        seat.observedForm = manager.GetComponentData<AtlasBuilding>(seat.entity).CoreForm;
            }

            internal bool Combat(EntityManager manager, Entity match, uint tick)
            {
                bool changed = false;
                foreach (var loss in manager.GetBuffer<BattlefieldLoss>(match, true))
                    if (cores.TryGetValue(loss.SimId, out var lost))
                    {
                        Assert.That((int)loss.Seat, Is.EqualTo(lost.seat));
                        lost.lost = tick;
                        lost.lostCore = loss.SimId;
                        changed = true;
                    }
                foreach (var hit in manager.GetBuffer<ProjectileEvidence>(match, true))
                    if (hit.Kind == ProjectileEvent.Hit && hit.Damage > 0 && cores.TryGetValue(hit.Target, out var target)
                        && seats[hit.Seat].team != target.team)
                        seats[hit.Seat].hits.Add(new Hit { tick = hit.Tick, source = hit.Source, shot = hit.Shot,
                            target = hit.Target, enemy = target.seat, damage = hit.Damage, kind = "Projectile" });
                // 按刻保留命中，等本次观察读完交付记录再查武器。护盾拦截不计。
                foreach (var sample in manager.GetBuffer<CombatSample>(match, true))
                    if (sample.Beam && sample.Collision == ProjectileImpact.Body && cores.TryGetValue(sample.Unit, out var victim)
                        && sample.Round.Team != victim.team)
                        pending.Add(sample);
                return changed;
            }

            internal void Observe(EntityManager manager, Entity match, uint tick, ref int emitted)
            {
                var events = manager.GetBuffer<AiDoctrineEvent>(match, true);
                while (emitted < events.Length)
                {
                    var e = events[emitted++];
                    seats[e.SeatIndex].Record(e);
                }
                foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
                {
                    var seat = seats[order.SeatIndex];
                    if (seat.lost != 0 && seat.lost < tick || order.Status != WorkStatus.Complete || !completed.Add(order.Id))
                        continue;
                    if (order.Kind is not (WorkKind.Production or WorkKind.FactoryUpgrade or WorkKind.BuildingUpgrade
                        or WorkKind.CoreSpecialization)) continue;
                    var entry = new Delivery { tick = tick, order = order.Id, producer = order.ProducerId, unit = order.UnitId,
                        kind = order.Kind.ToString(), tier = order.UpgradeTier.ToString(), form = order.Specialization.ToString(),
                        delivered = order.DeliveredTick, sim = order.DeliveredSimId };
                    if (order.Kind == WorkKind.Production)
                    {
                        Assert.That(definitions.Value.TryGetById(order.UnitId, out var product), Is.True);
                        entry.weapon = product.Weapon.Mode.ToString();
                        if (product.Weapon.Mode == WeaponMode.Beam) beams[entry.sim] = product.Weapon.Damage;
                    }
                    seat.completed.Add(entry);
                }
                foreach (var sample in pending)
                    if (beams.TryGetValue(sample.Round.SourceId, out float damage))
                        seats[sample.Round.SourceSeat].hits.Add(new Hit { tick = sample.Tick, source = sample.Round.SourceId,
                            shot = sample.Round.ShotId, target = sample.Unit, enemy = cores[sample.Unit].seat,
                            damage = damage, kind = "BeamBody" });
                pending.Clear();
                foreach (var e in manager.GetBuffer<SeatEconomy>(match, true))
                {
                    var seat = seats[e.SeatIndex];
                    if (seat.lost != 0 && seat.lost < tick) continue;
                    seat.economy.Add(new Account { tick = tick, active = e.ActiveExtractors, rate = e.EnergyGeneration,
                        coreRate = e.CoreEnergyGeneration, spent = e.SettledMassSpent, mined = e.TotalMassMined,
                        mass = e.MassStored, energy = e.EnergyStored });
                }
            }
        }

        static void Front(EntityManager manager, EntityQuery query, Dictionary<int, Seat> seats,
            Dictionary<(int seat, uint sim), (uint tick, float2 pos)> home, uint tick)
        {
            using var entities = query.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                var id = manager.GetComponentData<UnitIdentity>(entity);
                if (id.IsStructure || id.Domain != CombatDomain.Land || id.Role != TacticalRole.DirectFrontline ||
                    AtlasBuilding.IsEngineer(id.UnitId) || manager.HasComponent<EmbarkedState>(entity)) continue;
                var seat = seats[manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex];
                if (seat.advance.Count > 0) continue;
                float2 axis = seats[seat.seat ^ 4].start - seat.start;
                float2 position = manager.GetComponentData<UnitPose>(entity).Position;
                float fraction = math.dot(position - seat.start, axis) / math.lengthsq(axis);
                uint sim = manager.GetComponentData<SimId>(entity).Value;
                if (fraction < .5f) home.TryAdd((seat.seat, sim), (tick, position));
                else if (fraction > .5f && home.TryGetValue((seat.seat, sim), out var from))
                    seat.advance.Add(new Move { sim = sim, unit = id.UnitId, role = id.Role.ToString(),
                        depart = from.tick, home = Point(from.pos), tick = tick, away = Point(position) });
            }
        }
    }
}
