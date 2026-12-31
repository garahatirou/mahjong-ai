#if !NETFRAMEWORK
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mahjong.AndroidApp;
using Mahjong.Gui;

static class ArchiveTests
{
    public static async Task Run(string? fixturePath = null)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"MahjongArchive-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var local = Path.Combine(folder, "Replays");
            var imported = Path.Combine(folder, "ImportedReplays");
            var rules = RuleOptions.Default with { east_only = true };
            using var config = JsonDocument.Parse(File.ReadAllText("Config/basic.json"));
            var strategy = config.RootElement.GetProperty("strategy").Clone();
            var settings = new Settings("match", 5000, Enumerable.Range(0, 4)
                .Select(i => new SeatConfig(i, EmbeddedModule.BasicId, [], $"AI {i}")).ToArray()) { rules = rules };
            var game = new LiveGame(settings) { PlayerModuleFactory = _ => new EmbeddedModule(strategy) };
            var result = game.Play(123, local, null);
            string replay = game.ReplayPath!;
            Scenario.Check(result.status == "completed", "archive fixture completed");
            await using (var input = File.OpenRead(replay))
                Scenario.Check(!await ReplayArchive.ImportAsync(input, Path.GetFileName(replay), local, imported), "local duplicate not imported");

            string[] lines = File.ReadAllLines(replay);
            var header = JsonNode.Parse(lines[0])!;
            header["settings"]!["players"]![0]!["name"] = "=2,\"AI\"";
            lines[0] = header.ToJsonString();
            string external = Path.Combine(folder, "20260101-123000-1234567-123.jsonl");
            File.WriteAllLines(external, lines, new UTF8Encoding(false));
            await using (var input = File.OpenRead(external))
                Scenario.Check(await ReplayArchive.ImportAsync(input, Path.GetFileName(external), local, imported), "external replay imported");
            await using (var input = File.OpenRead(external))
                Scenario.Check(!await ReplayArchive.ImportAsync(input, Path.GetFileName(external), local, imported), "second import deduplicated");
            var currentHidden = ReplayArchive.List(local, imported, hiddenSeed: 123);
            Scenario.Check(currentHidden.Entries.Length == 1 && currentHidden.Entries[0].Names[0] == "=2,\"AI\"" &&
                File.ReadAllBytes(currentHidden.Entries[0].Path).SequenceEqual(File.ReadAllBytes(external)), "import bytes, same seed and names preserved");
            var catalog = ReplayArchive.List(local, imported);
            Scenario.Check(catalog.Entries.Length == 2, "merged history");
            string invalid = Path.Combine(folder, "invalid.jsonl");
            File.WriteAllLines(invalid, lines.Take(lines.Length - 1), new UTF8Encoding(false));
            bool rejected = false;
            try
            {
                await using var input = File.OpenRead(invalid);
                await ReplayArchive.ImportAsync(input, "invalid.jsonl", local, imported);
            }
            catch (InvalidDataException) { rejected = true; }
            Scenario.Check(rejected && Directory.GetFiles(imported).Length == 1, "truncated import rejected without residue");

            string csv = Path.Combine(folder, "history.csv");
            var counts = HistoryCsv.Write(csv, [.. catalog.Entries, catalog.Entries[0] with { Path = invalid }]);
            Scenario.Check(counts == (2, 1), "history CSV valid and invalid entries");
            string[] rows = File.ReadAllLines(csv);
            Scenario.Check(rows.Length == 9 && rows[0] == HistoryCsv.Header && File.ReadAllBytes(csv).Take(3).SequenceEqual(new byte[] { 239, 187, 191 }),
                "history CSV rows and UTF8 BOM");
            Scenario.Check(rows.Any(row => row.Contains("\"'=2,\"\"AI\"\"\"")), "spreadsheet-safe name");
            var log = ReplayLog.Load(replay);
            var series = new Series(2);
            series.Complete(result, log.Rounds);
            string[] totals = SeriesCsv.Lines("本番", series, result, seat => settings.players[seat].name!, 123, Path.GetFileName(replay)).ToArray();
            Scenario.Check(totals.Length == 5 && totals[1].Contains(Path.GetFileName(replay)), "series CSV standings and replay name");
            Scenario.Check(series.Seats.Sum(s => s.Points) == 0 && series.Seats.Sum(s => s.Wins) == log.Rounds.Sum(r => r.Wins.Length),
                "reconstructed statistics from verified replay");
            string checkpointPath = Path.Combine(folder, "current-match.json");
            var checkpoint = MatchCheckpoint.Create(checkpointPath, 123, progress: new(Observe: true, Length: 2));
            checkpoint.FinishMatch(result, log.Rounds.ToArray(), Path.GetFileName(replay));
            Scenario.Check(MatchCheckpoint.Load(checkpointPath).Finished[0].ReplayName == Path.GetFileName(replay), "export replay reference persisted");
            if (fixturePath != null) File.Copy(external, fixturePath, overwrite: true);
            Console.WriteLine("Android archive: import, duplicate, invalid input, active seed, exact bytes, verified history/series CSV and checkpoint passed");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
#endif
