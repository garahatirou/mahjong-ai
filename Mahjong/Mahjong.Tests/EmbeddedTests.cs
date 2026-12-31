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
