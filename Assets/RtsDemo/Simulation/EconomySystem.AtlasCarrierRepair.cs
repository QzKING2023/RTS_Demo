using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // 单精度生命值连续累加数千次会多修一刻。仅在停靠期间保留舍入余量。
    internal struct CarrierRepairRemainder : IComponentData
    {
        public double Health;
    }

    public partial struct EconomySystem
    {
        private static bool LeavingDeck(ref AtlasFrame frame, in Participant carrier,
            in AtlasCarrierState state, uint aircraft)
        {
            if (state.Phase == AtlasCarrierPhase.Launching && state.ActiveAircraftSimId == aircraft) return true;
            foreach (var entry in frame.Launches[carrier.Entity])
                if (entry.AircraftSimId == aircraft) return true;

            // 经济结算先于战斗，强制出动的当刻就停止扣费。
            if (frame.CarrierCommands.IsCreated)
                foreach (var command in frame.CarrierCommands)
                    if (command.Kind == AtlasCarrierCommandKind.ForceLaunch &&
                        command.SeatIndex == carrier.Owner.SeatIndex && command.CarrierSimId == carrier.Id &&
                        (command.AircraftSimId == 0 || command.AircraftSimId == aircraft)) return true;
            return false;
        }

        private void QuoteAtlasCarrierRepairs(ref AtlasFrame frame, byte seatIndex, ref UnitCatalogBlob catalog)
        {
            for (int i = firstMember[seatIndex]; i >= 0; i = nextMember[i])
            {
                ref var carrier = ref participants.ElementAt(i);
                ushort id = carrier.Definition.Identity.UnitId;
                if (!carrier.Alive || !AtlasContainerRules.IsAircraftCarrier(id) || carrier.Building.IsSite ||
                    frame.Egress.HasComponent(carrier.Entity) ||
                    !frame.Carriers.TryGetComponent(carrier.Entity, out var state)) continue;

                float power = AtlasContainerRules.CarrierRepairPowerOf(id) * frame.BuildPower;
                double work = (double)power / MatchState.TickRate;
                foreach (var passenger in frame.Manifests[carrier.Entity])
                {
                    var target = passenger.PassengerEntity;
                    if (!frame.Health.TryGetComponent(target, out var hp) || hp.Current <= 0 ||
                        !frame.Embarked.TryGetComponent(target, out var aboard) || aboard.HostEntity != carrier.Entity ||
                        aboard.HostSimId != carrier.Id || LeavingDeck(ref frame, carrier, state, passenger.PassengerSimId))
                        continue;
                    var halfDef = catalog.GetByIndex(frame.Identities[target].CatalogIndex);
                    if (hp.Current >= halfDef.Combat.MaxHealth || halfDef.Combat.BuildTime <= 0) continue;
                    halfDef.Combat.MassCost *= .5f;
                    halfDef.Combat.EnergyCost *= .5f;
                    float missing = math.saturate(1f - hp.Current / halfDef.Combat.MaxHealth);
                    float progress = math.min(missing, (float)(work / halfDef.Combat.BuildTime));
                    requests.Add(new Request
                    {
                        Valid = true, CarrierRepair = true, OrderIndex = -1, Producer = i, Target = target,
                        Definition = halfDef, Power = power, Progress = progress,
                        Mass = halfDef.Combat.MassCost * progress, Energy = halfDef.Combat.EnergyCost * progress
                    });
                }
            }
        }

        private void ApplyAtlasCarrierRepair(ref AtlasFrame frame, in Request request)
        {
            float delta = request.Progress * math.min(1f, request.Paid);
            if (delta <= 0) return;
            var hp = frame.Health[request.Target];
            float maximum = request.Definition.Combat.MaxHealth;
            float missing = math.saturate(1f - hp.Current / maximum);
            bool tracked = frame.RepairRemainders.TryGetComponent(request.Target, out var remainder);
            double healed = hp.Current + remainder.Health + (double)delta * maximum;
            hp.Current = delta >= missing - 1e-6f ? maximum : math.min(maximum, (float)healed);
            frame.Health[request.Target] = hp;
            remainder.Health = hp.Current == maximum ? 0 : healed - hp.Current;
            if (tracked) frame.RepairRemainders[request.Target] = remainder;
            else frame.Commands.AddComponent(request.Target, remainder);

            var host = participants[request.Producer].Entity;
            var deck = frame.Decks[host];
            deck.Repairing = true;
            frame.Decks[host] = deck;
        }
    }
}
