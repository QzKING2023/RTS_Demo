using System.Collections.Generic;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 装载指定本轮获授权的分队。卸载沿用运输任务编号，不把登机前的授权当作新行军令。
    public readonly struct AtlasTransportPlan
    {
        public readonly uint Mission;
        public readonly AtlasMarchAuthority Flight;
        public readonly AtlasMarchAuthority? Pickup;
        public readonly float2 Target;

        public AtlasTransportPlan(uint mission, AtlasMarchAuthority flight, float2 target,
            AtlasMarchAuthority? pickup = null)
        {
            Mission = mission;
            Flight = flight;
            Target = target;
            Pickup = pickup;
        }
    }

    public interface IAtlasTransportMissionPolicy : IAtlasTaskForcePolicy
    {
        // 每个运输分队一次。只看同一指挥者的直属分队和本队上次命令的实际进展，null 表示维持。
        AtlasTransportPlan? Transport(AtlasMarchAuthority flight, AtlasSquad squad,
            IReadOnlyList<(AtlasMarchAuthority Authority, AtlasSquad Squad)> direct,
            IReadOnlyList<AtlasTransportProgress> progress);
    }

    public enum AtlasTransportResult
    {
        Submitted, Accepted, Embarked, Blocked, Landed, Rejected, Interrupted
    }

    public readonly struct AtlasTransportProgress
    {
        public readonly uint Transport, Passenger;
        public readonly AtlasTransportPlan Load, Current;
        public readonly AtlasTaskForceLeg PreviousTask;
        public readonly AtlasTransportResult Result;
        public readonly bool Aboard;

        internal AtlasTransportProgress(uint transport, uint passenger, AtlasTransportPlan load,
            AtlasTransportPlan current, AtlasTaskForceLeg previousTask, AtlasTransportResult result, bool aboard)
        {
            Transport = transport;
            Passenger = passenger;
            Load = load;
            Current = current;
            PreviousTask = previousTask;
            Result = result;
            Aboard = aboard;
        }

        internal AtlasTransportProgress Update(AtlasTransportPlan plan, AtlasTransportResult result, bool aboard)
            => new(Transport, Passenger, Load, plan, PreviousTask, result, aboard);
    }

    public sealed class AtlasTransportMissionFrame
    {
        public readonly AtlasTaskForceFrame TaskForce;
        // 同刻登机后立即下达卸载令，仍能查到改令前的实际交接。两份快照均按乘员去重。
        public readonly IReadOnlyList<AtlasTransportProgress> Observed;
        public readonly IReadOnlyList<AtlasTransportProgress> Progress;
        public readonly IReadOnlyList<(AtlasTransportPlan Plan, AtlasCommandResult Reason)> Rejected;

        internal AtlasTransportMissionFrame(AtlasTaskForceFrame taskForce,
            IReadOnlyList<AtlasTransportProgress> observed, List<AtlasTransportProgress> progress,
            List<(AtlasTransportPlan, AtlasCommandResult)> rejected)
        {
            TaskForce = taskForce;
            Observed = observed;
            Progress = progress.AsReadOnly();
            Rejected = rejected.AsReadOnly();
        }
    }
}
