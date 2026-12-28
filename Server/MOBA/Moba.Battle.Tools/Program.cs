using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Moba.Battle;
using Moba.Battle.Simulation;

static BattleScenario Example(decimal duration)
{
    var scenario = new BattleScenario("chase", duration);
    var actor = scenario.Hero("attacker", 1, 1001, new(0, 0));
    var enemy = scenario.Hero("enemy", 7, 1002, new(-6, 0));
    scenario.Setup(actor, new BattleChange(BattleChangeKind.SpendMana, 20));
    scenario.At(0).Move(actor, 127, 0);
    scenario.At(.2m).Attack(actor, enemy);
    scenario.At(.5m).ReleaseStick(actor);
    scenario.At(.9m).Move(actor, 0, 127);
    return scenario;
}

static void Benchmark(BattleAssets assets, int count, int seconds, bool record)
{
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
    var scenario = Example(seconds);
    void Run()
    {
        using var run = scenario.Start(assets, record ? Stream.Null : null);
        run.Complete();
    }
    Run();
    long before = GC.GetAllocatedBytesForCurrentThread();
    var clock = Stopwatch.StartNew();
    for (int i = 0; i < count; i++)
    {
        Run();
    }
    clock.Stop();
    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
    double steps = (double)count * seconds * BattleInstance.FrameRate;
    Console.WriteLine($"record={record} matches={count} seconds/match={seconds} steps={steps} " +
        $"us/step={clock.Elapsed.TotalMicroseconds / steps:F2} bytes/step={bytes / steps:F1} matches/s={count / clock.Elapsed.TotalSeconds:F2}");
}

try
{
    CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    var assets = new BattleAssets();
    switch (args)
    {
        case ["report", var directory, var outputPath]:
            return BattleTestReport.Run(directory, outputPath, assets);
        case ["trace", var path, var destination]:
        {
#if DE_DEBUG
            using var output = new StreamWriter(File.Open(destination, FileMode.CreateNew, FileAccess.Write));
            BattleNavigationTrace.Run(path, assets.Heroes, assets.Map, output.WriteLine);
            break;
#else
            throw new InvalidOperationException("Navigation tracing requires DE_DEBUG.");
#endif
        }
        case ["sample", var path]:
        {
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Expected a .json output path.");
            }
            using var output = File.Open(path, FileMode.CreateNew, FileAccess.Write);
            using var run = Example(5).Start(assets, output);
            run.Complete();
            Console.WriteLine($"Recorded {run.EndFrame} steps to {path}");
            break;
        }
        case ["verify" or "play", var path]:
        {
            if (args[0] == "verify")
            {
                if (!BattleCase.TryParsePath(path, out var source, out var variant))
                {
                    throw new InvalidDataException("Expected a .json file.");
                }
                int cases = BattleCaseRunner.Run(source, assets, variant);
                Console.WriteLine($"Verified {cases} case(s).");
                break;
            }
            using var file = BattleReplayFile.Open(path, assets.Heroes, assets.Map);
            var runner = new BattleReplayRunner(file);
            while (true)
            {
                Console.Write($"step={runner.Current}/{file.Count} [step | seek seconds | run | quit] > ");
                var line = Console.ReadLine()?.Trim();
                if (line is null or "quit")
                {
                    break;
                }
                if (line == "run")
                {
                    runner.End();
                }
                else if (line is "" or "step")
                {
                    if (runner.Current < file.Count)
                    {
                        runner.Step();
                    }
                }
                else if (line.StartsWith("seek ") && decimal.TryParse(line.AsSpan(5), out decimal t)
                    && t >= 0 && t <= file.Count / (decimal)BattleInstance.FrameRate)
                {
                    runner.Seek(t);
                }
                var frame = runner.Frame;
                for (int i = 0; i < frame.State.Heroes.Length; i++)
                {
                    var hero = frame.State.Heroes[i];
                    Console.WriteLine($"seat={i + 1} position={hero.Position} hp={hero.Health} mana={hero.Mana} control={hero.Movement.Control}");
                }
                foreach (var item in frame.Operations)
                {
                    string detail = item.Kind switch
                    {
                        ReplayOperationKind.Command => $"#{item.Input.CommandSeq} {(BattleCommandType)item.Input.CommandType} {item.Result}",
                        ReplayOperationKind.Change when item.Change.Handle != 0 => $"{item.Change.Kind} handle={item.Change.Handle}",
                        ReplayOperationKind.Change => $"{item.Change.Kind} amount={item.Change.Amount}",
                        ReplayOperationKind.Probe => item.Probe.ToString(),
                        _ => ""
                    };
                    Console.WriteLine($"entity={item.Entity.Value} {item.Kind} {detail}");
                }
                for (int i = 0; i < frame.State.Events.Length; ++i)
                {
                    var result = frame.State.Events[i];
                    Console.WriteLine($"event={i} {result.Type} source={result.Source.Value} target={result.Target.Value} amount={result.Amount}");
                }
            }
            break;
        }
        case ["bench", var matches, var seconds]:
#if DEBUG
            const string mode = "Debug";
#else
            const string mode = "Release";
#endif
            Console.WriteLine($"{mode} {RuntimeInformation.FrameworkDescription} {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}");
            Benchmark(assets, int.Parse(matches), int.Parse(seconds), false);
            Benchmark(assets, int.Parse(matches), int.Parse(seconds), true);
            break;
        default:
            Console.Error.WriteLine("report <tests-directory> <report.html> | sample <new.json> | verify <file.json> | play <file.json> | trace <file.json> <new.trace> | bench <matches> <seconds>");
            return 2;
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return args is ["report", ..] ? 2 : 1;
}
