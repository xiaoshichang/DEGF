using static Moba.Battle.AbilitySlot;
using static Moba.Battle.BattleCommandResult;

namespace Moba.Battle.Tests;

public sealed partial class CommandIntentTests
{
    /// <summary>
    /// <para>意图　验证两层编解码保留指令及目标参数。</para>
    /// <para>流程　把移动、施法、按下、释放和取消指令编码为消息，再逐层解码。</para>
    /// <para>预期结果　命令序号、建议逻辑步、指令类型和所有参数均与原值相同。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void EveryCommandAndTargetShapeSurvivesBothCodecs()
    {
        BattleCommand[] commands =
        [
            BattleCommand.MoveDirection(-127, 127),
            BattleCommand.MoveDirection(0, 0),
            BattleCommand.CastAbility(BasicAttack),
            BattleCommand.CastAbility(Skill1, BattleTarget.FromEntity(new(123))),
            BattleCommand.CastAbility(Skill3, BattleTarget.FromEntityPair(new(9), new(6))),
            BattleCommand.BeginAbility(Skill1, BattleTarget.FromDirection(new(-3, 4))),
            BattleCommand.ReleaseAbility(Skill3, 32768, BattleTarget.FromPoint(new((FixedPoint)(-1.2345m), 5))),
            BattleCommand.CancelAbility(Skill2, 128)
        ];
        foreach (var command in commands)
        {
            Assert.True(BattleCommandCodec.TryEncode(65537, 100000, command, out var message, out _));
            Assert.True(BattleInputCodec.TryDecode(message, out var input));
            Assert.Equal(65537u, input.CommandSeq);
            Assert.Equal(100000UL, input.TargetFrameID);
            Assert.Equal(Accepted, BattleCommandCodec.Decode(input, out var decoded));
            Assert.Equal(command, decoded);
        }
    }
}
