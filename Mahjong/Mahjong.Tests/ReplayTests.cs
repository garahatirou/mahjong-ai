using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

static class ReplayTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Replay: " + message);
    }

    static string RunCommand(string[] args, string input = "", int expected = 0)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = ReplayCommand.Run(args, new StringReader(input), output, error);
        Check(code == expected, $"exit {code}, expected {expected}. {error}");
        if (expected == 0) Check(error.ToString() == "", "unexpected stderr");
        else Check(output.ToString() == "" && error.ToString().Length > 0, "invalid log produced output");
        return expected == 0 ? output.ToString() : error.ToString();
    }

    public static void CheckMatch(string path, bool abort)
    {
        string summary = RunCommand([path, "--summary"]);
        Check(summary.Contains(abort ? "対局中断" : "最終順位") &&
              !summary.Contains(abort ? "最終順位" : "対局中断"), "incorrect completion status");
        int penalties = File.ReadLines(path).Count(line => line.Contains("\"event_type\":\"penalty\""));
        Check(summary.Split(new[] { "罰点" }, StringSplitOptions.None).Length == penalties + 1, "penalty count");
    }

    static void CheckStandalone(string path, string summary)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Mahjong.Host.exe"))
        {
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8
        };
        ModuleLaunch.Add(start, "--replay");
        ModuleLaunch.Add(start, path);
        ModuleLaunch.Add(start, "--summary");
        using var host = Process.Start(start) ?? throw new Exception("Cannot start replay");
        var output = host.StandardOutput.ReadToEndAsync();
        var error = host.StandardError.ReadToEndAsync();
        if (!host.WaitForExit(15000))
        {
            TestProcess.Stop(host);
            throw new Exception("Replay timed out");
        }
        Check(host.ExitCode == 0 && output.Result == summary && error.Result == "", "standalone command");
        Check(!Directory.Exists(Path.Combine(start.WorkingDirectory, "Replays")), "created a new replay");
    }

    static List<string> Generate(RuleOptions? rules = null)
    {
        const int seed = 193;
        var match = new Match(seed, rules ?? RuleOptions.Legacy);
        var rows = new List<string>();
        void Record(object row) => rows.Add(JsonSerializer.Serialize(row));
        var players = Enumerable.Range(0, 4).Select(seat => new { seat, module = "absent.exe", arguments = Array.Empty<string>() });
        var settings = JsonSerializer.SerializeToNode(new { mode = "test", response_timeout_ms = 5000, players })!;
        if (rules != null) settings["rules"] = JsonSerializer.SerializeToNode(rules);
        Record(new { type = "header", settings, seed, wall_version = "net10-shuffle-v1", protocol_version = 1,
            ruleset = rules == null ? Match.FixedRuleset : Match.Ruleset });
        Choice? Choose(int seat, object message)
        {
            if (message is not Request request) return null;
            return request.legal_actions.FirstOrDefault(a => a.action is "ron" or "tsumo" or "kyuushu_kyuuhai")
                ?? request.legal_actions.FirstOrDefault(a => a.action is "chi" or "pon" or "daiminkan" or "ankan" or "kakan")
                ?? Match.Substitute(request);
        }
        Record(match.Play(new TableIO(Choose, Record, match.Broken)));
        return rows;
    }

    public static void CheckAndroidTimeline(string? fixturePath = null)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"MahjongReplayCatalog-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var rows = Generate(RuleOptions.Default with { east_only = true });
            var header = JsonNode.Parse(rows[0])!;
            header["settings"]!["players"]![1]!["name"] = "検証AI";
            rows[0] = header.ToJsonString();
            string path = Path.Combine(directory, "20261231-123456-0000001-193.jsonl");
            File.WriteAllLines(path, rows);
            string aborted = Path.Combine(directory, "20261231-123457-0000001-194.jsonl");
            var abortHeader = JsonNode.Parse(rows[0])!;
            abortHeader["seed"] = 194;
            File.WriteAllLines(aborted, [abortHeader.ToJsonString(), JsonSerializer.Serialize(new
            {
                type = "match_end", status = "aborted", reason = "検証用中断", scores = new[] { 25000, 25000, 25000, 25000 }, pot = 0, round = 0, honba = 0
            })]);
            File.WriteAllText(Path.Combine(directory, "partial.jsonl"), rows[0] + "\n");
            File.WriteAllText(Path.Combine(directory, "broken.jsonl"), "invalid json\n");
            var history = ReplayCatalog.List(directory);
            Check(history.Entries.Length == 2 && history.Entries[0].Seed == 194 && history.IncompleteCount == 1 && history.UnreadableCount == 1, "catalog sorting and incomplete records");
            var entry = history.Entries.Single(e => e.Completed);
            Check(entry.EastOnly && entry.Names[1] == "検証AI" && entry.Standings.Length == 4 && entry.RoundCount > 0, "catalog metadata");
            Check(ReplayCatalog.List(directory, 193).Entries.All(e => e.Seed != 193) && ReplayCatalog.List(directory, completedOnly: true).Entries.Length == 1, "resumable match hidden");
            var log = ReplayLog.Load(path);
            var frames = ReplayTimeline.Build(log);
            var first = frames[0].Board!;
            Check(frames[0].RoundStart && first.Hands.All(h => h.Length == 13) && first.State.players.All(p => p.river.Count == 0), "visual initial hands");
            var draw = frames.First(f => f.Text.Contains("ツモ") && f.Board?.State.self.drawn_tile != null).Board!;
            Check(draw.Hands[0].Length == 14 && draw.State.self.hand.Length == 13 && first.Hands[0].Length == 13, "draw and independent snapshot");
            Check(frames.Any(f => f.Board?.State.players.Any(p => p.river.Count != 0) == true) && frames.Any(f => f.Result?.GetProperty("type").GetString() == "round_end"), "visual river and round result");
            Check(frames[^1].Text.Contains("検証AI") && frames[^1].Result?.GetProperty("status").GetString() == "completed", "visual final names");
            Check(frames.Count(f => f.RoundStart) == entry.RoundCount && ReplayTimeline.Build(ReplayLog.Load(aborted)).Single().Result?.GetProperty("status").GetString() == "aborted", "round navigation and aborted replay");
            Check(File.ReadLines(path).SequenceEqual(rows), "replay remains unchanged");
            if (fixturePath != null) File.Copy(path, fixturePath, overwrite: true);
            Console.WriteLine("Android replay: catalog, hidden ongoing match, complete/aborted timeline, snapshots, player names and source preservation passed");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public static void Run()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"MahjongReplay-{Guid.NewGuid():N}"));
        try
        {
            string path = Path.Combine(folder.FullName, "牌譜 193.jsonl");
            var custom = new RuleOptions { red_fives = false, open_tanyao = false, ippatsu = false,
                nagashi_mangan = false, kiriage_mangan = true };
            var configured = Generate(custom);
            Check(configured.SequenceEqual(Generate(custom)), "custom rules reproducibility");
            File.WriteAllLines(path, configured);
            var replay = ReplayLog.Load(path);
            var wall = replay.Rows[1].GetProperty("wall").Deserialize<string[]>()!;
            Check(wall.Length == 136 && wall.All(c => c[0] != '0') && Tiles.Counts(wall).All(n => n == 4),
                "custom replay wall");
            var marked = custom with { wareme = new(WaremeMode.Big, apply_honba: true, apply_noten: true) };
            var multiplied = Generate(marked);
            Check(multiplied.SequenceEqual(Generate(marked)), "wareme reproducibility");
            File.WriteAllLines(path, multiplied);
            var checkedLog = ReplayLog.Load(path);
            var walls = replay.Rows.Where(r => r.GetProperty("type").GetString() == "round_start")
                .Select(r => r.GetProperty("wall").GetRawText());
            var markedWalls = checkedLog.Rows.Where(r => r.GetProperty("type").GetString() == "round_start")
                .Select(r => r.GetProperty("wall").GetRawText());
            Check(walls.SequenceEqual(markedWalls) && RunCommand([path, "--summary"]).Contains("割れ目"), "independent walls");
            var tampered = JsonNode.Parse(multiplied[1])!;
            tampered["wareme"]!["dice"]![0] = 7;
            multiplied[1] = tampered.ToJsonString();
            File.WriteAllLines(path, multiplied);
            Check(RunCommand([path], expected: 1).Contains("2行目"), "invalid dice rejected");
            var scoring = custom with { counted_yakuman = CountedYakuman.Double, double_wind_pair_fu = 4 };
            File.WriteAllLines(path, Generate(scoring));
            Check(ReplayLog.Load(path).CountedMode == CountedYakuman.Double, "v4 custom scoring");
            var v4 = Generate(scoring);
            var old = JsonNode.Parse(v4[0])!;
            old["ruleset"] = Match.Version4;
            old["settings"]!["rules"]!.AsObject().Remove("local");
            v4[0] = old.ToJsonString();
            File.WriteAllLines(path, v4);
            Check(ReplayLog.Load(path).CountedMode == CountedYakuman.Double, "v4 scoring preserved");
            var v2 = configured.ToArray();
            var header = JsonNode.Parse(v2[0])!;
            header["ruleset"] = Match.Version3;
            foreach (var key in new[] { "counted_yakuman", "double_wind_pair_fu" }) header["settings"]!["rules"]!.AsObject().Remove(key);
            v2[0] = header.ToJsonString();
            File.WriteAllLines(path, v2);
            Check(ReplayLog.Load(path).CountedMode == CountedYakuman.Off, "v3 league scoring");
            header["ruleset"] = Match.Version2;
            foreach (var key in new[] { "ron", "bust", "draws" }) header["settings"]!["rules"]!.AsObject().Remove(key);
            v2[0] = header.ToJsonString();
            File.WriteAllLines(path, v2);
            Check(ReplayLog.Load(path).Current, "v2 compatibility");
            var tied = Match.LeagueResult([30000, 30000, 30000, 8000], 2).results;
            Check(tied.Select(r => r.rank).SequenceEqual(new[] { 1, 1, 1, 4 }) &&
                tied.Select(r => r.score).SequenceEqual(new[] { 30800, 30600, 30600, 8000 }) &&
                tied.Select(r => r.points).SequenceEqual(new[] { 17.5m, 17.3m, 17.2m, -52m }), "league three-way split");
            var negative = new Match(193);
            negative.Scores[0] = -1000;
            negative.Scores[1] = 51000;
            var end = negative.Play(new TableIO((_, message) => message is Request r ? Match.Substitute(r) : null,
                _ => { }, negative.Broken));
            Check(negative.RoundIndex == 7 && end.results.Sum(r => r.points) == 0, "negative balance plays through south four");
            var rows = Generate();
            var previous = rows.ToArray();
            var oldHeader = JsonNode.Parse(previous[0])!;
            oldHeader["ruleset"] = Match.PreviousRuleset;
            oldHeader["settings"]!["rules"] = JsonSerializer.SerializeToNode(RuleOptions.Legacy);
            oldHeader["settings"]!["rules"]!.AsObject().Remove("m_league");
            previous[0] = oldHeader.ToJsonString();
            if (JsonNode.Parse(previous[^1]) is JsonObject last && last.Remove("bust")) previous[^1] = last.ToJsonString();
            File.WriteAllLines(path, previous);
            Check(ReplayLog.Load(path).Current, "verify pre-league custom replay");
            File.WriteAllLines(path, rows);
            var summary = RunCommand([path, "--summary"]);
            CheckStandalone(path, summary);
            Check(summary.Contains("九種九牌") && summary.Contains("最終順位") && !summary.Contains("ツモ切り"), "summary");
            var full = RunCommand([path]);
            Check(full.Contains("チー [") && full.Contains("ツモ切り") && full.Contains("表示牌"), "timeline");
            var steps = RunCommand([path, "--step"], "\nB\nn\nq\n");
            Check(steps.Split(new[] { "[1/" }, StringSplitOptions.None).Length == 3 && steps.Contains("[2/") && steps.Contains("東1局 1本場")
                  && steps.Contains("席3(北)") && !steps.Contains("最終順位"), "navigation");
            Check(File.ReadLines(path).SequenceEqual(rows), "source log changed");
            var legacy = rows.ToArray();
            legacy[0] = legacy[0].Replace(Match.FixedRuleset, "calls-v1");
            File.WriteAllLines(path, legacy);
            Check(RunCommand([path, "--summary"]).Contains("旧版・記録点"), "legacy log not labeled");

            void Reject(int index, string replacement, int? detectedLine = null)
            {
                string original = rows[index];
                rows[index] = replacement;
                File.WriteAllLines(path, rows);
                string message = RunCommand([path], expected: 1);
                Check(message.Contains($"{detectedLine ?? index + 1}行目"), $"missing line number: {message}");
                rows[index] = original;
            }
            void Change(string kind, Action<JsonNode> mutate, int? detectedLine = null)
            {
                int index = rows.FindIndex(l => l.StartsWith($"{{\"type\":\"{kind}\""));
                var data = JsonNode.Parse(rows[index])!;
                mutate(data);
                Reject(index, data.ToJsonString(), detectedLine);
            }
            Reject(0, "{");
            Reject(0, "{\"type\":\"header\",\"type\":\"header\"}");
            Change("header", data => data["wall_version"] = "unknown");
            Change("header", data => data["ruleset"] = "unknown");
            Change("header", data => data["seed"] = 194, detectedLine: 2); // First wall disagrees.
            Change("round_start", data => data["hands"]![0]![0]!["code"] = "9z");
            Change("draw", data => data["drawn"]!["id"] = -1);
            Change("decision", data => data["choice"]!["id"] = 999);
            Change("decision", data => data["substitute"] = true);
            Change("round_end", data => data["scores"]![0] = 0);
            Change("match_end", data => data["results"]![0]!["score"] = 0);
            File.WriteAllLines(path, rows.Take(rows.Count - 1));
            RunCommand([path], expected: 1);
            File.WriteAllLines(path, rows.Append(rows[^1]));
            RunCommand([path], expected: 1);
            RunCommand([], expected: 2);
            RunCommand([path, "--unknown"], expected: 2);
            RunCommand([Path.Combine(folder.FullName, "missing.jsonl")], expected: 1);
            Console.WriteLine("Replay navigation, timeline, summary and invalid log tests passed");
        }
        finally { folder.Delete(recursive: true); }
    }
}
