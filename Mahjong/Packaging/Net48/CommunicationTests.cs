using System.Diagnostics;
using System.Text.Json;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
try { Run(); }
catch (Exception error)
{
    Console.Error.WriteLine(error.GetType().Name + ": " + error.Message);
    Environment.ExitCode = 1;
}

static void Run()
{
    var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"麻雀 AI {Guid.NewGuid():N}"));
    try
    {
        string script = Path.Combine(folder.FullName, "外部 テスト.py");
        string marker = Path.Combine(folder.FullName, "起動 結果.json");
        File.WriteAllText(script, """
            import json, subprocess, sys, time
            line = sys.stdin.buffer.readline().decode('utf-8')
            assert json.loads(line)['type'] == 'match_start'
            if sys.argv[1] == 'args':
                while json.loads(sys.stdin.buffer.readline())['type'] != 'action_request':
                    pass
                print(json.dumps(sys.argv[2:], ensure_ascii=False), file=sys.stderr)
                print('invalid')
                sys.stdin.buffer.read()
            else:
                child = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(30)'])
                with open(sys.argv[2], 'w') as f:
                    json.dump(child.pid, f)
                time.sleep(30)
            """);
        string[] values = ["", "日本語 牌", "x\"y", @"末尾\", "a\\\\\"b", @"C:\a b\\", "a\tb"];
        var seat = new SeatConfig(0, script, ["args", .. values], runtime: ScriptRuntime.Detect("Python 3"));
        var reply = ModuleTest.Run(seat, RuleOptions.Default, 5000);
        Scenario.Check(reply.Code == "invalid_json" &&
            JsonSerializer.Deserialize<string[]>(reply.Diagnostic)!.SequenceEqual(values), $"arguments: {reply}");
        foreach (bool cancel in new[] { false, true })
        {
            if (File.Exists(marker)) File.Delete(marker);
            using var source = new CancellationTokenSource();
            if (cancel) source.CancelAfter(2000);
            var hung = seat with { arguments = ["hang", marker] };
            var result = ModuleTest.Run(hung, RuleOptions.Default, cancel ? 10000 : 2000, source.Token);
            Scenario.Check(result.Code == (cancel ? "cancelled" : "timeout") && result.Milliseconds < 6000, result.ToString());
            int pid = int.Parse(File.ReadAllText(marker));
            Process? child = null;
            try { child = Process.GetProcessById(pid); } catch (ArgumentException) { }
            using (child) Scenario.Check(child == null || child.WaitForExit(2000), "Child process survived");
        }
        Console.WriteLine("UTF-8 diagnostics, Windows argument quoting, timeout and cancellation with descendants passed");
    }
    finally { folder.Delete(true); }

    ScriptTests.Run(null, null);
}

static class Scenario
{
    public static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
