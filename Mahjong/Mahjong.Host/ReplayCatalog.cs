using System.Globalization;
using System.Text;
using System.Text.Json;

public record ReplayHistoryEntry(string Path, DateTime Date, int Seed, bool EastOnly, bool Completed,
    string[] Names, Standing[] Standings, string? AbortReason, int RoundCount);

public record ReplayHistory(ReplayHistoryEntry[] Entries, int IncompleteCount, int UnreadableCount);

// Read only the catalog metadata here. Opening a replay uses ReplayLog's full validation.
public static class ReplayCatalog
{
    public static ReplayHistory List(string directory, int? hiddenSeed = null, bool completedOnly = false)
    {
        if (!Directory.Exists(directory)) return new([], 0, 0);
        var entries = new List<ReplayHistoryEntry>();
        int incomplete = 0, unreadable = 0;
        foreach (string path in Directory.EnumerateFiles(directory, "*.jsonl"))
        {
            try
            {
                using var lines = File.ReadLines(path, new UTF8Encoding(false, true)).GetEnumerator();
                if (!lines.MoveNext()) { incomplete++; continue; }
                var header = JsonElement.Parse(lines.Current);
                if (header.GetProperty("type").GetString() != "header") throw new InvalidDataException("牌譜ヘッダーがありません。");
                int seed = header.GetProperty("seed").GetInt32();
                if (seed == hiddenSeed) continue;
                string last = lines.Current;
                int rounds = 0;
                while (lines.MoveNext())
                {
                    last = lines.Current;
                    if (last.StartsWith("{\"type\":\"round_end\"", StringComparison.Ordinal)) rounds++;
                }
                var end = JsonElement.Parse(last);
                if (end.GetProperty("type").GetString() != "match_end") { incomplete++; continue; }
                string? status = end.GetProperty("status").GetString();
                if (status is not ("completed" or "aborted")) throw new InvalidDataException("終了状態が不正です。");
                bool completed = status == "completed";
                if (completedOnly && !completed) continue;
                bool eastOnly = header.GetProperty("settings").TryGetProperty("rules", out var rules) &&
                    rules.TryGetProperty("east_only", out var east) && east.GetBoolean();
                var standings = completed ? end.GetProperty("results").Deserialize<Standing[]>() ?? throw new InvalidDataException("順位記録がありません。") : [];
                if (completed && (standings.Length != 4 || standings.Any(s => s == null || s.seat is < 0 or > 3) || standings.Select(s => s.seat).Distinct().Count() != 4))
                    throw new InvalidDataException("順位記録が不正です。");
                string name = Path.GetFileNameWithoutExtension(path);
                DateTime date = name.Length >= 23 && DateTime.TryParseExact(name[..23], "yyyyMMdd-HHmmss-fffffff",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed) ? parsed : File.GetLastWriteTime(path);
                entries.Add(new(path, date, seed, eastOnly, completed, PlayerNames(header), standings,
                    completed ? null : end.GetProperty("reason").GetString(), rounds));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or
                InvalidDataException or ArgumentException or KeyNotFoundException or FormatException)
            { unreadable++; }
        }
        return new(entries.OrderByDescending(e => e.Date).ThenByDescending(e => e.Path, StringComparer.Ordinal).ToArray(), incomplete, unreadable);
    }

    public static string[] PlayerNames(JsonElement header)
    {
        string[] names = Enumerable.Range(0, 4).Select(i => $"席{i}").ToArray();
        if (!header.TryGetProperty("settings", out var settings) || settings.ValueKind != JsonValueKind.Object ||
            !settings.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array) return names;
        foreach (var player in players.EnumerateArray())
        {
            if (player.ValueKind != JsonValueKind.Object || !player.TryGetProperty("seat", out var seatValue) ||
                !seatValue.TryGetInt32(out int seat) || seat is < 0 or > 3) continue;
            string? name = player.TryGetProperty("name", out var label) && label.ValueKind == JsonValueKind.String ? label.GetString() : null;
            if (string.IsNullOrWhiteSpace(name))
                name = !player.TryGetProperty("module", out var module) || module.ValueKind == JsonValueKind.Null ? "あなた" : $"AI {seat}";
            names[seat] = name.Trim();
        }
        return names;
    }
}
