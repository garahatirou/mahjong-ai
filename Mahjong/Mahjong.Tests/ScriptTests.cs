using System.Text.Json;

static class ScriptTests
{
    public static void Run(string? python, string? node)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"Mahjong scripts 日本語 {Guid.NewGuid():N}"));
        try
        {
            var mixed = Settings.Load("Config/scripts.json");
            var py = mixed.players[0] with { runtime = python };
            var js = mixed.players[1] with { runtime = node };
            var exe = mixed.players[2];
#if NETFRAMEWORK
            exe = exe with { module = "Mahjong.BasicAI/bin/Release/net48/Mahjong.BasicAI.exe" };
#endif
            foreach (var seat in new[] { py, js })
            {
                var test = ModuleTest.Run(seat, mixed.rules, mixed.response_timeout_ms);
                Scenario.Check(test.Code == "ok", $"script connection: {test}");
            }
            var bad = Path.Combine(folder.FullName, "bad.js");
            File.WriteAllText(bad, "console.error('test diagnostic'); process.exitCode=1;");
            var failure = ModuleTest.Run(js with { module = bad }, mixed.rules, mixed.response_timeout_ms);
            Scenario.Check(failure.Code == "exit" && failure.Diagnostic.Contains("test diagnostic"), $"stderr: {failure}");
            Console.WriteLine("Python and JavaScript connections and error diagnostics passed");
            string config = Path.Combine(folder.FullName, "同じ 設定.json");
            File.Copy("Config/basic.json", config);
            var cjs = Path.Combine(folder.FullName, "外部 AI.cjs");
            var mjs = Path.Combine(folder.FullName, "外部 AI.mjs");
            string entry = Path.GetFullPath(js.module!);
            File.WriteAllText(cjs, $"require({JsonSerializer.Serialize(entry)});");
            File.WriteAllText(mjs, $"import {JsonSerializer.Serialize(new Uri(entry).AbsoluteUri)};");
            foreach (var (seed, rules) in new[]
            {
                (100, RuleOptions.Default),
                (101, RuleOptions.Default with { open_tanyao = false, red_fives = false,
                    wareme = new WaremeRules(WaremeMode.Quadruple, WaremeMethod.Fixed, 2) })
            })
            {
                string[] Play(params SeatConfig[] seats)
                {
                    var settings = mixed with { rules = rules,
                        players = seats.Select((p, i) => p with { seat = i }).ToArray() };
                    var game = new LiveGame(settings);
                    var end = game.Play(seed, folder.FullName, null);
                    Scenario.Check(end.status == "completed", "script match completion");
                    var replay = ReplayLog.Load(game.ReplayPath!);
                    return replay.Rows.Skip(1).Select(row => row.GetRawText()).ToArray();
                }

                var expected = Play(exe, exe, exe, exe);
                void Compare(string name, params SeatConfig[] seats)
                {
                    var actual = Play(seats);
                    int same = expected.Zip(actual, (x, y) => x == y).TakeWhile(equal => equal).Count();
                    Scenario.Check(same == expected.Length && same == actual.Length,
                        $"{name} seed {seed}: replay differs at line {same + 2}");
                    Console.WriteLine($"{name} seed {seed}: all {same} replay rows matched after header");
                }
                Compare("Python", py, py, py, py);
                Compare("JavaScript", js, js, js, js);
                Compare("Mixed", exe, py with { arguments = ["--config", config] },
                    js with { module = cjs, arguments = ["--config", config] }, js with { module = mjs });
                Console.WriteLine($"Seed {seed}: {expected.Count(line => line.StartsWith("{\"type\":\"decision\""))} decisions");
            }
        }
        finally { folder.Delete(true); }
    }
}
