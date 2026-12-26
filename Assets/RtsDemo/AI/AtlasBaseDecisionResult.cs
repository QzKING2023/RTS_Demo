using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed class AtlasBaseResult
    {
        public readonly AtlasBaseView View;
        public readonly AtlasBaseDecision Decider;
        public readonly AtlasBaseChoice Choice;
        public readonly AtlasBaseFailure Eligibility;
        public readonly uint OrderId;
        public readonly bool Submitted;
        public AtlasBaseStatus Status { get; private set; }
        public AtlasBaseFailure Failure { get; private set; }
        public uint ObservedTick { get; private set; }
        public float2 Position { get; private set; }
        public AtlasFlightPhase Phase { get; private set; }
        public AtlasCoreForm Form { get; private set; }

        readonly Entity actor;
        internal bool Pending => Status is AtlasBaseStatus.Submitted or AtlasBaseStatus.Executing or AtlasBaseStatus.Blocked;

        internal AtlasBaseResult(DoctrineContext c, FriendlyUnit unit, AtlasBaseView view, AtlasBaseDecision decide)
        {
            actor = unit.Entity;
            View = view;
            Decider = decide;
            Position = view.Position;
            Phase = view.Phase;
            Form = view.Form;
            Choice = decide(view);
            Eligibility = view.Check(Choice);
            if (Eligibility != AtlasBaseFailure.None)
            {
                Status = AtlasBaseStatus.Rejected;
                Failure = Eligibility;
                return;
            }
            if (Choice.Action == AtlasBaseAction.Hold)
            {
                Status = AtlasBaseStatus.Held;
                return;
            }

            if (Choice.Action is AtlasBaseAction.Radar or AtlasBaseAction.Fortress)
            {
                int count = c.Manager.GetBuffer<WorkOrder>(c.Match, true).Length;
                c.Commands.Work(unit, WorkKind.CoreSpecialization, unit.Definition, Position, specialization: SelectedForm);
                if (c.Manager.GetBuffer<WorkOrder>(c.Match, true).Length == count)
                {
                    Fail(AtlasBaseFailure.SubmissionFailed);
                    return;
                }
                OrderId = c.Assignment(unit).OrderId;
            }
            else
            {
                var action = Choice.Action switch
                {
                    AtlasBaseAction.TakeOff => AtlasFlightAction.TakeOff,
                    AtlasBaseAction.Move => AtlasFlightAction.Move,
                    AtlasBaseAction.Land => AtlasFlightAction.Land,
                    _ => AtlasFlightAction.Hold
                };
                c.Commands.Relocate(unit, action, Choice.Destination);
            }
            Submitted = true;
            Status = AtlasBaseStatus.Submitted;
        }

        AtlasCoreForm SelectedForm => Choice.Action == AtlasBaseAction.Radar ? AtlasCoreForm.Radar : AtlasCoreForm.Fortress;

        internal void Fail(AtlasBaseFailure reason)
        {
            Status = AtlasBaseStatus.Failed;
            Failure = reason;
        }

        internal void Observe(EntityManager manager, Entity match, uint tick)
        {
            if (!Pending || tick < View.Tick || tick == ObservedTick) return;
            ObservedTick = tick;
            if (!manager.HasComponent<AtlasBuilding>(actor) ||
                manager.GetComponentData<UnitSeatTeam>(actor).SeatIndex != View.Seat ||
                manager.GetComponentData<Health>(actor).Current <= 0)
            {
                Fail(AtlasBaseFailure.BuildingLost);
                return;
            }

            var building = manager.GetComponentData<AtlasBuilding>(actor);
            var previous = Position;
            Position = manager.GetComponentData<UnitPose>(actor).Position;
            Phase = building.FlightPhase;
            Form = building.CoreForm;
            Status = AtlasBaseStatus.Executing;
            Failure = AtlasBaseFailure.None;
            if (OrderId != 0)
            {
                foreach (var job in manager.GetBuffer<WorkOrder>(match, true))
                {
                    if (job.Id != OrderId || job.SeatIndex != View.Seat || job.ProducerId != View.BuildingId) continue;
                    if (job.Status == WorkStatus.Complete && Form == SelectedForm) Status = AtlasBaseStatus.Completed;
                    else if (job.Status == WorkStatus.Canceled) Fail(AtlasBaseFailure.OrderCanceled);
                    return;
                }
                if (Form == SelectedForm) Status = AtlasBaseStatus.Completed;
                else Fail(AtlasBaseFailure.OrderCanceled);
                return;
            }

            if (Choice.Action == AtlasBaseAction.TakeOff)
            {
                if (building.IsAirborne) Status = AtlasBaseStatus.Completed;
                else if (building.IsDeployed) Fail(AtlasBaseFailure.TakeoffDenied);
                return;
            }

            bool land = Choice.Action == AtlasBaseAction.Land;
            var target = Choice.Action == AtlasBaseAction.Hover ? View.Position : Choice.Destination;
            bool arrived = math.all(Position == target);
            if (building.IsDeployed)
            {
                if (land && arrived) Status = AtlasBaseStatus.Completed;
                else Fail(AtlasBaseFailure.Superseded);
            }
            else if (math.any(building.Destination != target)) Fail(AtlasBaseFailure.Superseded);
            else if (land && building.LandingBlocked && !building.LandingRequested) Fail(AtlasBaseFailure.LandingDenied);
            else if (!land && arrived && building.IsAirborne && !building.LandingRequested)
                Status = AtlasBaseStatus.Completed;
            else if (!arrived && (building.LandingBlocked || math.all(Position == previous)))
            {
                Status = AtlasBaseStatus.Blocked;
                Failure = AtlasBaseFailure.RouteBlocked;
            }
        }
    }
}
