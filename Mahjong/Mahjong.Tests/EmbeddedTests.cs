using System.Text.Json;
using Mahjong.AndroidApp;

static class EmbeddedTests
{
    public static void Run()
    {
        var rules = Settings.Load("Config/human.json");
        using var json = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
        var strategy = json.RootElement.GetProperty("strategy").Clone();
        string folder = Path.Combine(Path.GetTempPath(), $"MahjongEmbedded-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            const int seed = 123;
            MatchResult Play(LiveGame game)
            {
                var result = game.Play(seed, folder, message => message is Request request ? Match.Substitute(request) : null);
                Scenario.Check(result.status == "completed", "embedded match completion");
                ReplayTests.CheckMatch(game.ReplayPath!, false);
                return result;
            }
            var process = new LiveGame(rules);
            var expected = Play(process);
            var localSettings = rules with
            {
                players = rules.players.Select(p => p.seat == 0 ? p : p with { module = "embedded:BasicAI", arguments = [] }).ToArray()
            };
            var embedded = new LiveGame(localSettings) { PlayerModuleFactory = _ => new EmbeddedModule(strategy) };
            var actual = Play(embedded);
            Scenario.Check(expected.results.SequenceEqual(actual.results), "embedded AI result parity");
            IEnumerable<string> Decisions(LiveGame g) => File.ReadLines(g.ReplayPath!)
                .Where(line => line.Contains("\"type\":\"decision\""));
            Scenario.Check(Decisions(process).SequenceEqual(Decisions(embedded)), "embedded AI decision parity");
            Console.WriteLine("Embedded AI: process/embedded decision and result parity passed");
#if !NETFRAMEWORK
            CheckResume(localSettings, strategy, folder, actual, Decisions(embedded).ToArray());
#endif
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

#if !NETFRAMEWORK
    public static void CheckStrong()
    {
        using var config = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
        var strategy = config.RootElement.GetProperty("strategy").Clone();
        var rules = RuleOptions.Default with { east_only = true };
        var progress = new ProgressOptions(Observe: true, Speed: "fast", FaultMode: "match");
        // AI management order is seats 1, 2, 3, then 0.
        string?[] modules = [EmbeddedModule.StrongId, null, EmbeddedModule.StrongId, null];
        var desktop = Settings.Load("Config/settings.json") with { rules = rules };
        desktop = desktop with { players = desktop.players.Select(p =>
            modules[(p.seat + 3) % 4] == EmbeddedModule.StrongId
                ? p with { module = "Mahjong.StrongAI/bin/{configuration}/net10.0/Mahjong.StrongAI.exe", arguments = [] }
                : p).ToArray() };
        string folder = Path.Combine(Path.GetTempPath(), $"MahjongStrong-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            const int seed = 123;
            string path = Path.Combine(folder, "current-match.json");
            var saved = MatchCheckpoint.Create(path, seed, modules, rules, progress: progress);
            foreach (int seat in new[] { 1, 3 })
            {
                var player = new SeatConfig(seat, EmbeddedModule.StrongId, []);
                var test = ModuleTest.Run(player, rules, 5000, factory: () => EmbeddedModule.Create(player.module, strategy));
                Scenario.Check(test.Code == "ok", "StrongAI connection test");
            }
            var process = new LiveGame(desktop);
            var expected = process.Play(seed, folder, null);
            Scenario.Check(expected.status == "completed", "StrongAI process match completed");
            string[] Decisions(LiveGame game) => File.ReadLines(game.ReplayPath!)
                .Where(line => line.Contains("\"type\":\"decision\"")).ToArray();
            var expectedDecisions = Decisions(process);

            (MatchResult? Result, LiveGame Game) Run(MatchCheckpoint checkpoint, bool interrupt)
            {
                using var cancel = new CancellationTokenSource();
                var token = cancel.Token;
                var settings = desktop with
                {
                    mode = checkpoint.Progress.FaultMode,
                    players = desktop.players.Select(p => p with
                    {
                        module = checkpoint.Modules[(p.seat + 3) % 4] ?? EmbeddedModule.BasicId, arguments = []
                    }).ToArray()
                };
                var game = new LiveGame(settings)
                {
                    PlayerModuleFactory = p => new SessionModule(EmbeddedModule.Create(p.module, strategy), checkpoint,
                        t => t.ThrowIfCancellationRequested(), token, continueOnFault: true)
                };
                int snapshots = 0;
                var viewer = new TableViewer(0, (_, _, _) =>
                {
                    if (interrupt && ++snapshots == 80) { cancel.Cancel(); token.ThrowIfCancellationRequested(); }
                }, (result, _) => { if (!checkpoint.ReplayRoundAdvance(result)) checkpoint.RecordRoundAdvance(result); });
                try { return (game.Play(seed, folder, null, viewer), game); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return (null, game); }
            }

            Scenario.Check(!EmbeddedModule.IsPython(EmbeddedModule.StrongId) && !EmbeddedModule.IsPython(null)
                && EmbeddedModule.IsPython("sample.py"), "embedded and external module routing");
            Scenario.Check(Run(saved, true).Result == null, "mixed match interrupted");
            saved = MatchCheckpoint.Load(path);
            Scenario.Check(saved.Modules.SequenceEqual(modules), "StrongAI seat settings persisted");
            var actual = Run(saved, false);
            Scenario.Check(actual.Result != null && actual.Result.results.SequenceEqual(expected.results), "StrongAI restored results match Windows");
            Scenario.Check(Decisions(actual.Game).SequenceEqual(expectedDecisions), "StrongAI restored decisions match Windows");
            Scenario.Check(actual.Result!.results.Sum(r => r.score) == 100000, "StrongAI score conservation");
            ReplayTests.CheckMatch(actual.Game.ReplayPath!, false);
            Console.WriteLine("Android StrongAI: connection, two independent StrongAI seats, mixed match, restart, Windows decisions/result parity and replay passed");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
    public static void CheckSeries(string? fixturePath = null)
    {
        using var config = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
        var strategy = config.RootElement.GetProperty("strategy").Clone();
        var progress = new ProgressOptions(Observe: true, Speed: "fast", RoundDelay: 1, FinalDelay: 1, Length: 2);
        var rules = RuleOptions.Default with { east_only = true };
        string folder = Path.Combine(Path.GetTempPath(), $"MahjongSeries-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "current-match.json");
            string[] names = ["観戦AI1", "観戦AI2", "観戦AI3", "観戦AI4"];
            var checkpoint = MatchCheckpoint.Create(path, 123, new string?[4], rules, names, progress);
            var settings = new Settings("test", 5000, Enumerable.Range(0, 4).Select(i => new SeatConfig(i, "embedded:BasicAI", [], names[(i + 3) % 4])).ToArray())
            { rules = rules, play_speed = progress.Speed, series_length = progress.Length, round_result_seconds = progress.RoundDelay, final_result_seconds = progress.FinalDelay };
            Scenario.Check(settings.players.All(p => p.module != null) && settings.players[0].name == names[3], "four AI seat mapping");
            var baselineGame = new LiveGame(settings) { PlayerModuleFactory = _ => new EmbeddedModule(strategy) };
            var baseline = baselineGame.Play(123, folder, null);
            string[] baselineDecisions = File.ReadLines(baselineGame.ReplayPath!).Where(line => line.Contains("\"type\":\"decision\"")).ToArray();

            (MatchResult? Match, RoundSummary[] Rounds, LiveGame Game) Run(MatchCheckpoint saved, bool interrupt)
            {
                using var cancel = new CancellationTokenSource();
                var token = cancel.Token;
                var rounds = new List<RoundSummary>();
                var game = new LiveGame(settings) { PlayerModuleFactory = _ => new SessionModule(new EmbeddedModule(strategy), saved, t => t.ThrowIfCancellationRequested(), token),
                    RoundFinished = (_, round) => rounds.Add(round.Summary()) };
                int snapshots = 0;
                var viewer = new TableViewer(0, (state, _, hands) =>
                {
                    Scenario.Check(hands is { Length: 4 } && state.players.Length == 4, "observer receives all four hands");
                    if (interrupt && ++snapshots == 12) { cancel.Cancel(); token.ThrowIfCancellationRequested(); }
                }, (result, _) => { if (!saved.ReplayRoundAdvance(result)) saved.RecordRoundAdvance(result); });
                try { return (game.Play(saved.Seed, folder, null, viewer), rounds.ToArray(), game); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return (null, rounds.ToArray(), game); }
            }

            Scenario.Check(Run(checkpoint, true).Match == null, "observer interrupted");
            checkpoint = MatchCheckpoint.Load(path);
            Scenario.Check(checkpoint.IsReplaying && checkpoint.Names.SequenceEqual(names) && checkpoint.Progress == progress, "observer snapshot persisted");
            var first = Run(checkpoint, false);
            Scenario.Check(first.Match != null && first.Match.results.SequenceEqual(baseline.results), "observer restart final scores");
            Scenario.Check(File.ReadLines(first.Game.ReplayPath!).Where(line => line.Contains("\"type\":\"decision\"")).SequenceEqual(baselineDecisions), "observer restart decisions");
            checkpoint.FinishMatch(first.Match!, first.Rounds);
            checkpoint = MatchCheckpoint.Load(path);
            Scenario.Check(checkpoint.Finished.Count == 1 && checkpoint.AwaitingAdvance && !checkpoint.IsReplaying, "first result waiting after restart");
            if (fixturePath != null) File.Copy(path, fixturePath, overwrite: true);
            var series = new Mahjong.Gui.Series(progress.Length);
            foreach (var completed in checkpoint.Finished) series.Complete(completed.Result, completed.Rounds);
            checkpoint.UpdateProgress(progress with { Speed = "medium" });
            checkpoint.BeginNext(124);
            checkpoint = MatchCheckpoint.Load(path);
            Scenario.Check(checkpoint.Seed == 124 && checkpoint.Progress.Speed == "medium" && checkpoint.Finished.Count == 1 && !checkpoint.AwaitingAdvance, "next match transition");
            var second = Run(checkpoint, false);
            checkpoint.FinishMatch(second.Match!, second.Rounds);
            series.Complete(second.Match!, second.Rounds);
            checkpoint = MatchCheckpoint.Load(path);
            Scenario.Check(series.Finished && checkpoint.Finished.Count == 2 && checkpoint.AwaitingAdvance && series.Seats.All(s => s.Placements.Sum() == 2), "two-match series totals and final stop");
            Scenario.Check(series.Seats.Sum(s => s.Wins) == checkpoint.Finished.SelectMany(m => m.Rounds).Sum(r => r.Wins.Length), "aggregate wins");
            Scenario.Check(series.Seats.Sum(s => s.Points) == 0, "aggregate points");
            foreach (var match in checkpoint.Finished) Scenario.Check(match.Result.results.Sum(r => r.score) == 100000, "all points conserved");
            ReplayTests.CheckMatch(first.Game.ReplayPath!, false);
            ReplayTests.CheckMatch(second.Game.ReplayPath!, false);
            Scenario.Check(progress.EventDelay("discard") == 0 && (progress with { Speed = "standard" }).EventDelay("discard") == 1000 &&
                (progress with { Speed = "medium" }).EventDelay("pon") == 750 && ProgressOptions.NextDelay(10) == 0, "Windows speed and result delay options");
            checkpoint.Complete();
            Scenario.Check(!File.Exists(path), "confirmed series final result removed checkpoint");
            Console.WriteLine("Android series: four AI observation, saved decisions, interrupted/resumed match, two-match totals, result persistence, speed options and replay passed");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    public static void CheckFaults()
    {
        using var config = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
        var strategy = config.RootElement.GetProperty("strategy").Clone();
        string folder = Path.Combine(Path.GetTempPath(), $"MahjongFaults-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "current-match.json");
            var progress = new ProgressOptions(Observe: true, Speed: "fast", FaultMode: "match");
            var rules = RuleOptions.Default with { east_only = true };
            var settings = new Settings("match", 5000, Enumerable.Range(0, 4)
                .Select(i => new SeatConfig(i, "embedded:BasicAI", [])).ToArray()) { rules = rules };
            (MatchResult? Result, string Replay) Run(MatchCheckpoint saved, bool faults, bool interrupt)
            {
                using var cancel = new CancellationTokenSource();
                var game = new LiveGame(settings)
                {
                    PlayerModuleFactory = p => new SessionModule(
                        new FaultProbe(new EmbeddedModule(strategy), faults ? p.seat : 0),
                        saved, t => t.ThrowIfCancellationRequested(), cancel.Token, continueOnFault: true)
                };
                int snapshots = 0;
                var viewer = new TableViewer(0, (_, _, _) =>
                {
                    if (interrupt && ++snapshots == 40) { cancel.Cancel(); cancel.Token.ThrowIfCancellationRequested(); }
                }, (result, _) => { if (!saved.ReplayRoundAdvance(result)) saved.RecordRoundAdvance(result); });
                try { return (game.Play(saved.Seed, folder, null, viewer), game.ReplayPath!); }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return (null, game.ReplayPath!); }
            }
            const int seed = 123;
            var baseline = Run(MatchCheckpoint.Create(path, seed, rules: rules, progress: progress), true, false);
            Scenario.Check(baseline.Result?.status == "completed", "fault match completed");
            Scenario.Check(Run(MatchCheckpoint.Create(path, seed, rules: rules, progress: progress), true, true).Result == null, "fault match interrupted");
            var saved = MatchCheckpoint.Load(path);
            var resumed = Run(saved, false, false);
            Scenario.Check(resumed.Result != null && resumed.Result.results.SequenceEqual(baseline.Result!.results), "fault replay result parity");
            string[] Events(string replay) => File.ReadLines(replay).Where(line =>
                line.Contains("\"type\":\"fault\"") || line.Contains("\"event_type\":\"penalty\"") || line.Contains("\"type\":\"decision\"")).ToArray();
            var events = Events(resumed.Replay);
            Scenario.Check(events.SequenceEqual(Events(baseline.Replay)), "fault replay decisions and penalties match");
            for (int seat = 1; seat < 4; seat++)
            {
                int s = seat;
                var rows = events.Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
                Scenario.Check(rows.Count(row => row.GetProperty("type").GetString() == "fault" && row.GetProperty("seat").GetInt32() == s) == 1, "one fault per seat");
            }
            Scenario.Check(events.Count(line => line.Contains("\"event_type\":\"penalty\"")) == 3, "one penalty per failed seat");
            Scenario.Check(events.Any(line => line.Contains("\"substitute\":true")), "substitute used");
            Scenario.Check(resumed.Result!.results.Sum(r => r.score) == 100000, "penalty points conserved");
            ReplayTests.CheckMatch(resumed.Replay, false);

            var testGame = new LiveGame(settings with { mode = "test" })
            { PlayerModuleFactory = p => new SessionModule(new FaultProbe(new EmbeddedModule(strategy), p.seat), null, _ => { }, default) };
            bool aborted = false;
            try { testGame.Play(seed, folder, null); }
            catch (IOException) { aborted = true; }
            Scenario.Check(aborted, "test mode stops on startup failure");
            Console.WriteLine("Android faults: startup, notification, request, penalty, substitute, restart, replay and test abort passed");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    sealed class FaultProbe(IPlayerModule inner, int behavior) : IPlayerModule
    {
        public void Start(SeatConfig config, bool captureErrors = false)
        {
            if (behavior == 1) throw new ModuleFailure("startup", "test startup");
            inner.Start(config, captureErrors);
        }

        public Choice? Exchange(object message, CancellationToken cancellation = default)
        {
            if (behavior == 2 && message is not Request) throw new ModuleFailure("python", "test notification");
            if (behavior == 3 && message is Request) throw new ModuleFailure("timeout", "test request");
            return inner.Exchange(message, cancellation);
        }

        public void Finish(object end) => inner.Finish(end);
        public void Dispose() => inner.Dispose();
    }
    public static void CheckAiManagement()
    {
        using var config = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
        var strategy = config.RootElement.GetProperty("strategy").Clone();
        var rules = RuleOptions.Default with { east_only = true, red_fives = false };
        var players = Enumerable.Range(1, 3).Select(i => new SeatConfig(i, "embedded:BasicAI", [], $"試験AI {i}")).ToArray();
        foreach (var player in players)
        {
            var result = ModuleTest.Run(player, rules, 5000, factory: () => new EmbeddedModule(strategy));
            Scenario.Check(result.Code == "ok", $"embedded connection seat {player.seat}: {result.Message}");
        }
        var probe = new ProbeModule(players[1].seat);
        Scenario.Check(ModuleTest.Run(players[1], rules, 5000, factory: () => probe).Code == "ok" && probe.Requests == 2 && probe.Finished && probe.Disposed,
            "connection test sends two seat-filtered action requests and completes lifecycle");
        Scenario.Check(ModuleTest.Run(players[1], rules, 5000, factory: () => new ProbeModule(players[1].seat, invalid: true)).Code == "illegal_action", "invalid embedded action rejected");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Scenario.Check(ModuleTest.Run(players[1], rules, 5000, cancel.Token, () => new ProbeModule(players[1].seat)).Code == "cancelled", "embedded connection cancellation");
        string folder = Path.Combine(Path.GetTempPath(), $"MahjongAiManagement-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "current-match.json");
            string[] names = players.Select(p => p.name!).ToArray();
            MatchCheckpoint.Create(path, 123, [null, "bot.py", null], rules, names);
            var saved = MatchCheckpoint.Load(path);
            Scenario.Check(saved.Names.SequenceEqual(names) && saved.Modules[1] == "bot.py" && saved.Rules == rules, "name snapshot with selected module and rules");
            MatchCheckpoint.Create(path, 123);
            Scenario.Check(MatchCheckpoint.Load(path).Names.SequenceEqual(new[] { "AI 1", "AI 2", "AI 3" }), "legacy name defaults");
        }
        finally { Directory.Delete(folder, recursive: true); }
        Console.WriteLine("Android AI management: all seats, protocol lifecycle, invalid action, cancellation and saved names passed");
    }

    sealed class ProbeModule(int seat, bool invalid = false) : IPlayerModule
    {
        public int Requests { get; private set; }
        public bool Finished { get; private set; }
        public bool Disposed { get; private set; }
        public void Start(SeatConfig config, bool captureErrors = false) => Scenario.Check(config.seat == seat, "test seat startup");
        public Choice? Exchange(object message, CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            if (message is not Request request) return null;
            Scenario.Check(request.state.self.seat == seat, "seat-filtered test request");
            Requests++;
            return invalid ? new Choice(int.MaxValue, "discard") : Match.Substitute(request);
        }
        public void Finish(object end) => Finished = JsonSerializer.SerializeToElement(end).GetProperty("status").GetString() == "aborted";
        public void Dispose() => Disposed = true;
    }

    public static void RunAndroidSettings(string? fixturePath = null)
    {
        var rules = RuleOptions.Default with { east_only = true, red_fives = false, ippatsu = false };
        using var config = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
        var strategy = config.RootElement.GetProperty("strategy").Clone();
        string folder = Path.Combine(Path.GetTempPath(), $"MahjongAndroidRules-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            const int seed = 123;
            string path = Path.Combine(folder, "current-match.json");
            MatchCheckpoint.Create(path, seed, [null, "player.py", null], rules);
            var checkpoint = MatchCheckpoint.Load(path);
            Scenario.Check(checkpoint.Rules == rules && checkpoint.Modules[1] == "player.py", "Android settings persist with match");
            // Existing v1 saves and old replay serialization retain their original default rules.
            MatchCheckpoint.Create(path, seed);
            Scenario.Check(MatchCheckpoint.Load(path).Rules == RuleOptions.Default &&
                !JsonSerializer.SerializeToElement(RuleOptions.Default).TryGetProperty("east_only", out _), "legacy match compatibility");
            var settings = new Settings("test", 5000, [new(0, null, []), .. Enumerable.Range(1, 3).Select(i => new SeatConfig(i, "embedded:BasicAI", []))]) { rules = rules };
            var summaries = new List<RoundSummary>();
            var ends = new List<(JsonElement Data, string[] Dora)>();
            var game = new LiveGame(settings) { PlayerModuleFactory = _ => new EmbeddedModule(strategy), RoundFinished = (_, r) => summaries.Add(r.Summary()) };
            MatchCheckpoint? fixture = fixturePath == null ? null : MatchCheckpoint.Create(path, seed, rules: rules);
            int roundNumber = 0;
            var viewer = new TableViewer(0, (state, _, _) =>
            {
                Scenario.Check(!state.self.hand.Any(t => t.code.StartsWith('0')) && state.self.drawn_tile?.code.StartsWith('0') != true, "red fives disabled");
                roundNumber = JsonSerializer.SerializeToElement(state.round).GetProperty("number").GetInt32();
            }, (data, dora) =>
            {
                var result = JsonSerializer.SerializeToElement(data);
                ends.Add((result, dora));
                if (roundNumber != 4 || result.GetProperty("dealer_repeats").GetBoolean()) fixture?.RecordRoundAdvance(data);
            });
            var match = game.Play(seed, folder, message =>
            {
                if (message is not Request request) return null;
                var choice = Match.Substitute(request);
                fixture?.RecordChoice(request, choice);
                return choice;
            }, viewer);
            Scenario.Check(match.status == "completed" && summaries.Max(s => s.Index) == 3 && summaries.All(s => s.Index <= 3), "East-only match ends after East 4");
            Scenario.Check(summaries.Count == ends.Count && summaries.Any(s => s.Wins.Length > 0), "round result and best hand data");
            for (int i = 0; i < summaries.Count; i++)
            {
                var summary = summaries[i];
                foreach (var hand in summary.Wins)
                {
                    var win = ends[i].Data.GetProperty("details").EnumerateArray().Single(w => w.GetProperty("winner").GetInt32() == hand.Seat);
                    Scenario.Check(summary.DoraIndicators!.SequenceEqual(ends[i].Dora) &&
                        hand.UraIndicators!.SequenceEqual(win.GetProperty("ura_indicators").Deserialize<string[]>()!) &&
                        hand.Last == win.GetProperty("last").GetString(), "winning result indicators and hand");
                }
            }
            Scenario.Check(match.results.Sum(s => s.score) == 100000, "score conservation");
            ReplayTests.CheckMatch(game.ReplayPath!, false);
            if (fixturePath != null) File.Copy(path, fixturePath, overwrite: true);
            Console.WriteLine("Android rules: East-only progression, saved settings, winning hand indicators, score conservation and replay passed");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    static void CheckResume(Settings settings, JsonElement strategy, string folder, MatchResult expected, string[] expectedDecisions)
    {
        string path = Path.Combine(folder, "current-match.json");
        const int seed = 123;
        MatchCheckpoint checkpoint = MatchCheckpoint.Create(path, seed);
        string? pendingRound = null;

        (LiveGame Game, MatchResult? Result) Continue(int stop)
        {
            var game = new LiveGame(settings) { PlayerModuleFactory = _ => new EmbeddedModule(strategy) };
            int freshChoices = 0;
            var viewer = new TableViewer(0, (_, _, _) => { }, (result, _) =>
            {
                if (checkpoint.ReplayRoundAdvance(result)) return;
                string current = JsonSerializer.Serialize(result);
                if (stop == 2)
                {
                    pendingRound = current;
                    throw new OperationCanceledException();
                }
                if (stop == 3) Scenario.Check(current == pendingRound, "unacknowledged result restored");
                checkpoint.RecordRoundAdvance(result);
                if (stop == 3) throw new OperationCanceledException();
            });
            try
            {
                var result = game.Play(checkpoint.Seed, folder, message =>
                {
                    if (message is not Request request) return null;
                    if (checkpoint.ReplayChoice(request) is Choice recorded) return recorded;
                    var choice = Match.Substitute(request);
                    checkpoint.RecordChoice(request, choice);
                    if (stop == 1 && ++freshChoices == 5) throw new OperationCanceledException();
                    return choice;
                }, viewer);
                return (game, result);
            }
            catch (OperationCanceledException) { return (game, null); }
        }

        for (int stop = 1; stop <= 3; stop++)
        {
            Scenario.Check(Continue(stop).Result == null, "checkpoint partial match interrupted");
            checkpoint = MatchCheckpoint.Load(path);
        }
        var (restored, result) = Continue(0);
        Scenario.Check(result != null && result.results.SequenceEqual(expected.results), "restored final results");
        Scenario.Check(!checkpoint.IsReplaying, "all saved decisions consumed");
        var decisions = File.ReadLines(restored.ReplayPath!).Where(line => line.Contains("\"type\":\"decision\""));
        Scenario.Check(decisions.SequenceEqual(expectedDecisions), "restored decisions");
        ReplayTests.CheckMatch(restored.ReplayPath!, false);
        checkpoint.Complete();
        Scenario.Check(!File.Exists(path), "completed match removed checkpoint");
        Console.WriteLine("Checkpoint: interrupted decisions, pending round result and resumed final match all passed");
    }
#endif
}
