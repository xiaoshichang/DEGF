namespace Moba.Battle.Tests;

public sealed partial class ScenarioTests
{
    /// <summary>
    /// <para>意图　验证非法出生、跨角色句柄和外部引用被隔离。</para>
    /// <para>流程　尝试越界出生，再启动有效场景，向后续场景声明加入错误的撤销和外部目标。</para>
    /// <para>预期结果　非法开局均失败，已启动的原场景仍正常结束并保留生命加成。</para>
    /// </summary>
    [Trait("Milestone", "M6-04")]
    [Fact]
    public void BadSpawnForeignHandleAndCrossRunReferencesAreRejected()
    {
        var bad = new BattleScenario("outside", 1);
        var foreign = bad.Hero("external", 1, 1001, new(1000, 0));
        Assert.Throws<InvalidOperationException>(() => bad.Start(Assets));
        var s = new BattleScenario("scope", 1);
        var a = s.Hero("A", 1, 1001, default);
        var b = s.Hero("B", 2, 1001, new(2, 0));
        var handle = s.Setup(a, new(BattleChangeKind.Add, modifier: new(BattleAttributeId.MaxHealth, BattleModifierOp.AddBase, 50)));
        using var valid = s.Start(Assets);
        s.At(.1m).Change(b, new(BattleChangeKind.Remove), handle);
        Assert.Throws<ArgumentException>(() => s.Start(Assets));
        s.At(.2m).Attack(a, foreign);
        Assert.Throws<ArgumentException>(() => s.Start(Assets));
        valid.Complete();
        Assert.Equal(1700, valid.Read(a).State.MaxHealth);
    }
}
