using System.Globalization;

namespace Mahjong.Gui;

static class SeriesCsv
{
    public static string Text(string value)
    {
        value = value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        if (value.TrimStart() is ['=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠', ..])
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static IEnumerable<string> Lines(string mode, Series series, MatchResult match, Func<int, string> name, int seed, string replay)
    {
        yield return "区分,半荘,予定半荘数,累計順位,席番号,プレイヤー,今回順位,終了点,今回pt,累計pt,1位数,2位数,3位数,4位数,累計和了,累計放銃,累計副露,最高和了点,シード,牌譜";
        foreach (var row in match.results.OrderByDescending(r => series.Seats[r.seat].Points).ThenBy(r => r.seat))
        {
            var s = series.Seats[row.seat];
            int rank = 1 + series.Seats.Count(other => other.Points > s.Points);
            yield return string.Join(",", mode, series.Completed, series.Length, rank, row.seat + 1, Text(name(row.seat)),
                row.rank, row.score, row.points.ToString(CultureInfo.InvariantCulture), s.Points.ToString(CultureInfo.InvariantCulture),
                string.Join(",", s.Placements), s.Wins, s.DealIns, s.Calls, s.Best?.Hand.Points ?? 0, seed, Text(replay));
        }
    }
}
