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
            if (Owner is BattleSummon summon)
            {
                if (tag.Matches(BattleTags.State_Control)) return BattleSummonState.HasStatus(summon.ProxyFlags, tag);
                return tag.Equals(BattleTags.State_Revealed) && (summon.ProxyFlags & BattleSummonState.Revealed) != 0 ||
                    tag.Equals(BattleTags.State_Stealth) && (summon.ProxyFlags & BattleSummonState.Stealth) != 0 ||
                    tag.Equals(BattleTags.State_Untargetable) && (summon.ProxyFlags & BattleSummonState.Untargetable) != 0;
            }
            foreach (var buff in States)
            {
                var world = Owner.Battle.GetSystem<BattleWorldSnapshotSystem>().World;
                var source = world.Definition(Owner.Battle.GetSystem<BattleInitDataSystem>().Data, buff.SourceId);
                var ability = source.Resolve(buff.Slot, buff.AbilityId);
                if (ability.FindBuff(buff.BuffId, out _).Tags.HasTag(tag))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
