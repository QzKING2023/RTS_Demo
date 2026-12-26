using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public delegate AtlasBaseChoice AtlasBaseDecision(AtlasBaseView view);

    // 保持沿用原令。悬停则主动终止水平飞行。
    public enum AtlasBaseAction : byte { Hold, Fortress, Radar, TakeOff, Move, Hover, Land }
    public enum AtlasBaseStatus : byte { Held, Rejected, Submitted, Executing, Blocked, Completed, Failed }
    public enum AtlasBaseFailure : byte
    {
        None, PendingCommand, NotOrdinaryCore, NotDeployed, NotAirborne, Busy, InvestedChange,
        Retooling, InvalidAction, OutsideMap, OffGrid, SubmissionFailed, TakeoffDenied,
        RouteBlocked, LandingDenied, OrderCanceled, Superseded, BuildingLost
    }

    public readonly struct AtlasBaseChoice
    {
        public readonly AtlasBaseAction Action;
        public readonly float2 Destination;

        public AtlasBaseChoice(AtlasBaseAction action, float2 destination = default)
        {
            Action = action;
            Destination = destination;
        }
    }

    public sealed class AtlasBaseView
    {
        public readonly byte Seat;
        public readonly uint Tick, BuildingId;
        public readonly ushort UnitId;
        public readonly TechTier Tier;
        public readonly float2 Position, Destination, MapSize;
        public readonly float CellSize;
        public readonly AtlasCoreForm Form;
        public readonly AtlasFlightPhase Phase;
        public readonly bool LandingRequested, LandingBlocked;
        public readonly SeatEconomy Economy;
        public readonly WorkOrder Order;
        public readonly AtlasBaseFailure Specialization, Takeoff, Flight;

        internal AtlasBaseView(DoctrineContext c, FriendlyUnit actor, AtlasBuilding building, bool pending)
        {
            Seat = actor.Seat;
            Tick = c.Tick;
            BuildingId = actor.Id;
            var id = actor.Definition.Identity;
            UnitId = id.UnitId;
            Tier = id.Tier;
            Position = actor.Pose.Position;
            Destination = building.Destination;
            CellSize = c.Map.Value.CellSize;
            MapSize = (float2)c.Map.Value.Size * CellSize;
            Form = building.CoreForm;
            Phase = building.FlightPhase;
            LandingRequested = building.LandingRequested;
            LandingBlocked = building.LandingBlocked;
            Economy = c.Observation.Economy;

            bool invested = false;
            foreach (var job in c.Manager.GetBuffer<WorkOrder>(c.Match, true))
            {
                if (job.SeatIndex != Seat || job.ProducerId != BuildingId || job.Status > WorkStatus.Paused) continue;
                Order = job;
                if (job.IsBuildingChange && job.HasInvestment)
                {
                    invested = true;
                    break;
                }
            }
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                if (command.FactorySimId == BuildingId) pending = true;

            Flight = pending ? AtlasBaseFailure.PendingCommand :
                building.IsAirborne ? AtlasBaseFailure.None : AtlasBaseFailure.NotAirborne;
            Takeoff = pending ? AtlasBaseFailure.PendingCommand :
                !building.IsDeployed ? AtlasBaseFailure.NotDeployed :
                invested ? AtlasBaseFailure.InvestedChange :
                id.IsUniversalFactory && c.Factory(actor).Retooling ? AtlasBaseFailure.Retooling : AtlasBaseFailure.None;
            Specialization = !id.IsCommandCore || Form != AtlasCoreForm.Ordinary ? AtlasBaseFailure.NotOrdinaryCore :
                Takeoff != AtlasBaseFailure.None ? Takeoff :
                Order.Id != 0 ? AtlasBaseFailure.Busy : AtlasBaseFailure.None;
        }

        // 只校验公开边界和建筑格。抵达前不查询目的地占用。
        public AtlasBaseFailure Check(AtlasBaseChoice choice)
        {
            switch (choice.Action)
            {
                case AtlasBaseAction.Hold: return AtlasBaseFailure.None;
                case AtlasBaseAction.Fortress:
                case AtlasBaseAction.Radar: return Specialization;
                case AtlasBaseAction.TakeOff: return Takeoff;
                case AtlasBaseAction.Hover: return Flight;
                case AtlasBaseAction.Move:
                case AtlasBaseAction.Land:
                    if (Flight != AtlasBaseFailure.None) return Flight;
                    var target = choice.Destination;
                    if (!math.all(target >= 0 & target <= MapSize)) return AtlasBaseFailure.OutsideMap;
                    if (choice.Action == AtlasBaseAction.Land &&
                        !math.all(BuildingGrid.At(UnitId, target, CellSize).Center(CellSize) == target))
                        return AtlasBaseFailure.OffGrid;
                    return AtlasBaseFailure.None;
                default: return AtlasBaseFailure.InvalidAction;
            }
        }
    }
}
