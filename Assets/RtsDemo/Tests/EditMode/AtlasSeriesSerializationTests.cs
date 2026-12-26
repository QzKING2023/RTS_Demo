using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Tests.AtlasStandardSeriesTests;

namespace RtsDemo.Tests
{
    public class AtlasSeriesSerializationTests
    {
        // 只在空世界中写入观察所需的缓冲区。没有启动器、仿真系统或对局凭据。
        static Frame Sample(bool beam = false)
        {
            var stamp = AtlasFormalRelease.ContinuousIsis;
            var frame = new Frame
            {
                token = "serialization", segment = 2, rules = new string('c', 40), maps = new string('d', 40),
                baseline = new string('e', 40), tested = new string('a', 40), map = "IsisCaldera2v2",
                seed = 17, position = "swapped", ticks = 90000, seconds = 900, tickRate = MatchState.TickRate,
                opening = "Encounters", ruleset = stamp.RulesetVersion, mapVersion = stamp.MapVersion,
                teacher = stamp.BaselineTeacherVersion, tick = 3600, winner = 0, finished = true, stop = "finished"
            };
            using var world = new World("Atlas serialization buffers");
            var manager = world.EntityManager;
            var match = manager.CreateEntity();
            manager.AddBuffer<BattlefieldLoss>(match);
            manager.AddBuffer<ProjectileEvidence>(match);
            manager.AddBuffer<CombatSample>(match);
            manager.AddBuffer<AiDoctrineEvent>(match);
            manager.AddBuffer<WorkOrder>(match);
            manager.AddBuffer<SeatEconomy>(match);
            int[] Anchor(int n) => new[] { n < 4 ? 14 : 89, n % 4 == 0 ? 57 : 19 };
            float[] PointAt(int n) => Anchor(n).Select(x => x + .5f).ToArray();
            frame.seats = new[] { 0, 1, 4, 5 }.Select(n => new Seat
            {
                seat = n, team = n / 4, core = (uint)n + 1, entity = manager.CreateEntity(typeof(AtlasBuilding)),
                faction = "Atlas", profile = "Standard", startingMass = 210, startingEnergy = 720,
                original = Anchor(n), anchor = Anchor(n ^ 4), reference = PointAt(n), spawn = PointAt(n ^ 4)
            }).ToArray();
            var seats = frame.seats.ToDictionary(s => s.seat);
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            using var definitions = UnitCatalogBlob.Create(catalog, Allocator.Persistent);
            var recorder = new Recorder(seats, frame.seats.ToDictionary(s => s.core), definitions);
            int emitted = 0;
            void Observe(uint tick) => recorder.Observe(manager, match, tick, ref emitted);
            void Lose(byte n, uint tick)
            {
                manager.DestroyEntity(seats[n].entity);
                manager.GetBuffer<BattlefieldLoss>(match).Add(new BattlefieldLoss { Seat = n, SimId = seats[n].core });
                Assert.That(recorder.Combat(manager, match, tick), Is.True);
                manager.GetBuffer<BattlefieldLoss>(match).Clear();
                Observe(tick);
            }
            foreach (var s in frame.seats)
            {
                manager.GetBuffer<SeatEconomy>(match).Add(new SeatEconomy { SeatIndex = (byte)s.seat,
                    ActiveExtractors = 1, EnergyGeneration = 15, CoreEnergyGeneration = 5, TotalMassMined = 60.5 });
                manager.GetBuffer<AiDoctrineEvent>(match).Add(new AiDoctrineEvent { SeatIndex = (byte)s.seat,
                    EventKind = AiEventKind.ConstructionOrdered, ActorSimId = s.core, OrderId = 50 + s.core });
            }
            manager.GetBuffer<AiDoctrineEvent>(match).Add(new AiDoctrineEvent { Tick = 90, ActorSimId = 11,
                EventKind = AiEventKind.ObjectiveAssigned, Objective = AiObjectiveKind.Scout, TargetCell = new int2(14, 57) });
            Observe(120);
            var orders = manager.GetBuffer<WorkOrder>(match);
            orders.Add(new WorkOrder { Id = 70, ProducerId = 11, Kind = WorkKind.FactoryUpgrade,
                UpgradeTier = TechTier.T2, Status = WorkStatus.Complete });
            void Produce(byte seat, uint sim, ushort unit, uint at)
            {
                orders.Add(new WorkOrder { SeatIndex = seat, Id = sim, ProducerId = (uint)(11 + seat),
                    Kind = WorkKind.Production, Status = WorkStatus.Complete, UnitId = unit,
                    DeliveredSimId = sim, DeliveredTick = at });
            }
            Produce(0, 100, 111, 1799);
            Produce(4, 104, 111, 1800);
            Observe(1800);
            // 用目录中真实的光束武器合成事件，只核对记录层，不变更阿特拉斯的单位配置。
            Produce(0, 101, beam ? (ushort)202 : (ushort)102, 1801);
            Produce(4, 105, 102, 1801);
            if (beam)
            {
                var sample = new CombatSample { Beam = true, Tick = 1802, Unit = seats[4].core,
                    Collision = ProjectileImpact.Body, Round = new Projectile { SourceId = 101, ShotId = 71 } };
                manager.GetBuffer<CombatSample>(match).Add(sample);
                sample.Collision = ProjectileImpact.Shield;
                manager.GetBuffer<CombatSample>(match).Add(sample);
                recorder.Combat(manager, match, 1802);
                manager.GetBuffer<CombatSample>(match).Clear();
            }
            Observe(1830);
            orders.Add(new WorkOrder { SeatIndex = 1, Id = 72, ProducerId = seats[1].core,
                Kind = WorkKind.CoreSpecialization, Specialization = AtlasCoreForm.Radar, Status = WorkStatus.Complete });
            manager.SetComponentData(seats[1].entity, new AtlasBuilding { CoreForm = AtlasCoreForm.Radar });
            recorder.BeforeCombat(manager);
            Lose(1, 1832);
            recorder.BeforeCombat(manager);
            Lose(5, 2700);
            seats[0].advance.Add(new Move { sim = 100, unit = 111, role = "DirectFrontline",
                depart = 1950, tick = 3000, home = seats[0].spawn, away = seats[4].spawn });
            seats[4].damageDealt = 40;
            if (!beam)
                manager.GetBuffer<ProjectileEvidence>(match).Add(new ProjectileEvidence { Tick = 3600,
                    Shot = 73, Source = 100, Target = seats[4].core, Damage = 40, Kind = ProjectileEvent.Hit });
            Lose(4, 3600);
            foreach (var s in frame.seats)
            {
                uint end = s.seat switch { 1 => 1832u, 4 => 3600u, 5 => 2700u, _ => 0u };
                s.Settle(new SeatState { SeatIndex = (byte)s.seat, TeamIndex = (byte)s.team, EliminationTick = end,
                    LastCoreId = end == 0 ? 0 : s.core, LiveCores = end == 0 ? 1 : 0 }, end == 0 ? 100 : 0);
            }
            return frame;
        }

        // 每个反例从同一份 Unity 序列化结果独立修改。失败时保留临时目录。
        static void ReadBack(Frame frame, params Action<Frame>[] invalid)
        {
            string root = Path.Combine(Path.GetTempPath(), "atlas-series-" + Guid.NewGuid().ToString("N"));
            void Save(string name, Frame value)
            {
                string records = Directory.CreateDirectory(Path.Combine(root, name, "records")).FullName;
                WriteFinal(records, value);
            }
            Save("accept", frame);
            string json = File.ReadAllText(Path.Combine(root, "accept", "records", "final.json"));
            for (int i = 0; i < invalid.Length; i++)
            {
                var copy = JsonUtility.FromJson<Frame>(json);
                invalid[i](copy);
                Save("reject-" + i, copy);
            }

            string config = Path.Combine(CommonGitDirectory(), "phase3-ml-python.txt");
            string python = File.ReadAllText(config).Trim();
            Assert.That(Path.IsPathFullyQualified(python), Is.True);
            var start = new ProcessStartInfo(python,
                $"-I -B -X utf8 scripts/atlas_series_readback.py \"{config}\" \"{root}\" {invalid.Length}")
            {
                WorkingDirectory = Path.GetDirectoryName(Application.dataPath), UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8
            };
            using var process = Process.Start(start);
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            Assert.That(process.ExitCode, Is.Zero, root + Environment.NewLine + error);
            Directory.Delete(root, true);
        }

        [Test]
        public void DeliveryAndObservationTicks()
        {
            var frame = Sample();
            var first = frame.seats[2].completed[0];
            var second = frame.seats[2].completed[1];
            Assert.That((first.delivered, first.tick, second.delivered, second.tick), Is.EqualTo((1800u, 1800u, 1801u, 1830u)));
            ReadBack(frame,
                f => f.seats[2].completed[1].delivered = 1800,
                f => f.seats[2].completed[1].delivered = 1831,
                f => f.seats[2].completed[1].sim = 104);
        }

        [Test]
        public void EarlyEliminationAndCoreLoss()
        {
            var frame = Sample();
            Assert.That(frame.seats[1].economy.Last().tick, Is.EqualTo(1832u));
            Assert.That(frame.seats[3].economy.Last().tick, Is.EqualTo(2700u));
            ReadBack(frame,
                f => f.seats[1].lostCore = 0,
                f => f.seats[3].eliminated++,
                f => f.seats[1].economy.Last().tick++,
                f => { f.tick++; f.seats[0].economy.Last().tick++; },
                f =>
                {
                    var last = f.seats[0];
                    last.live = 0;
                    last.hp = 0;
                    last.lostCore = last.lastCore = last.core;
                    last.lost = last.eliminated = f.tick;
                },
                f => f.seats[0].hp = 0);
        }

        [Test]
        public void SpecializationBeforeLoss()
        {
            var frame = Sample();
            var seat = frame.seats[1];
            Assert.That((seat.completed.Single().tick, seat.coreForm), Is.EqualTo((seat.lost, "Radar")));
            ReadBack(frame,
                f => f.seats[1].coreForm = "Ordinary",
                f => f.seats[1].completed[0].producer = 1,
                f => f.seats[1].completed[0].tick++);
        }

        [Test]
        public void TaskAndWinnerEvidence()
        {
            var frame = Sample();
            Assert.That(frame.seats[0].tasks.Single().task, Is.EqualTo("Scout"));
            ReadBack(frame,
                f => f.seats[0].tasks[0].actor = 0,
                f => f.seats[0].tasks[0].task = "",
                f => f.seats[0].tasks[0].tick = 3601,
                f => f.seats[1].decisions.Clear(),
                f => f.winner = 1,
                f => f.seats[0].advance.Clear(),
                f => f.seats[0].hits.Clear());
        }

        [Test]
        public void BeamAndProjectileSources()
        {
            var beam = Sample(true);
            var hit = beam.seats[0].hits.Single();
            Assert.That((hit.kind, hit.tick, hit.source, hit.shot), Is.EqualTo(("BeamBody", 1802u, 101u, 71u)));
            ReadBack(beam,
                f => f.seats[0].hits[0].source = 100,
                f => f.seats[0].hits[0].tick = 1800,
                f => f.seats[0].hits[0].damage = 0);
            var projectile = Sample();
            Assert.That(projectile.seats[0].hits.Single().kind, Is.EqualTo("Projectile"));
            ReadBack(projectile,
                f => f.seats[0].hits[0].source = 0,
                f => f.seats[0].hits[0].source = 104,
                f => f.seats[0].hits[0].shot = 0,
                f => f.seats[0].hits[0].target = 2,
                f => f.seats[0].hits[0].tick = 1798);
        }

        [Test]
        public void RejectsTruncationAndWrongOpening()
        {
            ReadBack(Sample(),
                f => { f.tick = f.ticks; f.finished = false; f.winner = -1;
                    f.stop = Stop(new MatchState { Tick = f.tick }, f.ticks, long.MaxValue); },
                f => { f.finished = false; f.winner = -1;
                    f.stop = Stop(new MatchState { Tick = f.tick }, f.ticks, 0); },
                f => f.opening = "Legacy",
                f => f.seats[0].profile = "Seeded",
                f => f.seed = 73,
                f => f.position = "original",
                f => f.seats[0].anchor = f.seats[0].original,
                f => f.seats[0].spawn = f.seats[0].reference,
                f => f.tested = new string('b', 40));
        }
    }
}
