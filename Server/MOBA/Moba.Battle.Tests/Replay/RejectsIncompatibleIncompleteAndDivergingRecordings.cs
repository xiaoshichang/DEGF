namespace Moba.Battle.Tests;

public partial class ReplayTests
{
    /// <summary>
    /// <para>意图　验证损坏或不兼容的录像能被识别。</para>
    /// <para>流程　分别截断文件、修改格式标识、程序集版本和地图摘要，再破坏首步同步摘要。</para>
    /// <para>预期结果　文件不完整或头部不匹配时打开失败，状态偏差在第 1 步报告。</para>
    /// </summary>
    [Fact]
    public void RejectsIncompatibleIncompleteAndDivergingRecordings()
    {
        var bytes = Record();
        Assert.ThrowsAny<IOException>(() => Open(bytes[..^1]));
        foreach (int index in new[] { 0, 8, 24 })
        {
            bytes[index] ^= 1;
            Assert.Throws<InvalidDataException>(() => Open(bytes));
            bytes[index] ^= 1;
        }
        // MBR1 文件头后是首步记录长度、步号和同步摘要。
        bytes[48 + BattleInitDataCodec.MessageBytes + 8] ^= 1;
        using var file = Open(bytes);
        using var replay = new BattleReplayRunner(file);
        Assert.Contains("step=1", Assert.Throws<InvalidDataException>(replay.Step).Message);
    }
}
