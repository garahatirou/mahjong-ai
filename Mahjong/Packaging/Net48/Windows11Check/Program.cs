using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

static class Program
{
    static readonly string Root = AppContext.BaseDirectory;
    static readonly string Run = Path.Combine(Root, $"Check-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 6)}");
    static readonly string Work = Path.Combine(Run, "対局 テスト");
    static readonly string Report = Path.Combine(Run, "Report.txt");
    static readonly JavaScriptSerializer Json = new();

    static void Log(string line)
    {
        Console.WriteLine(line);
        File.AppendAllText(Report, line + Environment.NewLine, Encoding.UTF8);
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static Process Start(string arguments, bool capture = false)
    {
        var start = new ProcessStartInfo(Path.Combine(Work, "Mahjong.exe"), arguments)
        {
            WorkingDirectory = Work, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = capture, RedirectStandardError = capture
        };
        if (capture) start.StandardOutputEncoding = start.StandardErrorEncoding = Encoding.UTF8;
        // Limit discovery for this process tree only. This does not uninstall any runtimes.
        start.EnvironmentVariables["PATH"] = Environment.SystemDirectory + ";" + Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        start.EnvironmentVariables["DOTNET_ROOT"] = Path.Combine(Run, "absent");
        return Process.Start(start) ?? throw new IOException("アプリを起動できません。");
    }

    static void Stop(Process process)
    {
        if (process.HasExited) return;
        process.Kill();
        process.WaitForExit(5000);
    }

    static void Close(Process process)
    {
        Check(process.CloseMainWindow() && process.WaitForExit(15000) && process.ExitCode == 0,
            "ウィンドウを正常終了できませんでした。");
    }

    static void Runtime(Process process)
    {
        process.Refresh();
        var modules = process.Modules.Cast<ProcessModule>().Select(m => m.ModuleName.ToLowerInvariant()).ToArray();
        Check(modules.Contains("clr.dll") && !modules.Any(m => m is "coreclr.dll" or "hostfxr.dll" or "hostpolicy.dll"),
            "実行時のCLRを確認できませんでした。");
    }

    static void Verify(string file)
    {
        var lines = File.ReadAllLines(file);
        Check(lines.Length > 2 && lines[0].StartsWith("{\"type\":\"header\"") &&
            !lines.Any(s => s.StartsWith("{\"type\":\"fault\"") || s.Contains("\"substitute\":true")),
            "牌譜の不足またはAI障害");
        var end = Json.Deserialize<Dictionary<string, object>>(lines.Last());
        Check((string)end["type"] == "match_end" && (string)end["status"] == "completed", "半荘が未完了です。");
        var results = ((System.Collections.IEnumerable)end["results"]).Cast<Dictionary<string, object>>().ToArray();
        Check(results.Length == 4 && results.Sum(r => Convert.ToInt32(r["score"])) == 100000, "終了点が一致しません。");
        int rounds = lines.Count(s => s.StartsWith("{\"type\":\"round_end\""));
        int decisions = lines.Count(s => s.StartsWith("{\"type\":\"decision\""));
        Check(rounds > 0 && decisions > 0, "局または判断記録がありません。");
        using var replay = Start("--host --replay \"Results\\" + Path.GetFileName(file) + "\" --summary", true);
        try
        {
            var output = replay.StandardOutput.ReadToEndAsync();
            var error = replay.StandardError.ReadToEndAsync();
            Check(replay.WaitForExit(60000) && Task.WaitAll(new Task[] { output, error }, 5000) &&
                replay.ExitCode == 0 && output.Result.Contains("再計算一致"), "牌譜再生に失敗しました。");
            Log($"合格  {rounds}局、判断{decisions}回、合計100,000点、牌譜再計算一致");
        }
        finally { Stop(replay); }
    }

    static bool Finished(string path)
    {
        // A live game still owns the write handle during final notifications.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(file, Encoding.UTF8);
        string? last = null;
        while (reader.ReadLine() is string line) last = line;
        return last != null && last.StartsWith("{\"type\":\"match_end\",") && last.EndsWith("}");
    }

    static void Test(int games)
    {
        var watch = Stopwatch.StartNew();
        bool clean = EnvironmentCheck.Inspect(Log);
        string exe = Path.Combine(Work, "Mahjong.exe");
        File.Copy(Path.Combine(Root, "Mahjong.exe"), exe);
        using (var sha = SHA256.Create())
        using (var input = File.OpenRead(exe))
        using (var expected = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("ExpectedHash")!))
        {
            string hash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
            Check(hash == expected.ReadToEnd().Trim(), "同梱のMahjong.exeと異なります。");
            Log("Mahjong.exe SHA-256  " + hash);
        }

        using var setup = Start("");
        try
        {
            while (!setup.HasExited && watch.Elapsed.TotalSeconds < 45)
            {
                setup.Refresh();
                if (setup.MainWindowTitle.Contains("対局設定")) break;
                Thread.Sleep(250);
            }
            Check(!setup.HasExited && setup.MainWindowTitle.Contains("対局設定"), "対局設定画面が開きません。");
            Runtime(setup);
            Close(setup);
            Log("合格  通常起動、対局設定画面、.NET Framework CLR");
        }
        finally { Stop(setup); }
        string config = Path.Combine(Work, "Config", "settings.json");
        var settings = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(config));
        settings["series_length"] = games;
        settings["round_result_seconds"] = settings["final_result_seconds"] = 1;
        settings["play_speed"] = "fast";
        settings["mode"] = "test";
        File.WriteAllText(Path.Combine(Work, "Config", "check.json"), Json.Serialize(settings));
        string[] Logs() => Directory.GetFiles(Path.Combine(Work, "Results"), "*.jsonl");
        Log($"自動対局を{games}半荘実行します。画面には触れずにお待ちください。");
        using var game = Start("Config/check.json 100");
        try
        {
            bool completed = false;
            var progress = Stopwatch.StartNew();
            var completedFiles = new HashSet<string>();
            var samples = Path.Combine(Run, "Samples.csv");
            File.WriteAllText(samples, "games,seconds,privateBytes,handles,threads" + Environment.NewLine);
            while (!game.HasExited && progress.Elapsed.TotalMinutes < 3)
            {
                Thread.Sleep(1000);
                var logs = Logs();
                Check(logs.Length <= games, "指定回数を超えて進行しました。");
                foreach (var log in logs)
                {
                    if (completedFiles.Contains(log) || !Finished(log)) continue;
                    completedFiles.Add(log);
                    progress.Restart();
                    Runtime(game);
                    File.AppendAllText(samples, string.Join(",", completedFiles.Count, watch.ElapsedMilliseconds / 1000,
                        game.PrivateMemorySize64, game.HandleCount, game.Threads.Count) + Environment.NewLine);
                    Console.WriteLine($"{completedFiles.Count}/{games} 半荘完了");
                }
                if (completedFiles.Count != games) continue;
                Thread.Sleep(5000);
                Runtime(game);
                Check(Logs().Length == games && game.MainWindowTitle.Contains("四人麻雀"), "最終画面の停止に失敗しました。");
                Close(game);
                completed = true;
                break;
            }
            Check(completed, "制限時間内に連続対局が終わりませんでした。");
        }
        finally { Stop(game); }
        Log($"合格  付属AI 4席、{games}半荘で停止、正常終了");
        foreach (string file in Logs().OrderBy(x => x)) Verify(file);
        Check(Directory.GetFiles(Work, "*.dll", SearchOption.AllDirectories).Length == 0 &&
            Directory.GetFiles(Work, "*.exe", SearchOption.AllDirectories).Length == 1, "追加の実行ファイルを検出しました。");
        Log($"合格  単一EXE、所要時間 {watch.Elapsed.TotalSeconds:F1} 秒");
        Log(clean ? "判定  動作合格。追加の.NETは確認範囲内で検出されませんでした。"
                  : "判定  動作合格。追加の.NETがあるため未導入環境の確認は対象外です。");
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        int code = 0;
        try
        {
            Directory.CreateDirectory(Work);
            string version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            Log($"四人麻雀 v{version} Windows 11 動作確認  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            var options = args.Where(a => a != "--auto").ToArray();
            int games = 2;
            if (options.Length != 0 && (options.Length != 2 || options[0] != "--games" ||
                !int.TryParse(options[1], out games) || games < 1 || games > 1000))
                throw new ArgumentException("Windows11Check.exe [--games 1～1000] [--auto]");
            Test(games);
        }
        catch (Exception e)
        {
            code = 1;
            string message = "確認失敗  " + e.GetBaseException().Message;
            try { Log(message); } catch { Console.WriteLine(message); }
        }
        Console.WriteLine(Report);
        if (!args.Contains("--auto") && !Console.IsInputRedirected)
        {
            Console.WriteLine("Enterキーで閉じます。");
            Console.ReadLine();
        }
        return code;
    }
}
