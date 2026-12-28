using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Moba.Battle.Simulation;

/// <summary>全量执行场景和契约，每组参数独立记录。单个用例失败不影响后续执行。</summary>
internal static class BattleTestReport
{
    private sealed record Result(string Path, string Group, string Intent, string Flow, string Expected,
        double Milliseconds, string? Error, string? Condition);

    public static int Run(string directory, string output, BattleAssets assets)
    {
        var root = Path.GetFullPath(directory);
        var report = Path.GetFullPath(output);
        if (!report.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Expected an HTML output path.");
        }

        var started = DateTimeOffset.Now;
        var timer = Stopwatch.StartNew();
        var results = new List<Result>();
        int files = 0;
        foreach (string folder in new[] { "Cases", "Contracts" })
        {
            var paths = Directory.GetFiles(Path.Combine(root, folder), "*.json", SearchOption.AllDirectories);
            if (paths.Length == 0)
            {
                throw new InvalidDataException($"No battle tests found in {folder}.");
            }
            foreach (string path in paths.Order(StringComparer.Ordinal))
            {
                files++;
                RunFile(path, assets, results);
            }
        }

        timer.Stop();
        int failed = results.Count(r => r.Error != null);
        using var reader = new StreamReader(typeof(BattleTestReport).Assembly.GetManifestResourceStream("BattleTestReport.html")!);
        string html = reader.ReadToEnd()
            .Replace("@@DATE@@", started.ToString("yyyy-MM-dd HH:mm:ss zzz"))
            .Replace("@@TIME@@", timer.Elapsed.TotalSeconds.ToString("0.00"))
            .Replace("@@FILES@@", files.ToString())
            .Replace("@@TOTAL@@", results.Count.ToString())
            .Replace("@@PASSED@@", (results.Count - failed).ToString())
            .Replace("@@FAILED@@", failed.ToString())
            .Replace("@@ROWS@@", Render(root, results));

        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllText(report, html, Encoding.UTF8);
        Console.WriteLine($"Files: {files}  Tests: {results.Count}  Passed: {results.Count - failed}  Failed: {failed}");
        Console.WriteLine($"Report: {report}");
        return failed == 0 ? 0 : 1;
    }

    private static void RunFile(string path, BattleAssets assets, List<Result> results)
    {
        string intent = "", flow = "", expected = "";
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = json.RootElement;
            intent = root.GetProperty("intent").GetString() ?? "";
            flow = root.GetProperty("flow").GetString() ?? "";
            expected = root.GetProperty("expected").GetString() ?? "";
            if (root.TryGetProperty("rows", out var rows))
            {
                if (rows.GetArrayLength() == 0)
                {
                    throw new InvalidDataException("Empty parameter table.");
                }
                for (int i = 1; i <= rows.GetArrayLength(); i++)
                {
                    RunGroup(i, $"参数行 {i}");
                }
            }
            else
            {
                int variants = root.TryGetProperty("variants", out var value) ? value.GetArrayLength() : 0;
                RunGroup(0, variants == 0 ? "" : "主场景");
                for (int i = 1; i <= variants; i++)
                {
                    RunGroup(i, $"变体 #{i}");
                }
            }
        }
        catch (Exception error)
        {
            Record("文件解析", 0, error);
        }

        void RunGroup(int index, string group)
        {
            long start = Stopwatch.GetTimestamp();
            Exception? failure = null;
            try { BattleCaseRunner.Run(path, assets, index, includeVariants: false); }
            catch (Exception error) { failure = error; }
            Record(group, Stopwatch.GetElapsedTime(start).TotalMilliseconds, failure);
        }

        void Record(string group, double ms, Exception? error)
        {
            var messages = new List<string>();
            string? condition = null;
            for (var current = error; current != null; current = current.InnerException)
            {
                messages.Add(current.Message.Replace(path, Path.GetFileName(path)));
                condition ??= (current as ScenarioFailure)?.Condition;
            }
            string? detail = error == null ? null : string.Join(Environment.NewLine, messages);
            if (detail != null)
            {
                Console.Error.WriteLine($"[FAIL] {group} {detail}");
            }
            results.Add(new Result(path, group, intent, flow, expected, ms, detail, condition));
        }
    }

    private static string Render(string root, List<Result> results)
    {
        static string Escape(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder();
        foreach (var row in results.OrderBy(r => r.Error == null))
        {
            bool failed = row.Error != null;
            string path = Path.GetRelativePath(root, row.Path).Replace('\\', '/');
            string folder = path[..path.LastIndexOf('/')];
            string title = Path.GetFileNameWithoutExtension(path);
            html.AppendLine($"""
                <details class="{(failed ? "fail" : "pass")}" {(failed ? "open" : "")}>
                  <summary>
                    <span class="badge">{(failed ? "失败" : "通过")}</span>
                    <span class="name"><small>{Escape(folder)}</small><b>{Escape(title)}</b> <em>{Escape(row.Group)}</em></span>
                    <span class="intent">{Escape(row.Intent)}</span>
                    <span class="time">{row.Milliseconds:0.00} ms</span>
                  </summary>
                  <div class="body">
                """);
            if (row.Condition != null)
            {
                html.AppendLine($"<h3>失败条件</h3><pre>{Escape(row.Condition)}</pre>");
            }
            if (row.Error != null)
            {
                html.AppendLine($"<h3>失败详情</h3><pre>{Escape(row.Error)}</pre>");
            }
            html.AppendLine($"""
                    <p><strong>流程</strong>{Escape(row.Flow)}</p>
                    <p><strong>预期</strong>{Escape(row.Expected)}</p>
                    <a href="{Escape(new Uri(row.Path).AbsoluteUri)}">{Escape(path)}</a>
                  </div>
                </details>
                """);
        }
        return html.ToString();
    }
}
