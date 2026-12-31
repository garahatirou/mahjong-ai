using System.Globalization;
using System.Text;
using System.Text.Json;
using Mahjong.Gui;

namespace Mahjong.AndroidApp;

internal static class HistoryCsv
{
    public const string Header = "対局日時,形式,区分,シード,席番号,プレイヤー,順位,終了点,ポイント,局数,和了,放銃,副露,最高和了点,最高受取点,割れ目局数,割れ目追加収支,トビ,飛ばし,トビ賞,牌譜";

    public static (int Matches, int Skipped) Write(string path, IEnumerable<ReplayHistoryEntry> entries)
    {
        int matches = 0, skipped = 0;
        using var output = new StreamWriter(path, false, new UTF8Encoding(true));
        output.WriteLine(Header);
        foreach (var entry in entries.Where(e => e.Completed))
        {
            string[] rows;
            try { rows = Rows(entry); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
                InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException)
            { skipped++; continue; }
            foreach (var row in rows) output.WriteLine(row);
            matches++;
        }
        return (matches, skipped);
    }

    static string[] Rows(ReplayHistoryEntry entry)
    {
        var log = ReplayLog.Load(entry.Path);
        var end = log.Rows[^1].Deserialize<MatchResult>() ?? throw new InvalidDataException("成績がありません。");
        if (end.status != "completed") throw new InvalidDataException("完了した対局ではありません。");
        var names = ReplayCatalog.PlayerNames(log.Rows[0]);
        var mode = log.Rows[0].GetProperty("settings").GetProperty("mode").GetString() == "match" ? "本番" : "テスト";
        var series = new Series(1);
        if (log.Current) series.Complete(end, log.Rounds);
        var culture = CultureInfo.InvariantCulture;
        return end.results.OrderBy(r => r.rank).Select(row =>
        {
            var s = series.Seats[row.seat];
            // Legacy replays retain verified standings, but do not contain recomputed round summaries.
            string stats = log.Current ? string.Join(",", s.Wins, s.DealIns, s.Calls, s.Best?.Hand.Points ?? 0,
                s.HighestReceived, s.WaremeRounds, s.WaremeDelta, s.Busts, s.Knockouts, s.Awards.ToString(culture))
                : new string(',', 9);
            return string.Join(",", entry.Date.ToString("yyyy-MM-dd HH:mm:ss", culture), entry.EastOnly ? "東風戦" : "東南戦",
                mode, log.Seed, row.seat + 1, SeriesCsv.Text(names[row.seat]), row.rank, row.score, row.points.ToString(culture),
                entry.RoundCount, stats, SeriesCsv.Text(Path.GetFileName(entry.Path)));
        }).ToArray();
    }
}
