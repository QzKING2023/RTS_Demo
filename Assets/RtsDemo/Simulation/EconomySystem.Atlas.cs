using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct EconomySystem
    {
        // 先报每席这一步的负荷，能付首款才参加同刻争地。落选的工程不参与实际扣款。
        private void ProcessAtlas(ref AtlasFrame frame, ref MatchState match, ref UnitCatalogBlob catalog,
            ref MapBlueprintBlob map, in FixedList64Bytes<float> reclaimed)
        {
            requests.Clear();
            UpdateAtlasSites(ref frame);
            // 降落只参与争地，不参与任何席位的负荷报价与扣款。
            if (frame.HasArrivals) PrepareAtlasLandings(ref catalog, ref map);
            var starts = new FixedList64Bytes<int>();
            for (int slot = 0; slot < frame.Seats.Length; slot++)
            {
                starts.Add(requests.Length);
                var seat = frame.Seats[slot];
                if (seat.Faction != Faction.Atlas || seat.LiveCores <= 0) continue;
                for (int entry = firstOrder[seat.SeatIndex]; entry >= 0; entry = seatOrders[entry].y)
                    QuoteAtlasWork(ref frame, seatOrders[entry].x, ref catalog, ref map);
                QuoteStrategicWork(ref frame, seat.SeatIndex);
                QuoteAtlasCarrierRepairs(ref frame, seat.SeatIndex, ref catalog);
                SettleAtlas(ref frame, slot, starts[slot], requests.Length, reclaimed[seat.SeatIndex], false);
            }
            starts.Add(requests.Length);
            ResolveAtlasClaims(ref frame);
            if (frame.HasArrivals) ResolveAtlasLandings(ref frame, starts[0]);
            for (int slot = 0; slot < frame.Seats.Length; slot++)
            {
                var seat = frame.Seats[slot];
                if (seat.Faction != Faction.Atlas || seat.LiveCores <= 0) continue;
                SettleAtlas(ref frame, slot, starts[slot], starts[slot + 1], reclaimed[seat.SeatIndex], true);
                PublishPower(frame.Economies[slot], frame.Tick, frame.Consumers, frame.Shields, frame.Defenses);
                for (int entry = firstOrder[seat.SeatIndex]; entry >= 0; entry = seatOrders[entry].y)
                    frame.Orders.ElementAt(seatOrders[entry].x).ResumeRequested = false;
            }

            // 部署最后一步仍然停工，已付清的产品可以在部署完成瞬间尝试出厂。
            if (frame.HasDeployments) CompleteAtlasDeployments(ref frame, ref catalog, ref map);
            // 工地要先占地，生产完毕的工程兵只能在剩余的空位交付。
            for (int pass = 0; pass < 2; pass++)
            for (int slot = 0; slot < frame.Seats.Length; slot++)
            for (int i = starts[slot]; i < starts[slot + 1]; i++)
            {
                var request = requests[i];
                if (!request.Valid) continue;
                if (request.StrategicWork)
                {
                    if (pass == 0) ApplyStrategicWork(ref frame, request);
                    continue;
                }
                if (request.CarrierRepair)
                {
                    if (pass == 0) ApplyAtlasCarrierRepair(ref frame, request);
                    continue;
                }
                ref var order = ref frame.Orders.ElementAt(request.OrderIndex);
                bool field = order.Kind is WorkKind.Construction or WorkKind.Repair;
                if (field != (pass == 0) || order.Status != WorkStatus.Active) continue;
                float delta = PayAtlasWork(ref order, request);
                if (field)
                {
                    if (delta > 0)
                        FinishAtlasField(ref frame, slot, ref match, ref map, ref order, request, delta);
                }
                else if (delta > 0 || order.Progress >= 1)
                    FinishAtlasLine(ref frame, slot, ref match, ref map, ref order, request, delta);
            }
        }

        private void QuoteAtlasWork(ref AtlasFrame frame, int index, ref UnitCatalogBlob catalog, ref MapBlueprintBlob map)
        {
            ref var order = ref frame.Orders.ElementAt(index);
            if (order.Status > WorkStatus.Paused) return;
            // 维修进度表示目标当前生命比例。其余工单的已完成工作必须有实际投入。
            bool unpaid = order.Kind != WorkKind.Repair && (order.Progress > 0 || order.CompletedWork > 0) &&
                (order.CompletedWork <= 0 || order.InvestedMass <= 0 && order.InvestedEnergy <= 0);
            if (order.Id == 0 || !math.all(math.isfinite(order.Position)) || unpaid ||
                order.Kind != WorkKind.CoreSpecialization && order.Specialization != AtlasCoreForm.Ordinary)
            {
                order.Status = WorkStatus.Canceled;
                return;
            }
            var request = new Request { OrderIndex = index, Position = order.Position, Producer = -1 };
            bool field = order.Kind is WorkKind.Construction or WorkKind.Repair;
            bool valid = field
                ? PrepareAtlasField(ref frame, ref order, ref request, ref catalog, ref map)
                : PrepareAtlasLine(ref frame, ref order, ref request, ref catalog, ref map);
            if (!valid || order.Status != WorkStatus.Active) return;
            if (!field && order.Kind != WorkKind.CoreSpecialization &&
                participants[request.Producer].Building.CoreForm == AtlasCoreForm.Ordinary)
                request.Power *= AtlasLineMultiplier(request.Producer, frame.CellSize);
            request.Power *= frame.BuildPower;
            var price = request.Definition.Combat;
            if (price.BuildTime <= 0) return;
            request.Valid = true;
            double work = (double)request.Power / MatchState.TickRate;
            if (order.Kind == WorkKind.Repair)
            {
                // 多份订单同时指向一个目标时，后来的报价只包括仍然缺失的生命值。
                float missing = math.saturate(1 - frame.Health[request.Target].Current / price.MaxHealth);
                for (int j = 0; j < requests.Length; j++)
                    if (requests[j].OrderIndex >= 0 && !requests[j].Landing && requests[j].Target == request.Target &&
                        frame.Orders[requests[j].OrderIndex].Kind == WorkKind.Repair)
                        missing -= requests[j].Progress;
                if (missing <= 0) return;
                request.Progress = math.min(missing, (float)(work / price.BuildTime));
                request.Mass = price.MassCost * request.Progress;
                request.Energy = price.EnergyCost * request.Progress;
            }
            else
            {
                double remaining = math.max(0d, price.BuildTime - order.CompletedWork);
                if (work + 1e-8 >= remaining)
                {
                    request.Progress = (float)(remaining / price.BuildTime);
                    request.Mass = math.max(0, price.MassCost - order.InvestedMass);
                    request.Energy = math.max(0, price.EnergyCost - order.InvestedEnergy);
                }
                else
                {
                    request.Progress = (float)(work / price.BuildTime);
                    request.Mass = price.MassCost * request.Progress;
                    request.Energy = price.EnergyCost * request.Progress;
                }
            }
            if (request.Progress > 0 || order.Kind == WorkKind.Production && order.Progress >= 1)
                requests.Add(request);
        }

        private static float PayAtlasWork(ref WorkOrder order, in Request request)
        {
            if (request.Paid <= 0 || request.Progress <= 0) return 0;
            float fraction = math.min(1, request.Paid);
            float delta = request.Progress * fraction;
            if (order.Kind == WorkKind.Repair)
            {
                order.InvestedMass += request.Mass * fraction;
                order.InvestedEnergy += request.Energy * fraction;
                return delta;
            }

            var price = request.Definition.Combat;
            double work = (double)request.Power / MatchState.TickRate;
            double remaining = price.BuildTime - order.CompletedWork;
            bool finished = fraction >= 1 && work + 1e-8 >= remaining;
            order.CompletedWork = finished ? price.BuildTime
                : order.CompletedWork + math.min(work, remaining) * fraction;
            double completion = order.CompletedWork / price.BuildTime;
            order.Progress = finished ? 1 : math.min(.99999994f, (float)completion);
            order.InvestedMass = (float)(price.MassCost * completion);
            order.InvestedEnergy = (float)(price.EnergyCost * completion);
            return delta;
        }
    }
}
