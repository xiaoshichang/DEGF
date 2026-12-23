using static Moba.Battle.AbilitySlot;

namespace Moba.Battle.Tests;

public sealed partial class CommandIntentTests
{
    /// <summary>
    /// <para>意图　在编码阶段拒绝非法指令。</para>
    /// <para>流程　分别传入非法方向、槽位、坐标、实体组合和不合时序的开始序号。</para>
    /// <para>预期结果　所有非法输入均编码失败，零命令序号也被拒绝。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void InvalidShapesAndSequencesFailEncoding()
    {
        BattleCommand[] commands =
        [
            BattleCommand.MoveDirection(sbyte.MinValue, 0),
            BattleCommand.CastAbility((AbilitySlot)4),
            BattleCommand.BeginAbility(Skill1, BattleTarget.FromDirection(default)),
            BattleCommand.CastAbility(Skill1, BattleTarget.FromPoint(new(1000, 0))),
            BattleCommand.CastAbility(Skill2, BattleTarget.FromEntity(default)),
            BattleCommand.CastAbility(Skill3, BattleTarget.FromEntityPair(new(6), new(6))),
            BattleCommand.ReleaseAbility(Skill1, 0),
            BattleCommand.CancelAbility(Skill1, 2),
            BattleCommand.ReleaseAbility(Skill1, 3)
        ];
        foreach (var command in commands) Assert.False(BattleCommandCodec.TryEncode(2, 0, command, out _, out _));
        Assert.False(BattleCommandCodec.TryEncode(0, 0, BattleCommand.CastAbility(BasicAttack), out _, out _));
    }
}
