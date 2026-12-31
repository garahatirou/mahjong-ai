using System.Security.Cryptography;
using System.Text.Json;

namespace Mahjong.AndroidApp;

// The seed and confirmed human/external AI actions reconstruct the match.
// Round-result advances are recorded as well so an unacknowledged result is shown again.
internal sealed class MatchCheckpoint
{
    const int CurrentVersion = 1;
    readonly string path;
    SavedMatch saved;
    readonly object gate = new();
    int cursor;

    sealed record Step(string Kind, int RequestId, int ActionId, string Fingerprint, int? Seat = null, int? Call = null, string? Code = null, string? Message = null);
    internal sealed record FinishedMatch(MatchResult Result, RoundSummary[] Rounds, string? ReplayName = null);
    sealed record SavedMatch(int Version, string Ruleset, int Seed, List<Step> Steps, string?[]? Modules = null, RuleOptions? Rules = null, string[]? Names = null,
        ProgressOptions? Progress = null, List<FinishedMatch>? Finished = null, bool AwaitingAdvance = false, string? HumanName = null);

    MatchCheckpoint(string path, SavedMatch saved)
    {
        this.path = path;
        this.saved = saved;
    }

    public int Seed => saved.Seed;
    public string?[] Modules => saved.Modules ?? new string?[Progress.Observe ? 4 : 3];
    public RuleOptions Rules => saved.Rules ?? RuleOptions.Default;
    public string[] Names => saved.Names ?? Enumerable.Range(1, Progress.Observe ? 4 : 3).Select(i => $"AI {i}").ToArray();
    public string HumanName => MatchDisplay.HumanName(saved.HumanName);
    public ProgressOptions Progress => saved.Progress ?? new();
    public IReadOnlyList<FinishedMatch> Finished => saved.Finished ?? [];
    public bool AwaitingAdvance => saved.AwaitingAdvance;
    public bool IsReplaying => cursor < saved.Steps.Count;

    public static MatchCheckpoint Create(string path, int seed, string?[]? modules = null, RuleOptions? rules = null, string[]? names = null, ProgressOptions? progress = null, string? humanName = null)
    {
        rules?.Validate();
        progress?.Validate();
        var checkpoint = new MatchCheckpoint(path, new SavedMatch(CurrentVersion, Match.Ruleset, seed, [], modules, rules, names, progress, HumanName: MatchDisplay.HumanName(humanName)));
        checkpoint.Save();
        return checkpoint;
    }

    public static MatchCheckpoint Load(string path)
    {
        var saved = JsonSerializer.Deserialize<SavedMatch>(File.ReadAllText(path))
            ?? throw new InvalidDataException("保存された対局がありません。");
        var progress = saved.Progress ?? new();
        progress.Validate();
        int count = progress.Observe ? 4 : 3;
        int completed = saved.Finished?.Count ?? 0;
        if (saved.Version != CurrentVersion || saved.Ruleset != Match.Ruleset || saved.Steps == null ||
            (saved.Modules != null && saved.Modules.Length != count) || (saved.Names != null && saved.Names.Length != count) ||
            saved.Names?.Any(string.IsNullOrWhiteSpace) == true || completed > progress.Length ||
            (saved.AwaitingAdvance && (completed == 0 || saved.Steps.Count != 0)) || (!saved.AwaitingAdvance && completed >= progress.Length))
            throw new InvalidDataException("保存された対局の形式が現在のバージョンと一致しません。");
        saved.Rules?.Validate();
        return new MatchCheckpoint(path, saved);
    }

    public Choice? ReplayChoice(Request request)
    {
        if (!IsReplaying) return null;
        var step = saved.Steps[cursor];
        if (step.Kind != "choice" || step.RequestId != request.request_id || step.Fingerprint != Fingerprint(request))
            throw new InvalidDataException("保存された局面と再現した局面が一致しません。");
        var choice = request.legal_actions.Find(a => a.id == step.ActionId)
            ?? throw new InvalidDataException("保存された行動が合法手にありません。");
        cursor++;
        return choice;
    }

    public ModuleFailure? ReplayFault(int seat, int call, object message)
    {
        if (!IsReplaying) return null;
        var step = saved.Steps[cursor];
        if (step.Kind != "fault" || step.Seat != seat || step.Call != call) return null;
        if (step.Fingerprint != Fingerprint(message) || step.Code == null || step.Message == null)
            throw new InvalidDataException("保存されたAI障害と再現した局面が一致しません。");
        cursor++;
        return new ModuleFailure(step.Code, step.Message);
    }

    public void RecordFault(int seat, int call, object message, ModuleFailure failure) =>
        Append(new Step("fault", 0, 0, Fingerprint(message), seat, call, failure.Code, failure.Message));

    public bool ReplayRoundAdvance(object result)
    {
        if (!IsReplaying) return false;
        var step = saved.Steps[cursor];
        if (step.Kind != "round" || step.Fingerprint != Fingerprint(result))
            throw new InvalidDataException("保存された局結果と再現した局結果が一致しません。");
        cursor++;
        return true;
    }

    public void RecordChoice(Request request, Choice choice) =>
        Append(new Step("choice", request.request_id, choice.id, Fingerprint(request)));

    public void RecordRoundAdvance(object result) => Append(new Step("round", 0, 0, Fingerprint(result)));

    void Append(Step step)
    {
        lock (gate)
        {
            if (IsReplaying || saved.AwaitingAdvance) throw new InvalidOperationException("現在の状態では新しい行動を追加できません。");
            saved.Steps.Add(step);
            try { Save(); }
            catch { saved.Steps.RemoveAt(saved.Steps.Count - 1); throw; }
            cursor++;
        }
    }

    public void UpdateProgress(ProgressOptions progress)
    {
        progress.Validate();
        lock (gate)
        {
            if (progress.Observe != Progress.Observe || progress.Length != Progress.Length || progress.FaultMode != Progress.FaultMode) throw new InvalidOperationException("対局中の形式と対局数は固定です。");
            Replace(saved with { Progress = progress });
        }
    }

    public void FinishMatch(MatchResult result, RoundSummary[] rounds, string? replayName = null)
    {
        lock (gate)
        {
            if (IsReplaying || AwaitingAdvance || Finished.Count >= Progress.Length || result.status != "completed")
                throw new InvalidOperationException("対局の完了状態が不正です。");
            Replace(saved with { Steps = [], Finished = [.. Finished, new FinishedMatch(result, rounds, replayName)], AwaitingAdvance = true });
            cursor = 0;
        }
    }

    public void BeginNext(int seed)
    {
        lock (gate)
        {
            if (!AwaitingAdvance || Finished.Count >= Progress.Length) throw new InvalidOperationException("次の対局は開始できません。");
            Replace(saved with { Seed = seed, Steps = [], AwaitingAdvance = false });
            cursor = 0;
        }
    }

    void Replace(SavedMatch next)
    {
        var previous = saved;
        saved = next;
        try { Save(); }
        catch { saved = previous; throw; }
    }

    static string Fingerprint(object value)
    {
        using var sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(JsonSerializer.SerializeToUtf8Bytes(value)));
    }

    void Save()
    {
        string temporary = path + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(output, saved);
            output.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }

    public void Complete() { lock (gate) File.Delete(path); }
}
