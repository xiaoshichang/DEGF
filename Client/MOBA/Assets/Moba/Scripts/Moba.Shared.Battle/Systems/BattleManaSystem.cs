using FixedTick;

namespace Moba.Battle
{
    /// <summary>权威端在每个整秒恢复法力。预测与代理直接接收已结算的资源。</summary>
    internal sealed class BattleManaSystem : BattleSystem
    {
        private const int ManaPerSecond = 8;

        public override void FixedTick(in FixedFrameContext context)
        {
            if (context.FrameID % (ulong)context.FrameRate != 0)
            {
                return;
            }
            foreach (var entity in Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is BattleHero hero && hero.SimulationMode == BattleEntitySimulationMode.Authority
                    && hero.Resources.CurrentHealth > 0 && hero.Resources.MissingMana > 0)
                {
                    hero.Resources.RestoreMana(ManaPerSecond, report: false);
                }
            }
        }
    }
}
