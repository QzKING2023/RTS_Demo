namespace RtsDemo.AI
{
    // 只在普通生产入口选择。偏好留在教师内部，不改变合法候选及其顺序。
    public sealed class AtlasProductionTeacher : IAtlasProductionPolicy
    {
        public ushort Choose(in AtlasProductionView view)
        {
            if (view.Candidates.Count == 0 ||
                view.MassStored <= 0 && view.MassGeneration <= view.MassSpent ||
                view.EnergyStored <= 0 && view.EnergyGeneration <= view.EnergySpent)
                return 0;

            // 净支出时优先补侦察车，收支平衡时优先补轻型坦克。
            const ushort scout = 113, tank = 111;
            ushort preferred = view.MassGeneration < view.MassSpent || view.EnergyGeneration < view.EnergySpent
                ? scout : tank;
            foreach (var product in view.Candidates)
                if (product == preferred) return product;
            return view.Candidates[0];
        }
    }
}
