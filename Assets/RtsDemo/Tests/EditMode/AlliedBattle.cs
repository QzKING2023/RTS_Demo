using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    internal sealed partial class AlliedReplay
    {
        sealed class Activity
        {
            public readonly HashSet<uint> Shooters = new();
            public uint FirstShot, LastShot, LastHit, FirstAttack, FirstSupport, Decision;
            public int Total, Advance, Hold, Assemble, Defend, Scout, Other;

            public void Reset() => Total = Advance = Hold = Assemble = Defend = Scout = Other = 0;

            public void Assign(AtlasTacticalDecision d)
            {
                if (d.Tick != Decision)
                {
                    Decision = d.Tick;
                    Reset();
                }
                Total++;
                switch (d.Task)
                {
                    case AtlasTacticalTask.Advance:
                    case AtlasTacticalTask.Flank:
                        Advance++;
                        if (FirstAttack == 0) FirstAttack = d.Tick;
                        break;
                    case AtlasTacticalTask.Hold: Hold++; break;
                    case AtlasTacticalTask.Assemble: Assemble++; break;
                    case AtlasTacticalTask.Defend: Defend++; break;
                    case AtlasTacticalTask.Scout:
                    case AtlasTacticalTask.ScoutRoute:
                    case AtlasTacticalTask.Patrol: Scout++; break;
                    default:
                        Other++;
                        if (d.Task == AtlasTacticalTask.Support && FirstSupport == 0) FirstSupport = d.Tick;
                        break;
                }
            }
        }

        struct Launch
        {
            public uint Tick, Source, OriginalTarget, Accepted, Order, Arrival, OnSite;
            public byte Seat;
            public AtlasTacticalTask Task;
            public int Wave;
        }

        readonly Activity[] activityBySeat = new Activity[MatchLaunchConfig.SeatCount];
        readonly Dictionary<uint, Launch> flying = new();
        readonly HashSet<uint> landed = new();
        readonly Dictionary<byte, uint> cores = new();
        readonly Dictionary<byte, Unity.Mathematics.float2> coreSites = new();
        readonly Dictionary<uint, float> health = new();
        readonly List<uint> buildings = new();
        readonly Stopwatch clock = Stopwatch.StartNew();
        StreamWriter shots, assets, ledger, watch;
        BlobAssetReference<UnitCatalogBlob> catalog;

        void OpenBattle()
        {
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            foreach (var i in settlement.Seats.Keys) activityBySeat[i] = new Activity();
            shots = files.Table("shots", "tick,seat,kind,shot,id,target,x,y,tx,ty,contact,damage,destroyed,impact,px,py,height,splash,fired,aim,team,order,arrived,onSite,task,wave,accepted");
            assets = files.Table("assets", "tick,seat,action,id,unit,x,y,shooter,damage,shot,killed");
            ledger = files.Table("ledger", "tick,seat,mass,stored,energyGenerated,energyStock,massStall,energyStall,eliminated");
            watch = files.Table("watch", "tick,seat,built,lost,damage,income,stock,aliveCoreHp,activity,advance,hold,assemble,defend,scout,other,lastShot,lastHit,shooters,elapsed");
        }

        void Born(uint tick, uint id)
        {
            var (entity, seat, type) = roster[id];
            var def = catalog.Value.GetByIndex(type.CatalogIndex);
            var kind = type.IsStructure ? "building" : !type.IsCommandCore &&
                (def.Weapon.Mode != WeaponMode.None || type.Role == TacticalRole.ReconSensor) ? "mobile" : "other";
            candidate.WriteLine($"born,{tick},{seat},{id},{kind},{type.UnitId}");
            if (!type.IsStructure && !type.IsCommandCore) return;
            if (type.IsCommandCore) cores.Add(seat, id);
            buildings.Add(id);
            var p = manager.GetComponentData<UnitPose>(entity).Position;
            if (type.IsCommandCore) coreSites.Add(seat, p);
            assets.WriteLine(Csv($"{tick},{seat},born,{id},{type.UnitId},{p.x:R},{p.y:R},0,0,0,False"));
        }

        Launch Fired(uint tick, byte seat, uint source, uint target)
        {
            if (!roster.TryGetValue(source, out var actor) || actor.Seat != seat)
                throw new InvalidDataException($"第 {tick} 刻火力来源 {source} 与席位 {seat} 不符。");
            var a = activityBySeat[seat];
            a.Shooters.Add(source);
            if (a.FirstShot == 0) a.FirstShot = tick;
            a.LastShot = tick;
            duty.TryGetValue(source, out var d);
            serving.TryGetValue(source, out var m);
            // 上一条命令可能仍在，已经撤回的支援不得认领新战果。
            if (d.Task == AtlasTacticalTask.Support && m == null) d = default;
            return new Launch
            {
                Tick = tick, Seat = seat, Source = source, OriginalTarget = target, Order = d.Tick,
                Task = d.Task, Wave = d.Choice.Wave, Accepted = m?.Accepted.Tick ?? 0,
                Arrival = m?.Arrived ?? 0, OnSite = m?.OnSite ?? 0
            };
        }

        void Record(ProjectileEvidence p, string kind, Launch launch)
        {
            if (p.Seat != launch.Seat || p.Source != launch.Source || p.Tick < launch.Tick)
                throw new InvalidDataException($"第 {p.Tick} 刻弹体 {p.Shot} 的归属与发射时不符。");
            var team = settlement.Seats[p.Seat].TeamIndex;
            shots.WriteLine(Csv($"{p.Tick},{p.Seat},{kind},{p.Shot},{p.Source},{p.Target},{p.Origin.x:R},{p.Origin.y:R},{p.Position.x:R},{p.Position.y:R},{(byte)p.Contact},{p.Damage:R},{p.Destroyed},{p.Impact},{p.Point.x:R},{p.Point.z:R},{p.Point.y:R},{p.Splash},{launch.Tick},{launch.OriginalTarget},{team},{launch.Order},{launch.Arrival},{launch.OnSite},{launch.Task},{launch.Wave},{launch.Accepted}"));
            if (p.Kind != ProjectileEvent.Hit || p.Damage <= 0) return;
            activityBySeat[p.Seat].LastHit = p.Tick;
            var victim = roster[p.Target];
            if (victim.Type.IsStructure || victim.Type.IsCommandCore)
                assets.WriteLine(Csv($"{p.Tick},{victim.Seat},hit,{p.Target},{victim.Type.UnitId},{p.Position.x:R},{p.Position.y:R},{p.Source},{p.Damage:R},{p.Shot},{p.Destroyed}"));
        }

        void Battle(MatchState state)
        {
            uint t = state.Tick;
            foreach (var p in Rows<ProjectileEvidence>())
            {
                if (p.Kind == ProjectileEvent.Launch)
                    flying.Add(p.Shot, Fired(t, p.Seat, p.Source, p.Target));
                else landed.Add(p.Shot);
                Record(p, format == null ? p.Kind.ToString() : format.Label(p.Kind), flying[p.Shot]);
                if (p.Kind == ProjectileEvent.Launch || p.Damage > 0)
                    candidate.WriteLine(Csv($"shot,{t},{p.Seat},{p.Source},{p.Kind},{p.Shot},{p.Target},{p.Damage:R}"));
            }
            foreach (var e in Rows<ProjectileEnd>())
            {
                landed.Add(e.Shot);
                Record(new ProjectileEvidence
                {
                    Tick = e.Tick, Seat = e.Seat, Shot = e.Shot, Source = e.Source, Target = e.Target,
                    Origin = e.Origin, Position = e.Position, Point = e.Point, Impact = e.Impact, Contact = e.Contact
                }, format == null ? e.Impact.ToString() : format.Label(e.Impact), flying[e.Shot]);
            }
            // 同一落点可能产生多条范围伤害，收齐后才释放弹号。
            foreach (var id in landed) flying.Remove(id);
            landed.Clear();
            foreach (var b in Rows<LaserLance>())
            {
                if (b.Tick != t) continue;
                var launch = Fired(t, b.SeatIndex, b.SourceId, b.HitId);
                candidate.WriteLine($"shot,{t},{b.SeatIndex},{b.SourceId},Launch,{b.ShotId},{b.HitId},0");
                Record(new ProjectileEvidence
                {
                    Tick = t, Seat = b.SeatIndex, Shot = b.ShotId, Source = b.SourceId, Target = b.HitId,
                    Origin = b.Start.xz, Position = b.End.xz, Point = b.End
                }, "Beam", launch);
            }
            var coreLost = 0;
            foreach (var l in Rows<BattlefieldLoss>())
            {
                if (cores[l.Seat] == l.SimId) coreLost |= 1 << l.Seat;
                candidate.WriteLine($"loss,{t},{l.Seat},{l.SimId}");
                files.Row("losses", "tick,seat,id,x,y,mass", $"{t},{l.Seat},{l.SimId},{l.Position.x:R},{l.Position.y:R},{l.Mass:R}");
            }
            int aliveTeams = 0;
            foreach (var seat in Rows<SeatState>())
            {
                if (seat.LiveCores > 0) aliveTeams |= 1 << seat.TeamIndex;
                if (t == 0 || t != seat.EliminationTick) continue;
                if (seat.LiveCores != 0 || (coreLost & (1 << seat.SeatIndex)) == 0)
                    throw new InvalidDataException($"第 {t} 刻席位 {seat.SeatIndex} 出局，没有对应的最后一座核心战损。");
                activityBySeat[seat.SeatIndex].Reset();
                candidate.WriteLine($"eliminated,{t},{seat.SeatIndex},0");
            }
            if (state.Finished ? coreLost == 0 || state.WinningTeam is < 0 or > 1 || aliveTeams != 1 << state.WinningTeam
                               : aliveTeams != 3 || state.WinningTeam != -1)
                throw new InvalidDataException($"第 {t} 刻的两队核心存活情况与对局状态或胜方不符。");
            Facilities(state);
            if (t % 300 != 0 && !state.Finished && t != limit) return;
            foreach (var s in Rows<SeatLedger>())
            {
                var i = s.SeatIndex;
                var row = settlement.Seats[i];
                var e = row.End;
                var a = activityBySeat[i];
                candidate.WriteLine(Csv($"total,{t},{i},{s.TotalDamageDealt:R}"));
                ledger.WriteLine(Csv($"{t},{i},{e.TotalMassGenerated:R},{e.MassStored:R},{e.TotalEnergyGenerated:R},{e.EnergyStored:R},{e.MassStallTicks},{e.EnergyStallTicks},{row.EliminationTick}"));
                watch.WriteLine(Invariant($"{t},{i},{s.UnitsBuilt},{s.Lost},{s.TotalDamageDealt:R},{e.TotalMassGenerated:R},{e.MassStored:R},{health[cores[i]]:R},{a.Total},{a.Advance},{a.Hold},{a.Assemble},{a.Defend},{a.Scout},{a.Other},{a.LastShot},{a.LastHit},{a.Shooters.Count},{clock.Elapsed.TotalSeconds:0.0}"));
            }
        }

        void Facilities(MatchState state)
        {
            for (int i = buildings.Count - 1; i >= 0; i--)
            {
                var id = buildings[i];
                var (entity, seat, type) = roster[id];
                float hp = manager.HasComponent<Health>(entity) ? manager.GetComponentData<Health>(entity).Current : 0;
                if (health.TryGetValue(id, out float before) && hp == before && !state.Finished && state.Tick != limit) continue;
                health[id] = hp;
                files.Row("facilities", "tick,seat,id,unit,hp", $"{state.Tick},{seat},{id},{type.UnitId},{hp:R}");
                if (type.IsCommandCore)
                {
                    var row = settlement.Seats[seat];
                    files.Row("cores", "tick,seat,team,id,live,hp,eliminated",
                        $"{state.Tick},{seat},{row.TeamIndex},{id},{(hp > 0 ? 1 : 0)},{hp:R},{row.EliminationTick}");
                }
                if (hp <= 0) buildings.RemoveAt(i);
            }
        }
    }
}
