using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>单位的 Buff 查询入口。权威实例归 BattleBuffSystem 持有，代理只读取同步状态。</summary>
    public sealed partial class BattleUnitBuffComponent : BattleEntityComponent
    {
        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleBuffSystem.MaxPerUnit)]
        internal List<BattleBuffState> States { get; } = new();

        internal BuffInstance Find(BattleUnit caster, int buffId) =>
            Owner.Battle.GetSystem<BattleBuffSystem>().Find((BattleUnit)Owner, caster, buffId);

        public bool HasTag(BattleTag tag)
        {
            if (Owner.SimulationMode == BattleEntitySimulationMode.Authority)
            {
                return Owner.Battle.GetSystem<BattleBuffSystem>().HasTag((BattleUnit)Owner, tag);
            }
            foreach (var buff in States)
            {
                var source = (BattleUnit)Owner.Battle.GetSystem<BattleEntitySystem>().GetEntity(new BattleEntityId(buff.SourceId));
                var graph = source.Definition.Resolve(buff.Slot, buff.AbilityId).Graph;
                if (graph.FindBuff(buff.BuffId).Buff.Tags.HasTag(tag))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
