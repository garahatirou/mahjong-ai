using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Mahjong.Gui;

static class GuiStress
{
    record Sample(int Match, int Rounds, double Seconds, long PrivateBytes, long WorkingSet,
        long ManagedBytes, int Handles, int Threads);

    static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidDataException(label);
    }

    public static void Run(int count, int firstSeed, bool manual)
    {
        Check(count > 0 && firstSeed >= 0, "Expected positive match count and nonnegative seed");
        var root = Directory.CreateDirectory(Path.Combine("Replays", "Stress",
            $"gui-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}")).FullName;
        string config = Path.Combine(root, "settings.json");
        var settings = Settings.Load("Config/settings.json") with
        {
            series_length = count, mode = "test", play_speed = "fast",
            round_result_seconds = manual ? 0 : 1, final_result_seconds = manual ? 0 : 1, replay_directory = root
        };
        Check(settings.players.All(p => !string.IsNullOrWhiteSpace(p.module)), "Four AI seats required");
        File.WriteAllText(config, JsonSerializer.Serialize(settings));
        Console.WriteLine(root);
        bool organizer = File.Exists("Config/organizer.flag");
        bool official = organizer && Settings.Load("Config/settings.json").mode == "match";
        if (organizer)
        {
            var setup = new SeatSetup(config, config, true);
            setup.official.IsChecked = official;
            Check(setup.Save(), "Organizer settings");
            Check(Settings.Load(config).mode == (official ? "match" : "test"), "Organizer mode");
        }
        var window = new GameWindow(config, firstSeed, () => true, organizer)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000,
            ShowInTaskbar = false, ShowActivated = false
        };
        var table = (TableSurface)((Viewbox)window.Content).Child;
        var series = table.Series;
        using var process = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        var samples = new List<Sample>();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(40) };
        JsonElement? previousResult = null;
        bool stopped = false;
        int rounds = 0, restarts = 0;
        double progress = 0, lastScreen = 0;
        Exception? failure = null;
        var restart = table.Restart;
        table.Restart = () => { restarts++; restart(); };
        bool Has(string key) => table.ControlsOnScreen.Any(hit => hit.Key == key);
        void Inspect()
        {
            double now = clock.Elapsed.TotalSeconds;
            Check(now - progress < 90, "No screen progression for 90 seconds");
            // A fast intervening hand can finish between two polls. Track each rendered
            // result by its backing JSON document, even when both screens have Next.
            if (Has("next") && table.RoundResult is { } current && !current.Equals(previousResult))
            {
                previousResult = current;
                Check(Has("auto") && table.RoundResultSeconds == settings.round_result_seconds, "Round auto control");
                rounds++;
                progress = now;
                if (manual)
                {
                    table.ControlsOnScreen.Single(hit => hit.Key == "next").Invoke();
                    return;
                }
            }
            if (!Has("close")) return;
            int n = series.Completed;
            Check(n == restarts + 1, "Unexpected error screen or restart count");
            Check(Has("restart") == (n < count) && Has("auto") == (n < count), "Final controls");
            if (samples.Count < n)
            {
                Check(n == samples.Count + 1 && series.Seats.All(s => s.Placements.Sum() == n)
                    && series.Seats.Sum(s => s.Points) == 0, "Series balance");
                // Use the manual run to observe unforced GC; compare post-collection sizes in auto mode.
                long managed = GC.GetTotalMemory(!manual);
                process.Refresh();
                var sample = new Sample(n, rounds, Math.Round(now, 2), process.PrivateMemorySize64,
                    process.WorkingSet64, managed, process.HandleCount, process.Threads.Count);
                samples.Add(sample);
                File.AppendAllText(Path.Combine(root, "samples.jsonl"), JsonSerializer.Serialize(sample) + Environment.NewLine);
                Console.WriteLine($"{n}/{count}  {rounds} rounds  {now:F1}s  {managed / 1048576.0:F1} MiB managed  {sample.Handles} handles");
                progress = lastScreen = now;
                if (manual && !series.Finished)
                    table.ControlsOnScreen.Single(hit => hit.Key == "restart").Invoke();
            }
            if (series.Finished && now - lastScreen >= 2.5)
            {
                stopped = true;
                timer.Stop();
                table.ControlsOnScreen.Single(hit => hit.Key == "close").Invoke();
            }
        }
        timer.Tick += (_, _) =>
        {
            try { Inspect(); }
            catch (Exception ex) { failure = ex; timer.Stop(); window.Close(); }
        };
        timer.Start();
        try { window.ShowDialog(); }
        finally { timer.Stop(); }
        if (failure != null) throw failure;
        Check(stopped && window.ReturnToSetup && samples.Count == count && series.Finished &&
            restarts == count - 1, "Did not stop at requested final screen");
        var logs = organizer ? Directory.GetDirectories(Path.Combine(root, official ? "本番" : "リハーサル")).Single() : root;
        if (organizer) Check(Directory.GetFiles(logs, "*.csv").Length == count, "Missing standings");
        var files = Directory.GetFiles(logs, "*-*.jsonl").Order(StringComparer.Ordinal).ToArray();
        Check(files.Length == count, "Missing or extra game logs");
        int decisions = 0, loggedRounds = 0;
        int[] wins = new int[4], calls = new int[4], losses = new int[4];
        int[][] ranks = Enumerable.Range(0, 4).Select(_ => new int[4]).ToArray();
        decimal[] points = new decimal[4];
        for (int i = 0; i < files.Length; i++)
        {
            var log = ReplayLog.Load(files[i]);
            Check(log.Current && (i != 0 || log.Seed == firstSeed), "Version or initial seed");
            int discarder = -1;
            foreach (var row in log.Rows)
            {
                switch (row.GetProperty("type").GetString())
                {
                    case "fault": throw new InvalidDataException("Module fault");
                    case "decision":
                        Check(!row.GetProperty("substitute").GetBoolean(), "Substitute");
                        decisions++;
                        break;
                    case "event":
                        // A claim can lose to a higher-priority claim. Count only committed melds.
                        var payload = row.GetProperty("payload");
                        if (row.GetProperty("event_type").GetString() == "meld" &&
                            payload.GetProperty("meld").GetProperty("action").GetString() is "chi" or "pon" or "daiminkan")
                            calls[payload.GetProperty("seat").GetInt32()]++;
                        if (row.GetProperty("event_type").GetString() is "discard" or "kan_declared")
                            discarder = row.GetProperty("payload").GetProperty("seat").GetInt32();
                        break;
                    case "round_end":
                        if (row.GetProperty("reason").GetString() == "ron") losses[discarder]++;
                        discarder = -1;
                        loggedRounds++;
                        Check(row.GetProperty("scores").Deserialize<int[]>()!.Sum() + row.GetProperty("pot").GetInt32() * 1000 == 100000,
                            "Score conservation");
                        foreach (var win in row.GetProperty("details").EnumerateArray())
                            wins[win.GetProperty("winner").GetInt32()]++;
                        break;
                }
            }
            Check(loggedRounds == samples[i].Rounds, $"Round result screens in match {i + 1}");
            var end = log.Rows[^1].Deserialize<MatchResult>()!;
            Check(end.status == "completed", "Incomplete match");
            foreach (var row in end.results)
            {
                points[row.seat] += row.points;
                ranks[row.seat][row.rank - 1]++;
            }
        }
        for (int s = 0; s < 4; s++)
        {
            var seat = series.Seats[s];
            Check(seat.Points == points[s] && seat.Placements.SequenceEqual(ranks[s]) &&
                seat.Wins == wins[s] && seat.Calls == calls[s] && seat.DealIns == losses[s],
                $"Seat {s} GUI/replay points {seat.Points}/{points[s]}, ranks {string.Join(",", seat.Placements)}/{string.Join(",", ranks[s])}, " +
                $"wins {seat.Wins}/{wins[s]}, calls {seat.Calls}/{calls[s]}, losses {seat.DealIns}/{losses[s]}");
        }
        var summary = JsonSerializer.Serialize(new { count, firstSeed, manual, rounds, decisions, restarts, stopped,
            points, ranks, wins, calls, losses, samples }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(root, "summary.json"), summary);
        Console.WriteLine($"GUI stress passed: {count} games, {rounds} rounds, {decisions} decisions");
    }
}
