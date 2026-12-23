using static Moba.Battle.AbilitySlot;
using static Moba.Battle.BattleCommandResult;

namespace Moba.Battle.Tests;

public sealed partial class CommandIntentTests
{
    /// <summary>
    /// <para>意图　区分错误槽位与已匹配的非法蓄力释放。</para>
    /// <para>流程　蓄力后用其他槽位取消，再用正确序号提交方向而非落点，最后再次取消。</para>
    /// <para>预期结果　错误槽位不结束蓄力，非法松手结束操作且不产生施法意图，之后的取消已过期。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void InvalidFinalTargetEndsChargeButWrongSlotDoesNot()
    {
        var s = new BattleScenario("invalid release", .3m);
        var a = s.Hero("gunner", 1, 1007, default);
        var begin = s.At(0).Begin(a, Skill3);
        s.At(.1m).Send(a, BattleCommand.CancelAbility(Skill1, 1)).Expect(StaleOperation);
        s.At(.1m).Check().Equal(a, h => h.Ability?.CommandSeq, 1u);
        s.At(.2m).Release(begin, BattleTarget.FromDirection(FixedVector2.UnitX)).Expect(InvalidTarget, BattleTargetStatus.Invalid);
        s.At(.2m).Check().Equal(a, h => h.Ability.HasValue, false);
        s.At(.3m).Cancel(begin).Expect(StaleOperation);
        s.Run(ScenarioTests.Assets);
    }
}
