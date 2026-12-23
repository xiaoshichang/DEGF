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
    for (int i = 0; i < count; i++) Run();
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
        case ["sample", var path]:
        {
            using var output = File.Open(path, FileMode.CreateNew, FileAccess.Write);
            using var run = Example(5).Start(assets, output);
            run.Complete();
            Console.WriteLine($"Recorded {run.EndFrame} steps to {path}");
            break;
        }
        case ["verify" or "play", var path]:
        {
            using var file = new BattleReplayFile(File.OpenRead(path), assets.Heroes, assets.Map);
            using var runner = new BattleReplayRunner(file);
            if (args[0] == "verify")
            {
                while (runner.Current < file.Count) runner.Step();
                Console.WriteLine($"Verified {file.Count} steps.");
                break;
            }
            while (true)
            {
                Console.Write($"step={runner.Current}/{file.Count} [step | seek seconds | run | quit] > ");
                var line = Console.ReadLine()?.Trim();
                if (line is null or "quit") break;
                if (line == "run")
                {
                    while (runner.Current < file.Count) runner.Step();
                }
                else if (line is "" or "step")
                {
                    if (runner.Current < file.Count) runner.Step();
                }
                else if (line.StartsWith("seek ") && decimal.TryParse(line.AsSpan(5), out decimal t)
                    && t >= 0 && t <= file.Count / (decimal)BattleInstance.FrameRate) runner.Seek(t);
                if (runner.Current == 0) continue;
                var frame = file.Read(runner.Current);
                Console.WriteLine($"sync={frame.Digest.Sync:X16} simulation={frame.Digest.Simulation:X16}");
                foreach (var item in frame.Events)
                {
                    string detail = item.Kind switch
                    {
                        ReplayEventKind.Command => $"#{item.Input.CommandSeq} {(BattleCommandType)item.Input.CommandType} {item.Result}",
                        ReplayEventKind.Change when item.Change.Handle != 0 => $"{item.Change.Kind} handle={item.Change.Handle}",
                        ReplayEventKind.Change => $"{item.Change.Kind} amount={item.Change.Amount}",
                        ReplayEventKind.Probe => item.Probe.ToString(),
                        _ => ""
                    };
                    Console.WriteLine($"entity={item.Entity.Value} {item.Kind} {detail}");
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
            Console.Error.WriteLine("sample <new.mbr> | verify <file.mbr> | play <file.mbr> | bench <matches> <seconds>");
            return 2;
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
