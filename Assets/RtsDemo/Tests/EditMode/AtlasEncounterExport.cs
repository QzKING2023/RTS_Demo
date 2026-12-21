using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    // Test-only omniscient record. Sample after settlement, never during the decision.
    internal sealed class AtlasEncounterExport : IDisposable
    {
        readonly Dictionary<string, StreamWriter> tables = new();
        readonly string directory;
        int emitted;
        bool wroteMap;

        public bool Enabled => directory != null;

        public AtlasEncounterExport(string name, bool duel = false)
        {
            var root = Environment.GetEnvironmentVariable("RTS_ATLAS_REPLAY_DIR");
            if (string.IsNullOrWhiteSpace(root)) return;
            // The original replay reader treats every child as a full encounter.
            if (duel) root = new DirectoryInfo(root).FullName.TrimEnd(Path.DirectorySeparatorChar) + "-duels";
            directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        }

        public static void Attach(EntityManager manager, Entity match)
        {
            AtlasTacticalTrace.Attach(manager, match);
            if (!manager.HasBuffer<ProjectileEvidence>(match)) manager.AddBuffer<ProjectileEvidence>(match);
            if (!manager.HasBuffer<ProjectileEnd>(match)) manager.AddBuffer<ProjectileEnd>(match);
            if (!manager.HasBuffer<BattlefieldLoss>(match)) manager.AddBuffer<BattlefieldLoss>(match);
        }

        public void Dispose()
        {
            foreach (var file in tables.Values) file.Dispose();
        }

        public string Digest(string name)
        {
            var file = tables[name];
            file.Flush();
            var stream = file.BaseStream;
            stream.Position = 0;
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        public void Row(string name, string columns, FormattableString value)
        {
            if (!Enabled) return;
            if (!tables.TryGetValue(name, out var file))
            {
                file = new StreamWriter(File.Open(Path.Combine(directory, name + ".csv"), FileMode.CreateNew));
                file.WriteLine(columns);
                tables.Add(name, file);
            }
            file.WriteLine(Invariant(value));
        }

        void Terrain(EntityManager manager)
        {
            using var q = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            ref var map = ref q.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            for (int i = 0; i < map.Cells.Length; i++)
            {
                var cell = map.Cells[i];
                Row("terrain", "x,y,size,tier,ramp",
                    $"{i % map.Size.x},{i / map.Size.x},{map.CellSize:R},{cell.Tier},{cell.Ramp}");
            }
            for (int i = 0; i < map.MassDeposits.Length; i++)
                Row("deposits", "x,y", $"{map.MassDeposits[i].x},{map.MassDeposits[i].y}");
            wroteMap = true;
        }

        static string Observation(AtlasTacticalObservation a) =>
            Invariant($"{a.ObservedTick},{(byte)a.Mask},{a.History},{a.Position.x:R},{a.Position.y:R},{a.Velocity.x:R},{a.Velocity.y:R},{a.UnitId},{a.Health:R},{a.Elevation:R}");

        static string Order(LandOrder a) =>
            Invariant($"{a.HasGoal},{a.GoalCell.x},{a.GoalCell.y},{a.HasDestination},{a.Destination.x:R},{a.Destination.y:R}");

        const string Intel = "observed,mask,history,ix,iy,vx,vy,unit,hp,height";

        internal const string InvestmentColumns = "colossusExitX,colossusExitY,travelSeconds,reserveMass,reserveEnergy,homeGuards," +
            "arrivalSeconds,supportSeconds,siegeX,siegeY,siegeObservedTick";

        internal static string Investment(in AtlasFactoryDecision d) =>
            Invariant($"{d.ColossusExit.x:R},{d.ColossusExit.y:R},{d.TravelSeconds:R},{d.ReinforcementReserve.x:R},{d.ReinforcementReserve.y:R},{d.HomeGuards},{d.ArrivalSeconds:R},{d.SupportSeconds:R},{d.SiegePosition.x:R},{d.SiegePosition.y:R},{d.SiegeObservedTick}");

        void Factory(EntityManager manager, Entity match)
        {
            if (!manager.HasBuffer<AtlasFactoryDecision>(match)) return;
            var options = manager.GetBuffer<AtlasFactoryOption>(match, true);
            foreach (var f in manager.GetBuffer<AtlasFactoryDecision>(match, true))
            {
                Row("factory", "tick,seat,id,order,task,action,unit,committedMass,committedEnergy,availableMass,availableEnergy,legal,excluded,command," + InvestmentColumns,
                    $"{f.Tick},{f.Seat},{f.Factory},{f.CurrentOrder},{f.Task},{f.Choice.Action},{f.Choice.Product},{f.Committed.x:R},{f.Committed.y:R},{f.Available.x:R},{f.Available.y:R},{f.CandidateCount},{f.ExcludedCount},{f.CommandIndex},{Investment(f)}");
                for (int i = 0; i < f.CandidateCount + f.ExcludedCount; i++)
                {
                    var option = options[f.Start + i];
                    Row("factoryOptions", "tick,seat,id,n,action,unit,exclusion,risk,preference,utility,x,y,tier,costMass,costEnergy",
                        $"{f.Tick},{f.Seat},{f.Factory},{i},{option.Action},{option.Product},{option.Exclusion},{(ushort)option.Risk},{option.Preference},{option.Utility},{option.Position.x:R},{option.Position.y:R},{option.Tier},{option.Cost.x:R},{option.Cost.y:R}");
                }
            }
        }

        public void Combat(EntityManager manager, Entity match, uint t)
        {
            const string shots = "tick,seat,kind,shot,id,target,x,y,tx,ty,contact,damage,destroyed,impact,px,py,height,splash";
            foreach (var s in manager.GetBuffer<ProjectileEvidence>(match, true))
                Row("shots", shots,
                    $"{s.Tick},{s.Seat},{s.Kind},{s.Shot},{s.Source},{s.Target},{s.Origin.x:R},{s.Origin.y:R},{s.Position.x:R},{s.Position.y:R},{(byte)s.Contact},{s.Damage:R},{s.Destroyed},{s.Impact},{s.Point.x:R},{s.Point.z:R},{s.Point.y:R},{s.Splash}");
            foreach (var s in manager.GetBuffer<ProjectileEnd>(match, true))
                Row("shots", shots,
                    $"{s.Tick},{s.Seat},{s.Impact},{s.Shot},{s.Source},{s.Target},{s.Origin.x:R},{s.Origin.y:R},{s.Position.x:R},{s.Position.y:R},{(byte)s.Contact},0,False,{s.Impact},{s.Point.x:R},{s.Point.z:R},{s.Point.y:R},False");
            if (manager.HasBuffer<BattlefieldLoss>(match))
                foreach (var l in manager.GetBuffer<BattlefieldLoss>(match, true))
                    Row("losses", "tick,seat,id,x,y,mass", $"{t},{l.Seat},{l.SimId},{l.Position.x:R},{l.Position.y:R},{l.Mass:R}");
        }

        public void Tactics(EntityManager manager, Entity match, uint t, bool duel)
        {
            foreach (var o in manager.GetBuffer<AtlasTacticalOption>(match, true))
                Row("options", "tick,seat,n,id,task,reason,eligible,route,wave,seconds,mine,mx,my,gx,gy,precise,dx,dy," + Intel + ",focus",
                    $"{t},{o.Seat},{o.Ordinal},{o.Actor},{o.Task},{o.Reason},{o.Eligible},{o.Route},{o.Wave},{o.TravelSeconds:R},{o.HasMine},{o.Mine.x},{o.Mine.y},{o.Goal.x},{o.Goal.y},{o.HasDestination},{o.Destination.x:R},{o.Destination.y:R},{Observation(o.Observation)},{o.FocusVisibleCore}");
            const string commands = "tick,seat,n,id,x,y,written,old,ox,oy,oldPrecise,odx,ody,goal,gx,gy,precise,dx,dy,focus,fx,fy,oldFocus,ofx,ofy";
            foreach (var d in manager.GetBuffer<AtlasTacticalDecision>(match, true))
            {
                // 绕路时实际命令可能只到中间路点。候选目标按序号回查，不能拿实际指令覆盖。
                var choice = d.Choice;
                string detail = duel ? Invariant($",{d.Task},{d.Reason},{choice.Route},{choice.Wave},{Observation(choice.Observation)}") : "";
                Row("orders", duel ? commands + ",task,reason,route,wave," + Intel : commands,
                    $"{t},{d.Seat},{choice.Ordinal},{d.Actor},{d.Position.x:R},{d.Position.y:R},{d.Written},{Order(d.Previous)},{Order(d.Command)},{d.Command.FocusVisibleCore},{d.Command.CorePosition.x:R},{d.Command.CorePosition.y:R},{d.Previous.FocusVisibleCore},{d.Previous.CorePosition.x:R},{d.Previous.CorePosition.y:R}{detail}");
            }
        }

        public void Sample(EntityManager manager, Entity match)
        {
            if (directory == null) return;
            if (!wroteMap) Terrain(manager);
            Factory(manager, match);
            var state = manager.GetComponentData<MatchState>(match);
            uint t = state.Tick;
            foreach (var a in manager.GetBuffer<AtlasTacticalObservation>(match, true))
                Row("contacts", "tick,seat," + Intel, $"{t},{a.Seat},{Observation(a)}");
            Tactics(manager, match, t, duel: false);
            Combat(manager, match, t);
            if (manager.HasBuffer<AiDoctrineEvent>(match))
            {
                var events = manager.GetBuffer<AiDoctrineEvent>(match, true);
                while (emitted < events.Length)
                {
                    var e = events[emitted++];
                    Row("events", "tick,seat,event,id,x,y,unit,order,task,reason,observed,mask,fields,mine,mx,my,route,wave,ix,iy,history",
                        $"{e.Tick},{e.SeatIndex},{e.EventKind},{e.ActorSimId},{e.Position.x:R},{e.Position.y:R},{e.UnitId},{e.OrderId},{e.Task},{e.Reason},{e.ObservedTick},{(byte)e.IntelMask},{(byte)e.ValidFields},{e.HasMine},{e.Mine.x},{e.Mine.y},{e.Route},{e.Wave},{e.IntelPosition.x:R},{e.IntelPosition.y:R},{e.HistoricalIntel}");
                }
            }
            if (manager.HasBuffer<DepositSettlement>(match))
                foreach (var m in manager.GetBuffer<DepositSettlement>(match, true))
                    Row("income", "tick,seat,id,mx,my,mass,order",
                        $"{t},{m.SeatIndex},{m.SimId},{m.Cell.x},{m.Cell.y},{m.Mass:R},{m.CompletedOrderId}");
            if (manager.HasBuffer<ProductionDelivery>(match))
                foreach (var p in manager.GetBuffer<ProductionDelivery>(match, true))
                    Row("products", "tick,order,id", $"{t},{p.OrderId},{p.SimId}");
            if (manager.HasBuffer<SeatEconomy>(match))
                foreach (var e in manager.GetBuffer<SeatEconomy>(match, true))
                    Row("stores", "tick,seat,mass,energy,spend,power,stalled",
                        $"{t},{e.SeatIndex},{e.MassStored:R},{e.EnergyStored:R},{e.MassSpent:R},{e.EnergySpent:R},{e.EnergyStalled}");
            if (manager.HasBuffer<WorkOrder>(match))
                foreach (var o in manager.GetBuffer<WorkOrder>(match, true))
                    if (o.Status <= WorkStatus.Paused || t % 15 == 0 || state.Finished)
                        Row("work", "tick,seat,order,producer,unit,kind,status,progress,mass,energy",
                            $"{t},{o.SeatIndex},{o.Id},{o.ProducerId},{o.UnitId},{o.Kind},{o.Status},{o.Progress:R},{o.InvestedMass:R},{o.InvestedEnergy:R}");

            using var units = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose), typeof(Health), typeof(SimId));
            using var entities = units.ToEntityArray(Allocator.Temp);
            foreach (var u in entities)
            {
                var pose = manager.GetComponentData<UnitPose>(u);
                var id = manager.GetComponentData<SimId>(u).Value;
                var identity = manager.GetComponentData<UnitIdentity>(u);
                var owner = manager.GetComponentData<UnitSeatTeam>(u);
                var hp = manager.GetComponentData<Health>(u).Current;
                Row("positions", "tick,seat,id,unit,role,x,y,hp",
                    $"{t},{owner.SeatIndex},{id},{identity.UnitId},{identity.Role},{pose.Position.x:R},{pose.Position.y:R},{hp:R}");
            }
        }
    }
}
