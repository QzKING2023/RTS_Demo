using System.Collections.Generic;
using System.Linq;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AtlasCapability { March, GroundFire }

    // 请求由接收战区提出。总指挥只选择来源和批准顺序，不能携带分队编号。
    public interface IAtlasReinforcementPolicy
    {
        AtlasCapability? Request(AtlasTheaterRegion region, AtlasTheaterSummary forces, int fireSquads);
        IReadOnlyList<(uint Source, uint Destination)> Allocate(AtlasTheaterView view,
            IReadOnlyDictionary<uint, AtlasCapability> requests);
        AtlasSupportOffer Select(uint source, uint destination, AtlasCapability capability,
            IReadOnlyList<AtlasSupportOffer> direct);
        bool Release(uint destination, AtlasSupportOffer offer, AtlasSquad squad);
        IReadOnlyList<AtlasFireOrder> GroundFire(AtlasSupportOffer grant, AtlasSquad squad);
    }

    // 每刻按直属关系生成。来源战区只能交回本次提供的候选，基层不能替换分队。
    public sealed class AtlasSupportOffer
    {
        public readonly AtlasCapability Capability;
        public readonly AtlasCommandSummary Report;
        public readonly uint Tick;
        public readonly (uint Commander, ulong Version) Owner;

        internal AtlasSupportOffer(AtlasCapability capability, AtlasCommandSummary report, uint tick,
            (uint, ulong) owner)
        {
            Capability = capability;
            Report = report;
            Tick = tick;
            Owner = owner;
        }
    }

    public readonly struct AtlasFireOrder
    {
        public readonly AtlasSupportOffer Authority;
        public readonly AtlasCommandAction Action;
        public readonly int2? Target;

        public AtlasFireOrder(AtlasSupportOffer authority, AtlasCommandAction action, int2? target = null)
        {
            Authority = authority;
            Action = action;
            Target = target;
        }
    }

    public sealed class AtlasReinforcementFrame
    {
        public readonly IReadOnlyDictionary<uint, AtlasCapability> Requests;
        public readonly IReadOnlyList<(uint Source, uint Destination, AtlasSupportOffer Selected,
            AtlasCommandResult Result)> Decisions;
        public readonly IReadOnlyList<AtlasSupportOffer> FireGrants;
        public readonly IReadOnlyList<(AtlasSupportOffer Granted, AtlasFireOrder Request, AtlasCommandResult Result,
            IReadOnlyList<(uint Member, LandOrder Before, LandOrder After)> Execution)> FireReceipts;

        internal AtlasReinforcementFrame(AtlasReinforcement turn)
        {
            Requests = turn.Requests;
            Decisions = turn.Decisions.AsReadOnly();
            FireGrants = turn.Fire.Values.ToList().AsReadOnly();
            FireReceipts = turn.FireReceipts.AsReadOnly();
        }
    }
}
