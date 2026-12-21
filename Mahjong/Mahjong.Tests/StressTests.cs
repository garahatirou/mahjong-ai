using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class StressTests
{
    sealed record Result(int Seed, long Milliseconds, int Rounds, int Decisions, int[] Scores,
        Dictionary<string, int> Events, string Sha256);

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static Result Verify(string path, int seed, long milliseconds, RuleOptions expected)
    {
        var log = ReplayLog.Load(path);
        Check(log.Current && log.Seed == seed, "Wrong replay version or seed");
        var settings = log.Rows[0].GetProperty("settings");
        Check(settings.GetProperty("rules").Deserialize<RuleOptions>() == expected, "Wrong rule profile");
        int redPerSuit = expected.red_fives ? 1 : 0;
        int rounds = 0, decisions = 0, pot = 0;
        int[] scores = [25000, 25000, 25000, 25000];
        int[] before = [];
        var events = new Dictionary<string, int>();
        void Count(string tag) => events[tag] = events.GetValueOrDefault(tag) + 1;
        foreach (var row in log.Rows)
        {
            switch (row.GetProperty("type").GetString())
            {
                case "fault": throw new InvalidDataException(row.GetProperty("reason").GetString());
                case "round_start":
                    before = scores.ToArray();
                    Check(row.GetProperty("scores").Deserialize<int[]>()!.SequenceEqual(scores) &&
                          row.GetProperty("pot").GetInt32() == pot, "Round carryover");
                    string[] wall = row.GetProperty("wall").Deserialize<string[]>()!;
                    Check(wall.Length == 136 && Tiles.Counts(wall).All(n => n == 4) &&
                          new[] { "0m", "0p", "0s" }.All(red => wall.Count(t => t == red) == redPerSuit), "Wall composition");
                    if (row.GetProperty("round").GetInt32() >= 8) Count("west_round");
                    break;
                case "decision":
                    Check(!row.GetProperty("substitute").GetBoolean(), "Unexpected substitute");
                    decisions++;
                    break;
                case "event":
                    var payload = row.GetProperty("payload");
                    switch (row.GetProperty("event_type").GetString())
                    {
                        case "riichi":
                            scores[payload.GetProperty("seat").GetInt32()] -= 1000;
                            pot++;
                            Check(scores.SequenceEqual(payload.GetProperty("scores").Deserialize<int[]>()!) &&
                                  pot == payload.GetProperty("pot").GetInt32(), "Riichi deposit");
                            Count("riichi");
                            break;
                        case "meld": Count(payload.GetProperty("meld").GetProperty("action").GetString()!); break;
                        case "penalty": throw new InvalidDataException("Unexpected penalty");
                    }
                    break;
                case "round_end":
                    rounds++;
                    Count(row.GetProperty("reason").GetString()!);
                    if (row.GetProperty("details").GetArrayLength() == 2) Count("double_ron");
                    if (row.GetProperty("details").GetArrayLength() == 3) Count("triple_ron_win");
                    if (row.TryGetProperty("wareme", out var mark))
                    {
                        Count("wareme_x" + mark.GetProperty("multiplier").GetInt32());
                        Check(row.GetProperty("wareme_delta").Deserialize<int[]>()!.Sum() == 0, "Wareme balance");
                    }
                    scores = row.GetProperty("scores").Deserialize<int[]>()!;
                    pot = row.GetProperty("pot").GetInt32();
                    Check(scores.Length == 4 && scores.Sum() + 1000 * pot == 100000 &&
                          scores.Zip(before, (a, b) => a - b).SequenceEqual(row.GetProperty("delta").Deserialize<int[]>()!),
                          $"Round {rounds}: scores or delta");
                    break;
            }
        }

        var end = log.Rows[^1].Deserialize<MatchResult>()!;
        Check(end.status == "completed" && rounds > 0 && decisions > 0 && end.results.Length == 4, "Incomplete match");
        bool league = expected.m_league;
        int[] order = Enumerable.Range(0, 4).OrderByDescending(i => scores[i]).ThenBy(i => i).ToArray();
        int[] bonuses = league ? [50, 10, -10, -30] : [40, 10, -10, -20];
        for (int i = 0; i < 4; i++)
        {
            int seat = order[i];
            int ahead = league ? scores.Count(n => n > scores[seat]) : i;
            int tied = league ? scores.Count(n => n == scores[seat]) : 1;
            decimal average = bonuses.Skip(ahead).Take(tied).Average(n => (decimal)n);
            int sticks = tied == 3 ? (i == 0 ? 400 : 300) : 1000 / tied;
            int finalScore = scores[seat] + (ahead == 0 ? pot * sticks : 0);
            var row = end.results[i];
            Check(row.seat == seat && row.rank == ahead + 1 && row.score == finalScore &&
                Math.Abs(row.points - (finalScore - 30000) / 1000m - average - (end.bust?.awards[seat] ?? 0)) < 0.1m, $"Rank {i + 1}");
        }
        Check(end.results.Sum(r => r.score) == 100000 && end.results.Sum(r => r.points) == 0, "Final balance");
        if (end.bust != null) Count("bankruptcy");
        scores = end.results.OrderBy(r => r.seat).Select(r => r.score).ToArray();
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return new(seed, milliseconds, rounds, decisions, scores, events, BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""));
    }

    static async Task<(string Path, Result Data)> Play(string directory, int seed, string config, RuleOptions expected, bool single)
    {
        var start = new ProcessStartInfo(single ? Path.GetFullPath("Mahjong.exe") : Path.Combine(AppContext.BaseDirectory, "Mahjong.Host.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
            RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (single) ModuleLaunch.Add(start, "--host");
        foreach (string argument in new[] { config, seed.ToString(), "--replay-dir", directory })
            ModuleLaunch.Add(start, argument);
        var timer = Stopwatch.StartNew();
        using var host = Process.Start(start) ?? throw new IOException("Cannot launch host");
        var stdout = host.StandardOutput.ReadToEndAsync();
        var stderr = host.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
#if NETFRAMEWORK
            while (!host.HasExited) await Task.Delay(50, deadline.Token);
#else
            await host.WaitForExitAsync(deadline.Token);
#endif
            await Task.WhenAll(stdout, stderr).WaitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            if (!host.HasExited) TestProcess.Stop(host);
            throw new TimeoutException("Host exceeded 60 seconds");
        }
        timer.Stop();
        Check(host.ExitCode == 0, $"Host exit {host.ExitCode}: {await stderr} {await stdout}");
        string path = Directory.GetFiles(directory, $"*-{seed}.jsonl").Single();
        return (path, Verify(path, seed, timer.ElapsedMilliseconds, expected));
    }

    public static async Task<int> Run(string[] args, bool varyRules, bool single)
    {
        int count = 100, first = 1, workers = 1;
        if (args.Length > 3 || args.Length >= 1 && !int.TryParse(args[0], out count) ||
            args.Length >= 2 && !int.TryParse(args[1], out first) ||
            args.Length >= 3 && !int.TryParse(args[2], out workers) ||
            count <= 0 || first < 0 || (long)first + count - 1 > int.MaxValue || workers is < 1 or > 16)
        {
            Console.Error.WriteLine("Mahjong.Tests --stress|--stress-rules|--stress-single [count > 0] [firstSeed >= 0] [parallel 1..16]");
            return 2;
        }

        const string config = "Config/settings.json";
        var settings = Settings.Load(config);
        if (single) Check(settings.mode == "test" && settings.players.All(p => p.module == "Mahjong.exe" &&
            p.arguments is ["--basic-ai", "--config", "Config/basic.json"]), "Expected the single-file default seats");
        RuleOptions[] profiles = varyRules ? RuleMatrix.Create() : [settings.rules];
        if (count < profiles.Length)
        {
            Console.Error.WriteLine($"At least {profiles.Length} matches required.");
            return 2;
        }
        string root = Path.Combine("Replays", "Stress", $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        string ProfilePath(int index) => varyRules ? Path.Combine(root, $"rules-{index}.json") : config;
        if (varyRules)
            for (int i = 0; i < profiles.Length; i++)
                File.WriteAllText(ProfilePath(i), JsonSerializer.Serialize(settings with { rules = profiles[i] }));
        Console.WriteLine($"Stress: {count} matches from seed {first}, parallel {workers}. {root}");
        var clock = Stopwatch.StartNew();
        var totals = new Dictionary<string, long>();
        using var report = new StreamWriter(Path.Combine(root, "games.jsonl")) { AutoFlush = true };
        long rounds = 0, decisions = 0;
        int passed = 0, failed = 0;
        string? firstHash = null;
        bool repeated = false;
        async Task Test(int seed, bool repeat)
        {
            try
            {
                int index = (seed - first) % profiles.Length;
                var (path, data) = await Play(repeat ? Path.Combine(root, "repeat") : root, seed, ProfilePath(index), profiles[index], single);
                if (repeat)
                {
                    Check(data.Sha256 == firstHash, "Repeated seed produced a different replay");
                    repeated = true;
                    Console.WriteLine($"Repeat seed {seed}: SHA-256 matched");
                    return;
                }
                lock (report)
                {
                    report.WriteLine(JsonSerializer.Serialize(data));
                    if (seed == first) firstHash = data.Sha256;
                    else File.Delete(path); // Only a verified replay in this unique run directory.
                    rounds += data.Rounds;
                    decisions += data.Decisions;
                    foreach (var (key, n) in data.Events) totals[key] = totals.GetValueOrDefault(key) + n;
                    passed++;
                    if (passed % 10 == 0 || passed == count)
                        Console.WriteLine($"{passed}/{count} passed, {rounds} rounds, {clock.Elapsed.TotalSeconds:F1}s");
                }
            }
            catch (Exception ex)
            {
                lock (report)
                {
                    failed++;
                    Console.Error.WriteLine($"FAILED seed {seed}: {ex.Message}");
                    report.WriteLine(JsonSerializer.Serialize(new { Seed = seed, Repeat = repeat, Error = ex.ToString() }));
                }
            }
        }
        int cursor = -1;
        async Task Worker()
        {
            while (Volatile.Read(ref failed) == 0)
            {
                int index = Interlocked.Increment(ref cursor);
                if (index >= count) return;
                await Test(first + index, false);
            }
        }
        await Task.WhenAll(Enumerable.Range(0, Math.Min(workers, count)).Select(_ => Worker()));
        if (failed == 0) await Test(first, true);
        var summary = JsonSerializer.Serialize(new { first, count, single, profiles = profiles.Length, workers, passed, failed, repeated, rounds, decisions,
            seconds = Math.Round(clock.Elapsed.TotalSeconds, 2), totals }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(root, "summary.json"), summary);
        Console.WriteLine(summary);
        return failed == 0 && passed == count && repeated ? 0 : 1;
    }
}
