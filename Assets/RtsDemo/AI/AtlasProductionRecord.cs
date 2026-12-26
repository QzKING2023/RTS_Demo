using System;
using System.Linq;
using RtsDemo.Simulation;
using UnityEngine;

namespace RtsDemo.AI
{
    // 由对局入口提供版本和追踪信息，不把这些字段送进 Choose。
    [Serializable]
    public sealed class AtlasProductionRecord
    {
        [SerializeField] int version = 1;
        [SerializeField] string rules, map, split, policy, source, match;
        [SerializeField] uint ownerVersion, sequence, tick, factory, order;
        [SerializeField] byte seat;
        [SerializeField] string task = "production", status;
        [SerializeField] bool opportunity;
        [SerializeField] Observation[] observation;
        [SerializeField] int[] candidates;
        [SerializeField] int[] selected;
        [SerializeField] float reservedMass, reservedEnergy;
        [SerializeField] FactoryRetoolCommand[] command;
        [SerializeField] Receipt[] receipt;

        [Serializable]
        struct Observation
        {
            public float massGeneration, energyGeneration, massSpent, energySpent, massStored, energyStored;
            public int tier, module;
        }

        [Serializable]
        struct Receipt
        {
            public uint tick, factory, order;
            public int product;
            public string rejection;
            public uint[] created;
        }

        public AtlasProductionRecord(AtlasProductionResult result, string rules, string map, string split,
            string policy, string match, uint ownerVersion, uint sequence,
            FactoryRetoolCommand? submitted = null, FactoryRetoolReceipt? response = null)
        {
            this.rules = rules;
            this.map = map;
            this.split = split;
            this.policy = policy;
            this.match = match;
            this.ownerVersion = ownerVersion;
            this.sequence = sequence;
            source = result.Source;
            tick = result.Tick;
            seat = result.Seat;
            factory = result.FactoryId;
            order = result.OrderId;
            status = result.Status.ToString();
            opportunity = result.HadOpportunity;
            candidates = result.Candidates.Select(id => (int)id).ToArray();
            if (result.Input is AtlasProductionView input)
            {
                observation = new[] { new Observation
                {
                    massGeneration = input.MassGeneration, energyGeneration = input.EnergyGeneration,
                    massSpent = input.MassSpent, energySpent = input.EnergySpent,
                    massStored = input.MassStored, energyStored = input.EnergyStored,
                    tier = (int)input.Tier, module = (int)input.Module
                } };
                selected = new[] { (int)result.Selected };
            }
            else
            {
                observation = Array.Empty<Observation>();
                selected = Array.Empty<int>();
            }
            reservedMass = result.Reserved.x;
            reservedEnergy = result.Reserved.y;
            if (submitted.HasValue != (result.Status == AtlasProductionStatus.Submitted))
                throw new ArgumentException("提交状态与命令不一致", nameof(submitted));
            if (submitted is FactoryRetoolCommand cmd &&
                (cmd.FactorySimId != factory || cmd.NewOrderId != result.OrderId ||
                 cmd.TargetUnitId != result.Selected || cmd.UpgradeBaseTier != 0 ||
                 cmd.TargetModule != result.Input.Value.Module))
                throw new ArgumentException("命令与生产决定不匹配", nameof(submitted));
            command = submitted.HasValue ? new[] { submitted.Value } : Array.Empty<FactoryRetoolCommand>();
            receipt = Array.Empty<Receipt>();
            if (response is not FactoryRetoolReceipt r) return;

            if (!submitted.HasValue || r.Tick != tick || !r.Command.Equals(submitted.Value))
                throw new ArgumentException("回执与本刻提交的命令不匹配", nameof(response));
            var job = r.Order;
            if (job.Id != 0 && (r.Rejection != FactoryRetoolRejection.None || job.SeatIndex != seat ||
                job.Id != result.OrderId || job.ProducerId != factory || job.UnitId != result.Selected ||
                job.Kind != WorkKind.Production))
                throw new ArgumentException("回执中的订单不属于本次生产", nameof(response));
            receipt = new[] { new Receipt
            {
                tick = r.Tick, factory = r.Command.FactorySimId, order = r.Command.NewOrderId,
                product = r.Command.TargetUnitId, rejection = r.Rejection.ToString(),
                created = job.Id == 0 ? Array.Empty<uint>() : new[] { job.Id }
            } };
        }

        public string Encode() => JsonUtility.ToJson(this);
    }
}
