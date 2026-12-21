using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Mahjong.Gui;

sealed class OrganizerSession(Settings settings)
{
    public string Mode => settings.mode == "match" ? "本番" : "リハーサル";
    string? directory;

    public string Prepare()
    {
        if (directory != null) return directory;
        string id = $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}".Substring(0, 24);
        string path = Path.Combine(settings.replay_directory, Mode, id);
        Directory.CreateDirectory(path);
        using (var file = File.Open(Path.Combine(path, "settings.json"), FileMode.CreateNew, FileAccess.Write))
            JsonSerializer.Serialize(file, settings, new JsonSerializerOptions { WriteIndented = true });
        return directory = path;
    }

    internal static string CsvText(string value)
    {
        value = value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        if (value.TrimStart() is ['=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠', ..])
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public void Export(Series series, MatchResult match, Func<int, string> name, int seed, string replay)
    {
        var rows = new List<string>
        {
            "区分,半荘,予定半荘数,累計順位,席番号,プレイヤー,今回順位,終了点,今回pt,累計pt,1位数,2位数,3位数,4位数,累計和了,累計放銃,累計副露,最高和了点,シード,牌譜"
        };
        foreach (var r in match.results.OrderByDescending(r => series.Seats[r.seat].Points).ThenBy(r => r.seat))
        {
            var s = series.Seats[r.seat];
            int rank = 1 + series.Seats.Count(other => other.Points > s.Points);
            rows.Add(string.Join(",", Mode, series.Completed, series.Length, rank, r.seat + 1, CsvText(name(r.seat)),
                r.rank, r.score, r.points.ToString(CultureInfo.InvariantCulture), s.Points.ToString(CultureInfo.InvariantCulture),
                string.Join(",", s.Placements), s.Wins, s.DealIns, s.Calls, s.Best?.Hand.Points ?? 0, seed, CsvText(Path.GetFileName(replay))));
        }
        // New snapshots keep earlier results readable even while a spreadsheet holds them open.
        var path = Path.Combine(directory!, $"成績-{series.Completed:D4}.csv");
        File.WriteAllLines(path + ".tmp", rows, new UTF8Encoding(true));
        File.Move(path + ".tmp", path);
    }
}
