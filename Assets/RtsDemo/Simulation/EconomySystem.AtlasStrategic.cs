using RtsDemo.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal static class SubmarineWork
    {
        internal static bool Moving(in LandOrder order, float2 position, float cellSize) =>
            order.HasGoal && math.distancesq(position, LandCombatSystem.OrderPoint(order, cellSize)) > 1e-10f;

        internal static bool Active(in AtlasSubmarineStrategicState sub) =>
            sub.Refitting && !sub.RefitPaused || sub.ProducingMissile && !sub.ProductionPaused;

        internal static void Pause(ref AtlasSubmarineStrategicState sub)
        {
            if (sub.Refitting) sub.RefitPaused = true;
            if (sub.ProducingMissile) sub.ProductionPaused = true;
            sub.ResumeRequested = false;
        }
    }

    public partial struct EconomySystem
    {
        private static bool StrategicReady(in Participant unit, in AtlasFrame frame) =>
            unit.Alive && unit.Definition.Identity.Faction == Faction.Atlas && !unit.Building.IsSite &&
            unit.Building.IsDeployed && !frame.Egress.HasComponent(unit.Entity);

        private bool HasNavalProduction(in AtlasFrame frame, byte seat)
        {
            for (int i = firstMember[seat]; i >= 0; i = nextMember[i])
            {
                ref var unit = ref participants.ElementAt(i);
                if (frame.Factories.TryGetComponent(unit.Entity, out var factory) && !factory.Retooling &&
                    factory.BaseTier >= TechTier.T3 && factory.ActiveModule == FactoryModuleKind.Naval &&
                    frame.Identities[unit.Entity].Tier >= TechTier.T3 && StrategicReady(unit, frame)) return true;
            }
            return false;
        }

        private void ProcessStrategicCommands(ref AtlasFrame frame, DynamicBuffer<AtlasStrategicCommand> commands)
        {
            commands.AsNativeArray().Sort();
            int launches = 0;
            for (int i = 0; i < commands.Length; i++)
            {
                var cmd = commands[i];
                if (cmd.Kind == AtlasStrategicCommandKind.LaunchMissile)
                {
                    commands[launches++] = cmd;
                    continue;
                }
                if (!byId.TryGetValue(cmd.ActorSimId, out int index)) continue;
                ref var unit = ref participants.ElementAt(index);
                if (unit.Owner.SeatIndex != cmd.SeatIndex || !StrategicReady(unit, frame)) continue;
                var actor = unit.Entity;
                if (frame.Silos.TryGetComponent(actor, out var silo))
                {
                    switch (cmd.Kind)
                    {
                        case AtlasStrategicCommandKind.ProduceMissile when silo.LoadedMissiles == 0:
                            silo.ProducingMissile = true;
                            silo.Paused = false;
                            silo.ResumeRequested = cmd.ResumeRequested;
                            break;
                        case AtlasStrategicCommandKind.CancelProduction:
                            silo.ProducingMissile = silo.Paused = silo.ResumeRequested = false;
                            silo.CompletedSeconds = silo.ProductionProgress = silo.InvestedMass = silo.InvestedEnergy = 0;
                            break;
                        case AtlasStrategicCommandKind.PauseStrategicWork:
                            silo.Paused = true;
                            silo.ResumeRequested = false;
                            break;
                    }
                    frame.Silos[actor] = silo;
                }
                else if (frame.Submarines.TryGetComponent(actor, out var sub))
                {
                    switch (cmd.Kind)
                    {
                        case AtlasStrategicCommandKind.StartSubRefit when !sub.RefitUnlocked &&
                            HasNavalProduction(frame, cmd.SeatIndex):
                            sub.Refitting = true;
                            sub.RefitPaused = false;
                            sub.ResumeRequested = cmd.ResumeRequested;
                            break;
                        case AtlasStrategicCommandKind.CancelSubRefit when !sub.RefitUnlocked:
                            sub.Refitting = sub.RefitPaused = sub.ResumeRequested = false;
                            sub.RefitCompletedSeconds = sub.RefitProgress = sub.RefitInvestedMass = sub.RefitInvestedEnergy = 0;
                            break;
                        case AtlasStrategicCommandKind.ProduceMissile when sub.RefitUnlocked &&
                            !sub.Refitting && sub.LoadedMissiles == 0:
                            sub.ProducingMissile = true;
                            sub.ProductionPaused = false;
                            sub.ResumeRequested = cmd.ResumeRequested;
                            break;
                        case AtlasStrategicCommandKind.CancelProduction:
                            sub.ProducingMissile = sub.ProductionPaused = sub.ResumeRequested = false;
                            sub.CompletedSeconds = sub.ProductionProgress = sub.InvestedMass = sub.InvestedEnergy = 0;
                            break;
                        case AtlasStrategicCommandKind.PauseStrategicWork:
                            SubmarineWork.Pause(ref sub);
                            break;
                    }
                    frame.Submarines[actor] = sub;
                }
            }
            commands.ResizeUninitialized(launches);
        }

        private void QuoteStrategicWork(ref AtlasFrame frame, byte seat)
        {
            for (int i = firstMember[seat]; i >= 0; i = nextMember[i])
            {
                ref var unit = ref participants.ElementAt(i);
                var actor = unit.Entity;
                ushort id = unit.Definition.Identity.UnitId;
                if (!AtlasStrategicRules.TryGetMissileProduction(id, out float mass, out float energy, out float seconds)
                    || !StrategicReady(unit, frame)) continue;
                double completed;
                float2 paid;
                bool resume;
                if (frame.Silos.TryGetComponent(actor, out var silo))
                {
                    if (!silo.ProducingMissile || silo.Paused || silo.LoadedMissiles != 0 ||
                        !frame.Consumers.TryGetComponent(actor, out var power) || power.Paused || power.Suspended ||
                        unit.Connection.Disconnected) continue;
                    completed = silo.CompletedSeconds;
                    paid = new float2(silo.InvestedMass, silo.InvestedEnergy);
                    resume = silo.ResumeRequested;
                }
                else if (frame.Submarines.TryGetComponent(actor, out var sub) && SubmarineWork.Active(sub))
                {
                    if (SubmarineWork.Moving(frame.LandOrders[actor], unit.Pose.Position, frame.CellSize) ||
                        sub.Refitting && !HasNavalProduction(frame, seat))
                    {
                        SubmarineWork.Pause(ref sub);
                        frame.Submarines[actor] = sub;
                        continue;
                    }
                    resume = sub.ResumeRequested;
                    if (sub.Refitting && !sub.RefitUnlocked)
                    {
                        mass = AtlasStrategicRules.SubmarineRefitMassCost;
                        energy = AtlasStrategicRules.SubmarineRefitEnergyCost;
                        seconds = AtlasStrategicRules.SubmarineRefitSeconds;
                        completed = sub.RefitCompletedSeconds;
                        paid = new float2(sub.RefitInvestedMass, sub.RefitInvestedEnergy);
                    }
                    else if (sub.RefitUnlocked && sub.LoadedMissiles == 0)
                    {
                        completed = sub.CompletedSeconds;
                        paid = new float2(sub.InvestedMass, sub.InvestedEnergy);
                    }
                    else continue;
                }
                else continue;

                // 逐刻按累计应付额补差，避免数千次单精度累加把尾款推到额外一刻。
                double next = math.min(seconds, completed + 1d / MatchState.TickRate);
                if (seconds - next < 1e-9) next = seconds;
                float2 cost = new float2((float)(mass * next / seconds), (float)(energy * next / seconds)) - paid;
                var definition = unit.Definition;
                definition.Combat.MassCost = mass;
                definition.Combat.EnergyCost = energy;
                definition.Combat.BuildTime = seconds;
                requests.Add(new Request
                {
                    Valid = true, StrategicWork = true, ResumeRequested = resume, OrderIndex = -1,
                    Producer = i, Target = actor, Power = 1, Definition = definition,
                    Progress = (float)((next - completed) / seconds), Mass = cost.x, Energy = cost.y
                });
            }
        }

        private static bool PayStrategicWork(in Request request, ref double completed, ref float progress,
            ref float mass, ref float energy)
        {
            double duration = request.Definition.Combat.BuildTime;
            completed += math.min(1d / MatchState.TickRate, duration - completed) * request.Paid;
            mass += request.Mass * request.Paid;
            energy += request.Energy * request.Paid;
            if (duration - completed < 1e-9) completed = duration;
            progress = (float)(completed / duration);
            return completed >= duration;
        }

        private static void ApplyStrategicWork(ref AtlasFrame frame, in Request request)
        {
            var actor = request.Target;
            if (frame.Silos.TryGetComponent(actor, out var silo))
            {
                silo.ResumeRequested = false;
                if (PayStrategicWork(request, ref silo.CompletedSeconds, ref silo.ProductionProgress,
                    ref silo.InvestedMass, ref silo.InvestedEnergy))
                {
                    silo.LoadedMissiles = 1;
                    silo.ProducingMissile = silo.Paused = false;
                    silo.CompletedSeconds = silo.ProductionProgress = silo.InvestedMass = silo.InvestedEnergy = 0;
                }
                frame.Silos[actor] = silo;
                return;
            }
            var sub = frame.Submarines[actor];
            sub.ResumeRequested = false;
            if (sub.Refitting)
            {
                if (PayStrategicWork(request, ref sub.RefitCompletedSeconds, ref sub.RefitProgress,
                    ref sub.RefitInvestedMass, ref sub.RefitInvestedEnergy))
                {
                    sub.RefitUnlocked = true;
                    sub.Refitting = sub.RefitPaused = false;
                }
            }
            else if (PayStrategicWork(request, ref sub.CompletedSeconds, ref sub.ProductionProgress,
                ref sub.InvestedMass, ref sub.InvestedEnergy))
            {
                sub.LoadedMissiles = 1;
                sub.ProducingMissile = sub.ProductionPaused = false;
                sub.CompletedSeconds = sub.ProductionProgress = sub.InvestedMass = sub.InvestedEnergy = 0;
            }
            frame.Submarines[actor] = sub;
        }
    }
}
