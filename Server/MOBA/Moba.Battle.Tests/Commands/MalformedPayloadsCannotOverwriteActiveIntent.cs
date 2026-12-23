using static Moba.Battle.AbilitySlot;
using static Moba.Battle.BattleCommandResult;

namespace Moba.Battle.Tests;

public sealed partial class CommandIntentTests
{
    /// <summary>
    /// <para>意图　保护已存在的能力意图。</para>
    /// <para>流程　先提交喝阵，再注入截断、尾随数据、废弃类型、错误槽位和无效关联序号。</para>
    /// <para>预期结果　各报文返回对应错误，原能力意图保持不变。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void MalformedPayloadsCannotOverwriteActiveIntent()
    {
        var s = new BattleScenario("invalid payload", .1m);
        var actor = s.Hero("A", 1, 1001, default);
        s.At(0).Cast(actor, Skill2);
        using var run = s.Start(ScenarioTests.Assets);
        run.Step();
        var before = run.Read(actor);
        var intents = run.Runner.Battle.GetSystem<BattleIntentSystem>();
        void Reject(byte type, byte[] payload, BattleCommandResult expected)
        {
            Assert.True(BattleInputCodec.TryEncode(2, 2, type, payload, out _, out var input));
            Assert.Equal(expected, intents.ProcessInput(before.Id, input));
            Assert.Equal(before.Ability, run.Read(actor).Ability);
        }
        Reject(1, [0], InvalidCommand);
        Reject((byte)BattleCommandType.MoveDirection, [1], InvalidCommand);
        Reject((byte)BattleCommandType.CastAbility, [4, 0], InvalidAbility);
        Reject((byte)BattleCommandType.CastAbility, [0, 255], InvalidCommand);
        Reject((byte)BattleCommandType.CastAbility, [0, 0, 1], InvalidCommand);
        Reject((byte)BattleCommandType.ReleaseAbility, [1, 128], InvalidCommand);
        Reject((byte)BattleCommandType.CancelAbility, [1, 2], InvalidCommand);
        run.Complete();
    }
}
