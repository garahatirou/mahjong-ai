using System.Globalization;
using System.Security.Cryptography;

namespace Mahjong.AndroidApp;

// Imported records are independent of the ongoing local match's seed and restart state.
internal static class ReplayArchive
{
    public static ReplayHistory List(string local, string imported, int? hiddenSeed = null, bool completedOnly = false)
    {
        var own = ReplayCatalog.List(local, hiddenSeed, completedOnly);
        var other = ReplayCatalog.List(imported);
        return new ReplayHistory(own.Entries.Concat(other.Entries).OrderByDescending(e => e.Date)
            .ThenByDescending(e => e.Path, StringComparer.Ordinal).ToArray(),
            own.IncompleteCount + other.IncompleteCount, own.UnreadableCount + other.UnreadableCount);
    }

    // Only publish a complete, verified replay; keep the exact bytes and avoid duplicate imports.
    public static async Task<bool> ImportAsync(Stream source, string filename, string local, string imported)
    {
        Directory.CreateDirectory(imported);
        string temporary = Path.Combine(imported, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await source.CopyToAsync(output);
            ReplayLog.Load(temporary);
            long length = new FileInfo(temporary).Length;
            byte[] hash = Hash(temporary);
            foreach (string directory in new[] { local, imported })
            {
                if (!Directory.Exists(directory)) continue;
                foreach (string path in Directory.EnumerateFiles(directory, "*.jsonl"))
                {
                    if (new FileInfo(path).Length == length && Hash(path).SequenceEqual(hash)) return false;
                }
            }
            string basename = Path.GetFileNameWithoutExtension(filename);
            DateTime date = basename.Length >= 23 && DateTime.TryParseExact(basename[..23], "yyyyMMdd-HHmmss-fffffff",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var original) ? original : DateTime.Now;
            string target = Path.Combine(imported, $"{date:yyyyMMdd-HHmmss-fffffff}-{Convert.ToHexString(hash)}.jsonl");
            File.Move(temporary, target);
            return true;
        }
        finally { File.Delete(temporary); }
    }

    static byte[] Hash(string path)
    {
        using var file = File.OpenRead(path);
        return SHA256.HashData(file);
    }
}
