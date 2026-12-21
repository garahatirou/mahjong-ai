using System.Diagnostics;
using System.Text.Json;

static class ModuleTests
{
    static readonly Dictionary<string, string> Faults = new()
    {
        ["missing"] = "startup",
        ["exit"] = "exit",
        ["timeout"] = "timeout",
        ["partial"] = "timeout",
        ["no-read"] = "timeout",
        ["bad-utf8"] = "invalid_utf8",
        ["malformed"] = "invalid_json",
        ["blank"] = "invalid_json",
        ["duplicate-field"] = "invalid_json",
        ["non-object"] = "invalid_response",
        ["wrong-type"] = "invalid_response",
        ["missing-id"] = "invalid_response",
        ["string-id"] = "invalid_response",
        ["wrong-request"] = "request_mismatch",
        ["duplicate-response"] = "request_mismatch",
        ["illegal"] = "illegal_action",
        ["second-round"] = "illegal_action",
        ["reaction"] = "illegal_action",
        ["after-call"] = "illegal_action",
        ["after-riichi"] = "illegal_action"
    };

    public static void CheckConnections()
    {
        var settings = Settings.Load("Config/settings.json");
        foreach (var seat in settings.players)
        {
            var result = ModuleTest.Run(seat, settings.rules, settings.response_timeout_ms);
            Scenario.Check(result.Code == "ok", $"seat {seat.seat}: {result}");
        }
        var probe = new SeatConfig(2, Executable("Mahjong.Tests"), []);
        foreach (var (behavior, code) in Faults.TakeWhile(pair => pair.Key != "second-round"))
        {
            var seat = behavior == "missing" ? probe with { module = Path.Combine(AppContext.BaseDirectory, "missing.exe") }
                : probe with { arguments = ["--fault-player", behavior] };
            var result = ModuleTest.Run(seat, RuleOptions.Legacy, code == "timeout" ? 1200 : 5000);
            Scenario.Check(result.Code == code, $"{behavior} connection: {result}");
        }
        using var cancel = new CancellationTokenSource(300);
        var hung = probe with { arguments = ["--fault-player", "timeout"] };
        Scenario.Check(ModuleTest.Run(hung, settings.rules, 5000, cancel.Token).Code == "cancelled", "test cancellation");
        Console.WriteLine("Connection tests passed: four seats, startup, protocol errors, timeout, cancellation");
    }

    static string hostExecutable = Executable("Mahjong.Host");
    public static void Run(string? hostPath = null)
    {
        hostExecutable = hostPath ?? Executable("Mahjong.Host");
        // East declares, then wins 18,000 from West. A penalty on West must end the match.
        RunHost("match", 52872, "after-riichi", "ok", "ok", "ok");
        RunHost("match", 52872, "declare", "ok", "illegal", "ok");
        Console.WriteLine("Substitute ron and penalty bankruptcy passed");
        foreach (var behavior in Faults.Keys)
        {
            int seed = behavior == "after-riichi" ? 1488 : 123;
            RunHost("test", seed, behavior, "ok", "ok", "ok");
            RunHost("match", seed, behavior, "ok", "ok", "ok");
            Console.WriteLine($"Module {behavior}: test + match passed");
        }
        RunHost("test", 123, "ok", "stderr", "ok", "ok");
        RunHost("match", 123, "ok", "ok", "stderr", "ok");
        RunHost("test", 123, "ok", "ok", "ok", "missing");
        RunHost("match", 123, "missing", "illegal", "malformed", "second-round");
        RunHost("match", 123, "missing", "missing", "missing", "missing");
        Console.WriteLine($"{2 * Faults.Count + 7} module process scenarios passed");
    }

    static string Executable(string name) => Path.Combine(AppContext.BaseDirectory, name + ".exe");

    static void RunHost(string mode, int seed, params string[] behaviors)
    {
        string label = $"{mode} {seed} {string.Join(",", behaviors)}";
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"MahjongModuleTest-{Guid.NewGuid():N}"));
        try
        {
            var players = behaviors.Select((behavior, seat) => new
            {
                seat,
                module = behavior == "missing" ? Path.Combine(directory.FullName, "missing.exe") : Executable("Mahjong.Tests"),
                arguments = new[] { "--fault-player", behavior }
            });
            int timeout = behaviors.Contains("timeout") || behaviors.Contains("partial") || behaviors.Contains("no-read")
                ? 1500 : 5000;
            var settings = new { mode, response_timeout_ms = timeout, players, rules = RuleOptions.Legacy };
            File.WriteAllText(Path.Combine(directory.FullName, "settings.json"), JsonSerializer.Serialize(settings));
            var start = new ProcessStartInfo(hostExecutable)
            {
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
                WorkingDirectory = directory.FullName,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            ModuleLaunch.Add(start, "settings.json");
            ModuleLaunch.Add(start, seed.ToString());
            using var host = Process.Start(start) ?? throw new Exception("Cannot launch host");
            var output = host.StandardOutput.ReadToEndAsync();
            var error = host.StandardError.ReadToEndAsync();
            if (!host.WaitForExit(30000))
            {
                TestProcess.Stop(host);
                host.WaitForExit(3000);
                throw new Exception("Host exceeded the watchdog limit");
            }
            if (!Task.WaitAll([output, error], 3000)) throw new Exception("Child process still owns output pipe");
            bool abort = mode == "test" && behaviors.Any(Faults.ContainsKey);
            if (host.ExitCode != (abort ? 1 : 0))
                throw new Exception($"Unexpected exit {host.ExitCode}: {error.Result} {output.Result}");

            var path = Directory.GetFiles(Path.Combine(directory.FullName, "Replays"), "*.jsonl").Single();
            VerifyReplay(path, behaviors, abort, error.Result, seed);
            ReplayTests.CheckMatch(path, abort);
            for (int seat = 0; seat < 4; seat++)
            {
                if (Faults.ContainsKey(behaviors[seat]) || abort && behaviors[0] == "missing") continue;
                string status = File.ReadAllText(Path.Combine(directory.FullName, $"end-{seat}.txt"));
                Check(status == (abort ? "aborted" : "completed"), $"Seat {seat} missed final status");
            }
        }
        catch (Exception ex)
        {
            throw new Exception($"{label}: {ex.Message}", ex);
        }
        finally
        {
            // Only the unique directory created by this individual test.
            directory.Delete(recursive: true);
        }
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static int[] Scores(JsonElement data) => data.GetProperty("scores").Deserialize<int[]>()!;

    static void VerifyReplay(string path, string[] behaviors, bool abort, string stderr, int seed)
    {
        var failed = new HashSet<int>();
        var penalties = new HashSet<int>();
        var substitutes = new HashSet<int>();
        var unanswered = new HashSet<int>();
        int[] scores = [25000, 25000, 25000, 25000];
        int rounds = 0;
        bool inRound = false;
        bool ended = false;
        string? failureReason = null;
        int pot = 0;
        foreach (var line in File.ReadLines(path))
        {
            using var doc = JsonDocument.Parse(line);
            var data = doc.RootElement;
            string kind = data.GetProperty("type").GetString()!;
            Check(!ended, "Events after match_end");
            if (abort && failed.Count > 0) Check(kind == "match_end", "Continued after a test fault");
            switch (kind)
            {
                case "round_start":
                    Check(!inRound && failed.SetEquals(penalties), "Missing penalty before deal");
                    Check(Scores(data).SequenceEqual(scores), "Wrong scores at next deal");
                    inRound = true;
                    rounds++;
                    break;
                case "fault":
                    int seat = data.GetProperty("seat").GetInt32();
                    string behavior = behaviors[seat];
                    Check(failed.Add(seat), "Repeated fault");
                    Check(Faults.TryGetValue(behavior, out var code) && data.GetProperty("code").GetString() == code,
                        $"Unexpected fault: {line}");
                    failureReason = data.GetProperty("reason").GetString()!;
                    Check(failureReason.Contains($"Seat {seat}") && stderr.Contains(failureReason), "Missing fault diagnostic");
                    Check(behavior != "missing" || rounds == 0, "Late startup fault");
                    Check(behavior != "second-round" || rounds == 2, "Wrong fault round");
                    Check(behavior != "after-riichi" || pot == 1, "Fault before deposit");
                    string phase = data.GetProperty("phase").GetString()!;
                    if (behavior == "reaction") Check(phase == "reaction", "Wrong reaction phase");
                    if (behavior == "after-call") Check(phase == "after_call", "Wrong post-call phase");
                    var requestId = data.GetProperty("request_id");
                    if (requestId.ValueKind == JsonValueKind.Number) unanswered.Add(requestId.GetInt32());
                    break;
                case "decision":
                    int actor = data.GetProperty("seat").GetInt32();
                    bool substitute = data.GetProperty("substitute").GetBoolean();
                    Check(substitute == failed.Contains(actor), "Substitution changed at wrong time");
                    if (!substitute) break;
                    substitutes.Add(actor);
                    bool replacing = unanswered.Remove(data.GetProperty("requestId").GetInt32());
                    var choice = data.GetProperty("choice");
                    string action = choice.GetProperty("action").GetString()!;
                    if (replacing && behaviors[actor] == "after-riichi")
                        Check(action == (seed == 1488 ? "tsumo" : "ron"), "Substitute missed a win");
                    string decisionPhase = data.GetProperty("phase").GetString()!;
                    Check(decisionPhase switch
                    {
                        "reaction" or "chankan" => action is "pass" or "ron",
                        "after_call" => action == "discard" && choice.GetProperty("id").GetInt32() == 1,
                        "draw" => action == "tsumo" || action == "discard" && choice.GetProperty("tsumogiri").GetBoolean(),
                        _ => false
                    }, "Invalid substitute decision");
                    break;
                case "round_end":
                    Check(inRound, "Unpaired round_end");
                    inRound = false;
                    scores = Scores(data);
                    pot = data.GetProperty("pot").GetInt32();
                    break;
                case "event":
                    string tag = data.GetProperty("event_type").GetString()!;
                    var payload = data.GetProperty("payload");
                    if (tag == "riichi")
                    {
                        scores = Scores(payload);
                        pot = payload.GetProperty("pot").GetInt32();
                    }
                    if (tag != "penalty") break;
                    int debtor = payload.GetProperty("seat").GetInt32();
                    Check(!inRound && failed.Contains(debtor) && penalties.Add(debtor), "Duplicate or premature penalty");
                    for (int i = 0; i < 4; i++) scores[i] += i == debtor ? -9000 : 3000;
                    Check(scores.SequenceEqual(Scores(payload)), "Incorrect transfer");
                    break;
                case "match_end":
                    ended = true;
                    Check(data.GetProperty("status").GetString() == (abort ? "aborted" : "completed"), "Wrong status");
                    if (abort)
                    {
                        Check(data.GetProperty("reason").GetString() == failureReason &&
                            data.GetProperty("pot").GetInt32() == pot && Scores(data).SequenceEqual(scores),
                            "Aborted match lost its reason, scores or sticks");
                    }
                    else
                    {
                        Check(!inRound && rounds > 0 && unanswered.Count == 0, "Unfinished round or missing fallback");
                        var results = data.GetProperty("results").EnumerateArray().ToArray();
                        Check(results.Length == 4 && results.Sum(r => r.GetProperty("score").GetInt32()) == 100000,
                            "Invalid final scores");
                        if (behaviors[0] == "declare")
                            Check(rounds == 1 && scores[2] == -2000 && results[^1].GetProperty("score").GetInt32() == -2000,
                                "Penalty did not trigger immediate bankruptcy");
                    }
                    break;
            }
            Check(scores.Sum() + pot * 1000 == 100000, "Point conservation");
        }
        Check(ended, "Missing match_end");
        Check(failed.SetEquals(Enumerable.Range(0, 4).Where(i => Faults.ContainsKey(behaviors[i]))), "Fault not detected");
        Check(abort ? penalties.Count == 0 && substitutes.Count == 0 :
            failed.SetEquals(penalties) && failed.SetEquals(substitutes), "Incorrect penalty or substitute seats");
    }
}
