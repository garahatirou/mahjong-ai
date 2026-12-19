using System.Diagnostics;

public static class ScriptRuntime
{
    public static string? Language(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".py" => "Python 3",
        ".js" or ".mjs" or ".cjs" => "Node.js",
        _ => null
    };

    static IEnumerable<string> Candidates(bool python)
    {
        string[] names = python ? ["python.exe", "python3.exe", "py.exe"] : ["node.exe"];
        foreach (var item in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string dir = item.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(dir)) continue;
            foreach (var name in names)
            {
                // WindowsApps can contain a Store shortcut instead of a Python interpreter.
                if (python && name != "py.exe" && Path.GetFileName(Path.TrimEndingDirectorySeparator(dir))
                    .Equals("WindowsApps", StringComparison.OrdinalIgnoreCase)) continue;
                yield return Path.Combine(dir, name);
            }
        }
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!python)
        {
            yield return Path.Combine(programs, "nodejs", "node.exe");
            yield break;
        }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "py.exe");
        foreach (string dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), programs })
            foreach (string distribution in new[] { "Anaconda3", "Miniconda3" })
                yield return Path.Combine(dir, distribution, "python.exe");
    }

    public static string? Detect(string language) =>
        Candidates(language == "Python 3").FirstOrDefault(File.Exists);

    public static void Configure(ProcessStartInfo info, string? runtime)
    {
        string script = info.FileName;
        if (Language(script) is not { } language) return;
        if (!File.Exists(script)) throw new FileNotFoundException($"スクリプトが見つかりません。{script}");
        string? exe = string.IsNullOrWhiteSpace(runtime) ? Detect(language) : Path.GetFullPath(runtime);
        if (!File.Exists(exe) || !Path.GetExtension(exe).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{language} の実行ファイルを指定してください。");
        info.FileName = exe;
        if (language == "Python 3")
        {
            if (Path.GetFileName(exe).Equals("py.exe", StringComparison.OrdinalIgnoreCase))
                info.ArgumentList.Add("-3");
            info.ArgumentList.Add("-u");
            info.Environment["PYTHONIOENCODING"] = "utf-8";
        }
        info.ArgumentList.Add(script);
    }
}
