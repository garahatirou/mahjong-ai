#if !NETFRAMEWORK
using System.Text.Json;
using System.Text.Json.Nodes;
using Mahjong.AndroidApp;

static class DisplayTests
{
    public static void Run(string? fixturePath = null)
    {
        Scenario.Check(MatchDisplay.HumanName("  ") == "あなた" && MatchDisplay.HumanName(" テスト者 ") == "テスト者", "human name defaults");
        Scenario.Check(MatchDisplay.FuritenLabel(new(false, false, false)) == null, "no furiten");
        Scenario.Check(MatchDisplay.FuritenLabel(new(true, false, false)) == "捨牌フリテン", "discard furiten");
        Scenario.Check(MatchDisplay.FuritenLabel(new(false, true, false)) == "同巡フリテン", "temporary furiten");
        Scenario.Check(MatchDisplay.FuritenLabel(new(false, false, true)) == "立直後フリテン", "riichi furiten");
        Scenario.Check(MatchDisplay.FuritenLabel(new(true, true, true)) == "フリテン（捨牌・同巡・立直後）", "combined furiten");

        string[] names = ["試験者", "AI 1", "AI 2", "AI 3"];
        string Name(int seat) => names[seat];
        Scenario.Check(MatchDisplay.WaremeLabel(new(), Name) == "", "wareme disabled");
        Scenario.Check(MatchDisplay.WaremeLabel(new(true, 1, 4, dice: [3, 3], big: true), Name) ==
            "AI 1　大割れ目 ×4　出目 3・3", "big wareme and dice");
        Scenario.Check(MatchDisplay.WaremeLabel(new(true, 0, 2, "fixed"), Name) == "試験者　割れ目 ×2", "fixed wareme name");
        Scenario.Check(MatchDisplay.Payers([0, 2000, 1000, 0], Name) == "AI 1 2,000点　AI 2 1,000点", "actual payments and zero omitted");

        string folder = Path.Combine(Path.GetTempPath(), $"MahjongDisplay-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            const int seed = 123;
            var rules = RuleOptions.Default with { east_only = true, wareme = new(WaremeMode.Big, apply_honba: true, apply_noten: true) };
            string checkpointPath = Path.Combine(folder, "current-match.json");
            var checkpoint = MatchCheckpoint.Create(checkpointPath, seed, new string?[3], rules, names[1..],
                humanName: names[0]);
            checkpoint = MatchCheckpoint.Load(checkpointPath);
            Scenario.Check(checkpoint.HumanName == names[0], "human name persisted and restored");
            var old = JsonNode.Parse(File.ReadAllText(checkpointPath))!.AsObject();
            old.Remove("HumanName");
            File.WriteAllText(checkpointPath, old.ToJsonString());
            Scenario.Check(MatchCheckpoint.Load(checkpointPath).HumanName == "あなた", "legacy checkpoint name");

            using var config = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
            var strategy = config.RootElement.GetProperty("strategy").Clone();
            var settings = new Settings("test", 5000, Enumerable.Range(0, 4)
                .Select(i => new SeatConfig(i, i == 0 ? null : EmbeddedModule.BasicId, [], i == 0 ? checkpoint.HumanName : checkpoint.Names[i - 1])).ToArray())
                { rules = rules };
            var game = new LiveGame(settings) { PlayerModuleFactory = _ => new EmbeddedModule(strategy) };
            var result = game.Play(seed, folder, message => message is Request request ? Match.Substitute(request) : null);
            Scenario.Check(result.status == "completed" && result.results.Sum(s => s.score) == 100000, "display fixture match completion");
            var replay = ReplayLog.Load(game.ReplayPath!);
            var frames = ReplayTimeline.Build(replay);
            Scenario.Check(ReplayCatalog.PlayerNames(replay.Rows[0]).SequenceEqual(names), "saved human name in replay");
            Scenario.Check(frames.Any(f => f.Board?.State.wareme is { enabled: true, dice.Length: 2 }), "wareme state in replay");
            var results = frames.Where(f => f.Result is JsonElement data && data.GetProperty("type").GetString() == "round_end")
                .Select(f => f.Result!.Value).ToArray();
            int breakdowns = 0;
            foreach (var row in results)
            {
                Scenario.Check(row.GetProperty("wareme_delta").Deserialize<int[]>()!.Sum() == 0, "wareme extra balance");
                var parts = row.GetProperty("breakdown").Deserialize<PaymentDetail[]>()!;
                foreach (var win in row.GetProperty("details").EnumerateArray())
                {
                    int winner = win.GetProperty("winner").GetInt32();
                    var part = parts.Single(p => p.winner == winner);
                    int[] paid = win.GetProperty("payments").Deserialize<int[]>()!;
                    Scenario.Check(Enumerable.Range(0, 4).All(i => paid[i] == part.normal[i] * part.factors[i] + part.honba[i]),
                        "display payment breakdown matches actual payments");
                    Scenario.Check(MatchDisplay.Payers(paid, Name).Length > 0, "actual payment display");
                    breakdowns++;
                }
            }
            Scenario.Check(breakdowns > 0, "winning payment fixture");
            ReplayTests.CheckMatch(game.ReplayPath!, false);
            if (fixturePath != null) File.Copy(game.ReplayPath!, fixturePath, overwrite: true);
            Console.WriteLine($"Android display: furiten, wareme, named human and legacy checkpoint, {breakdowns} winning breakdowns and replay passed");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
#endif
