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

    internal static string CsvText(string value) => SeriesCsv.Text(value);

    public void Export(Series series, MatchResult match, Func<int, string> name, int seed, string replay)
    {
        var rows = SeriesCsv.Lines(Mode, series, match, name, seed, Path.GetFileName(replay));
        // New snapshots keep earlier results readable even while a spreadsheet holds them open.
        var path = Path.Combine(directory!, $"成績-{series.Completed:D4}.csv");
        File.WriteAllLines(path + ".tmp", rows, new UTF8Encoding(true));
        File.Move(path + ".tmp", path);
    }
}
