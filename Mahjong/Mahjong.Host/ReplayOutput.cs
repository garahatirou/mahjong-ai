using System.Text;
using System.Text.Json;

sealed class ReplayOutput : IDisposable
{
    readonly bool optional;
    StreamWriter? writer;
    public string? Path { get; private set; }

    public ReplayOutput(string directory, int seed, bool optional)
    {
        this.optional = optional;
        if (optional && !Directory.Exists(directory)) return;
        try
        {
            if (!optional) Directory.CreateDirectory(directory);
            var file = System.IO.Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss-fffffff}-{seed}.jsonl");
            writer = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)) { AutoFlush = true };
            Path = file;
        }
        catch (Exception e) when (optional && IsFileError(e)) { Dispose(); }
    }

    public void Record(object data)
    {
        if (writer == null) return;
        try { writer.WriteLine(JsonSerializer.Serialize(data)); }
        catch (Exception e) when (optional && IsFileError(e))
        {
            Path = null;
            Dispose();
        }
    }

    static bool IsFileError(Exception e) => e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;

    public void Dispose()
    {
        try { writer?.Dispose(); }
        catch (Exception e) when (optional && IsFileError(e)) { Path = null; }
        finally { writer = null; }
    }
}
