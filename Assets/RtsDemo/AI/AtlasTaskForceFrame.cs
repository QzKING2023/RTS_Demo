using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 编号由本战区基层指定。同一任务下，各队行军终点与共同目标可以不同。
    public readonly struct AtlasTaskForcePlan
    {
        public readonly uint Id;
        public readonly ulong ExpectedVersion;
        public readonly int2 Goal;
        public readonly AtlasMarchOrder Order;

        public AtlasTaskForcePlan(uint id, ulong expectedVersion, int2 goal, AtlasMarchOrder order)
        {
            Id = id;
            ExpectedVersion = expectedVersion;
            Goal = goal;
            Order = order;
        }
    }

    public sealed class AtlasTaskForceLeg
    {
        public readonly uint Id;
        public readonly ulong Version;
        public readonly int2 Goal;
        public readonly CombatDomain Domain;
        public readonly AtlasMarchOrder Intent;
        public readonly int2 ExecutedGoal;

        internal AtlasTaskForceLeg(AtlasTaskForcePlan plan, ulong version, CombatDomain domain, int2 executedGoal)
        {
            Id = plan.Id;
            Version = version;
            Goal = plan.Goal;
            Domain = domain;
            Intent = plan.Order;
            ExecutedGoal = executedGoal;
        }
    }

    public interface IAtlasTaskForcePolicy
    {
        AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before);
        uint Continue(uint source, AtlasCommandSummary recipient, IReadOnlyList<AtlasTheaterRegion> regions);
        int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> reports,
            AtlasCommandSummary recipient);

        // 只看当前指挥者的任务。新任务预期版本为零，返回 null 延续原令，不追认协同。
        AtlasTaskForcePlan? Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad,
            AtlasTaskForceLeg previous, IReadOnlyDictionary<uint, (ulong Version, int2 Goal)> missions);
    }

    public sealed class AtlasTaskForceReceipt
    {
        public readonly AtlasMarchAuthority Granted;
        public readonly AtlasTaskForcePlan? Request;
        public readonly AtlasCommandResult Result;
        public readonly AtlasCommandReceipt? March;
        public readonly AtlasTaskForceLeg Before, After;
        // 拆队时仍能沿成员查到原令。新授权没有显式接续时，只保留行军事实。
        public readonly IReadOnlyList<(uint Member, AtlasTaskForceLeg Before, AtlasTaskForceLeg After,
            LandOrder Actual)> Members;

        internal AtlasTaskForceReceipt(AtlasMarchAuthority granted, AtlasTaskForcePlan? request,
            AtlasCommandResult result, AtlasCommandReceipt? march, AtlasTaskForceLeg before, AtlasTaskForceLeg after,
            List<(uint, AtlasTaskForceLeg, AtlasTaskForceLeg, LandOrder)> members)
        {
            Granted = granted;
            Request = request;
            Result = result;
            March = march;
            Before = before;
            After = after;
            Members = members.AsReadOnly();
        }
    }

    public sealed class AtlasTaskForceFrame
    {
        public readonly AtlasTheaterFrame Theater;
        public readonly IReadOnlyList<AtlasTaskForceReceipt> Legs;

        internal AtlasTaskForceFrame(AtlasTheaterFrame theater, List<AtlasTaskForceReceipt> legs)
        {
            Theater = theater;
            Legs = legs.AsReadOnly();
        }
    }
}
