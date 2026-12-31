using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

public record SeatConfig([property: JsonRequired] int seat, string? module, string[]? arguments,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? name = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? runtime = null);
public record Settings(string mode, int response_timeout_ms, SeatConfig[] players)
{
    public RuleOptions rules { get; init; } = RuleOptions.Default;
    public string play_speed { get; init; } = "standard";
    public int series_length { get; init; } = 1;
    public string replay_directory { get; init; } = "Replays";
    public int round_result_seconds { get; init; }
    public int final_result_seconds { get; init; }
    public static IReadOnlyList<int> ResultDelays { get; } = Array.AsReadOnly(new[] { 0, 1, 5, 10 });

    public static Settings Load(string path, bool migrateGuiDefaults = false)
    {
        var json = JsonElement.Parse(File.ReadAllText(path));
        var settings = json.Deserialize<Settings>()
            ?? throw new InvalidDataException("設定が空です。");
        if (settings.mode is not ("test" or "match") || settings.response_timeout_ms <= 0)
            throw new InvalidDataException("mode は test または match、response_timeout_ms は正の整数にしてください。");
        if (!ResultDelays.Contains(settings.round_result_seconds) || !ResultDelays.Contains(settings.final_result_seconds))
            throw new InvalidDataException("結果画面の待ち時間は0・1・5・10秒から選んでください。");
        if (settings.series_length < 1) throw new InvalidDataException("連続対局数は1以上の整数を指定してください。");
        if (settings.rules == null) throw new InvalidDataException("対局ルールの設定が不正です。");
        if (settings.play_speed is not ("standard" or "medium" or "fast"))
            throw new InvalidDataException("対局速度は standard、medium、fast から指定してください。");
        // A pre-preset GUI save always contained all five switches, even when untouched.
        if (migrateGuiDefaults && json.TryGetProperty("rules", out var saved) && !saved.TryGetProperty("m_league", out _) &&
            settings.rules == (RuleOptions.Default with { nagashi_mangan = true, kiriage_mangan = false }))
            settings = settings with { rules = RuleOptions.Default };
        if (!settings.rules.m_league && json.TryGetProperty("rules", out var old))
            settings = settings with { rules = settings.rules with
            {
                counted_yakuman = old.TryGetProperty("counted_yakuman", out _) ? settings.rules.counted_yakuman : RuleOptions.Legacy.counted_yakuman,
                double_wind_pair_fu = old.TryGetProperty("double_wind_pair_fu", out _) ? settings.rules.double_wind_pair_fu : RuleOptions.Legacy.double_wind_pair_fu,
                ron = old.TryGetProperty("ron", out _) ? settings.rules.ron : RuleOptions.Legacy.ron,
                bust = old.TryGetProperty("bust", out _) ? settings.rules.bust : RuleOptions.Legacy.bust,
                draws = old.TryGetProperty("draws", out _) ? settings.rules.draws : RuleOptions.Legacy.draws
            }};
        settings.rules.Validate();
        var players = settings.players;
        if (players == null || players.Any(p => p == null || p.seat is < 0 or > 3) ||
            players.Select(p => p.seat).Distinct().Count() != players.Length)
            throw new InvalidDataException("席番号は0〜3で、重複しないように指定してください。");
        if (players.Count(p => !string.IsNullOrWhiteSpace(p.module)) < 3)
            throw new InvalidDataException("人間席は1席までです。3席以上にモジュールを設定してください。");
        if (players.Length == 3)
        {
            int missing = Enumerable.Range(0, 4).Except(players.Select(p => p.seat)).Single();
            players = [.. players, new SeatConfig(missing, null, [])];
        }
        return settings with { players = players };
    }
}
public sealed class ModuleFailure(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public interface IPlayerModule : IDisposable
{
    void Start(SeatConfig config, bool captureErrors = false);
    Choice? Exchange(object message, CancellationToken cancellation = default);
    void Finish(object end);
}

sealed class Module : IPlayerModule
{
    readonly Process process = new();
    readonly int timeout;
    bool started;
#if NETFRAMEWORK
    ModuleJob? job;
    StreamWriter input = null!;
#endif
    public Module(int timeoutMs) => timeout = timeoutMs;
    public void Start(SeatConfig config, bool captureErrors = false)
    {
#if DEBUG
        string configuration = "Debug";
#else
        string configuration = "Release";
#endif
        var info = new ProcessStartInfo(Path.GetFullPath(config.module!.Replace("{configuration}", configuration)))
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = captureErrors,
#if !NETFRAMEWORK
            StandardInputEncoding = new UTF8Encoding(false),
#endif
            StandardErrorEncoding = captureErrors ? new UTF8Encoding(false) : null,
            StandardOutputEncoding = new UTF8Encoding(false, true),
            CreateNoWindow = true
        };
        ScriptRuntime.Configure(info, config.runtime);
        foreach (var arg in config.arguments ?? []) ModuleLaunch.Add(info, arg);
        process.StartInfo = info;
#if NETFRAMEWORK
        job = new ModuleJob();
#endif
        started = process.Start();
        if (!started) throw new IOException("Could not start module");
#if NETFRAMEWORK
        job.Attach(process);
        input = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
#endif
    }
    // Keep just the tail of diagnostics, draining the pipe even for a noisy module.
    public async Task<string> ReadDiagnostics()
    {
        var buffer = new char[1024];
        string tail = "";
        try
        {
            int n;
            while ((n = await process.StandardError.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
            {
                tail += new string(buffer, 0, n);
                if (tail.Length > 500) tail = tail.Substring(tail.Length - 500);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { }
        return tail.Trim();
    }

    public Choice? Exchange(object message, CancellationToken cancellation = default)
    {
        using var deadline = cancellation.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellation)
            : new CancellationTokenSource();
        deadline.CancelAfter(timeout);
        try
        {
            if (process.HasExited) throw new ModuleFailure("exit", $"Module exited ({process.ExitCode})");
#if NETFRAMEWORK
            deadline.Token.ThrowIfCancellationRequested();
            input.WriteLineAsync(JsonSerializer.Serialize(message)).WaitAsync(deadline.Token).GetAwaiter().GetResult();
            if (message is not Request request) return null;
            var line = process.StandardOutput.ReadLineAsync().WaitAsync(deadline.Token).GetAwaiter().GetResult();
#else
            process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message).AsMemory(), deadline.Token)
                .WaitAsync(deadline.Token).GetAwaiter().GetResult();
            if (message is not Request request) return null;
            var line = process.StandardOutput.ReadLineAsync(deadline.Token).AsTask()
                .WaitAsync(deadline.Token).GetAwaiter().GetResult();
#endif
            if (line == null) throw new ModuleFailure("exit", "Module closed stdout before replying");
            return ParseResponse(line, request);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
#if NETFRAMEWORK
            // Framework stream operations do not accept cancellation tokens.
            job?.Dispose();
#endif
            cancellation.ThrowIfCancellationRequested();
            throw new ModuleFailure("timeout", $"Module communication timed out after {timeout} ms");
        }
        catch (DecoderFallbackException)
        {
            throw new ModuleFailure("invalid_utf8", "Response is not valid UTF-8");
        }
        catch (JsonException)
        {
            throw new ModuleFailure("invalid_json", "Expected one JSON object with unique field names");
        }
        catch (IOException ex)
        {
            throw new ModuleFailure(process.HasExited ? "exit" : "io_error", ex.Message);
        }
    }

    internal static Choice ParseResponse(string line, Request request)
    {
        using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) ||
            type.ValueKind != JsonValueKind.String || type.GetString() != "action_response")
            throw new ModuleFailure("invalid_response", "Expected type action_response");
        int ReadId(string field)
        {
            if (!root.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.Number ||
                !value.TryGetInt32(out int id))
                throw new ModuleFailure("invalid_response", $"Expected integer {field}");
            return id;
        }
        int requestId = ReadId("request_id");
        if (requestId != request.request_id)
            throw new ModuleFailure("request_mismatch", $"Expected request_id {request.request_id}, got {requestId}");
        int id = ReadId("action_id");
        return request.legal_actions.Find(a => a.id == id)
            ?? throw new ModuleFailure("illegal_action", $"Unknown action_id {id}");
    }

    public void Finish(object end)
    {
        if (!started) return;
        // The result has already been recorded. A failed final notification cannot change it.
        try { Exchange(end); }
        catch (ModuleFailure) { }
    }
    public void Dispose()
    {
        try
        {
            if (started && !process.WaitForExit(500))
            {
#if NETFRAMEWORK
                job?.Dispose();
                if (!process.WaitForExit(200)) process.Kill();
#else
                process.Kill(true);
#endif
                process.WaitForExit(1000);
            }
        }
        catch (InvalidOperationException) { }
        finally
        {
#if NETFRAMEWORK
            job?.Dispose();
            if (started)
            {
                process.StandardInput.BaseStream.Dispose();
                process.StandardOutput.Dispose();
                if (process.StartInfo.RedirectStandardError) process.StandardError.Dispose();
            }
#endif
            process.Dispose();
        }
    }
}
