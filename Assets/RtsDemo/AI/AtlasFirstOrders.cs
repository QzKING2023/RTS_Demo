using System;
using Unity.Entities;

namespace RtsDemo.AI
{
    // 历史报告用决策时刻、席位和母厂编号定位一次生产选择。
    public readonly struct FirstOrderTarget
    {
        public readonly uint Tick, FactoryId;
        public readonly byte Seat;
        public bool Specified => Tick != 0;

        public FirstOrderTarget(uint tick, byte seat, uint factoryId)
        {
            if (tick == 0 ? seat != 0 || factoryId != 0 : factoryId == 0)
                throw new ArgumentException("Specify both a decision tick and a factory, or leave the target empty.");
            Tick = tick;
            Seat = seat;
            FactoryId = factoryId;
        }
    }

    // 保留历史报告所用的公开类型。正式对局不再挂接旧的决策替换器，
    // 包括从测试工具直接调用的入口，不能在拒绝前修改实体或加挂缓冲。
    public sealed class AtlasFirstOrders
    {
        public FirstOrderTrace Trace { get; }
        public FirstOrderReport Report { get; }
        public FirstOrderDecision Target { get; }

        private AtlasFirstOrders() { }

        public static AtlasFirstOrders Attach(EntityManager manager, Entity match, string opening,
            FirstOrderPolicy policy = FirstOrderPolicy.C0, uint tick = 0, byte seat = 0, uint factoryId = 0,
            FirstOrderDefenseArea? defense = null) =>
            Attach(manager, match, opening, policy, new FirstOrderTarget(tick, seat, factoryId), defense);

        public static AtlasFirstOrders Attach(EntityManager manager, Entity match, string opening,
            FirstOrderPolicy policy, FirstOrderTarget target, FirstOrderDefenseArea? defense = null) =>
            throw new InvalidOperationException("旧版生产实验已封存，不能接管正式对局。");
    }
}
