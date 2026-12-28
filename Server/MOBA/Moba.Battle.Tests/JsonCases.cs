using System.Text.Json;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Moba.Battle.Tests;

// 发现阶段为每个 JSON 文件附上标签，保持 dotnet test --filter AbilityId 和 Milestone 可用。
[XunitTestCaseDiscoverer("Moba.Battle.Tests.BattleCaseDiscoverer", "Moba.Battle.Tests")]
public sealed class BattleCaseTheoryAttribute : TheoryAttribute;

public sealed class BattleCaseDiscoverer(IMessageSink diagnostics) : TheoryDiscoverer(diagnostics)
{
    protected override IEnumerable<IXunitTestCase> CreateTestCasesForDataRow(ITestFrameworkDiscoveryOptions options,
        ITestMethod method, IAttributeInfo theory, object[] row)
    {
        foreach (var test in base.CreateTestCasesForDataRow(options, method, theory, row))
        {
            var path = (string)row[0];
            var group = path.Split(Path.DirectorySeparatorChar)[1];
            using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path)));
            if (group == "Abilities")
            {
                test.Traits["AbilityId"] = [Path.GetFileNameWithoutExtension(path)];
            }
            test.Traits["Milestone"] = group == "Abilities" && !json.RootElement.TryGetProperty("milestones", out _)
                ? ["M6-01", "M6-04"] : json.RootElement.GetProperty("milestones").Deserialize<List<string>>()!;
            yield return test;
        }
    }
}

public sealed class JsonCases
{
    private static readonly BattleAssets Assets = new();

    public static IEnumerable<object[]> Cases()
    {
        var root = AppContext.BaseDirectory;
        foreach (string folder in new[] { "Cases", "Contracts" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.json", SearchOption.AllDirectories).Order())
            {
                var path = Path.GetRelativePath(root, file);
                using var json = JsonDocument.Parse(File.ReadAllBytes(file));
#if !DEBUG
                if (json.RootElement.TryGetProperty("debugOnly", out var debug) && debug.GetBoolean())
                {
                    continue;
                }
#endif
                if (json.RootElement.TryGetProperty("rows", out var rows))
                {
                    if (rows.GetArrayLength() == 0)
                    {
                        throw new InvalidDataException($"Empty parameter table: {path}.");
                    }
                    for (int i = 1; i <= rows.GetArrayLength(); ++i)
                    {
                        yield return [path, i];
                    }
                }
                else
                {
                    yield return [path, 0];
                }
            }
        }
    }

    [BattleCaseTheory, MemberData(nameof(Cases))]
    public void Run(string path, int row) => BattleCaseRunner.Run(Path.Combine(AppContext.BaseDirectory, path), Assets, row);
}
