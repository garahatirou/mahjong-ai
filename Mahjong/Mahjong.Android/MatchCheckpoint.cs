using System.Security.Cryptography;
using System.Text.Json;

namespace Mahjong.AndroidApp;

// The seed and confirmed human/external AI actions reconstruct the match.
// Round-result advances are recorded as well so an unacknowledged result is shown again.
internal sealed class MatchCheckpoint
{
    const int CurrentVersion = 1;
    readonly string path;
    readonly SavedMatch saved;
    int cursor;

    sealed record Step(string Kind, int RequestId, int ActionId, string Fingerprint);
    sealed record SavedMatch(int Version, string Ruleset, int Seed, List<Step> Steps, string?[]? Modules = null, RuleOptions? Rules = null, string[]? Names = null);

    MatchCheckpoint(string path, SavedMatch saved)
    {
        this.path = path;
        this.saved = saved;
    }

    public int Seed => saved.Seed;
    public string?[] Modules => saved.Modules ?? new string?[3];
    public RuleOptions Rules => saved.Rules ?? RuleOptions.Default;
    public string[] Names => saved.Names ?? Enumerable.Range(1, 3).Select(i => $"AI {i}").ToArray();
    public bool IsReplaying => cursor < saved.Steps.Count;

    public static MatchCheckpoint Create(string path, int seed, string?[]? modules = null, RuleOptions? rules = null, string[]? names = null)
    {
        rules?.Validate();
        var checkpoint = new MatchCheckpoint(path, new SavedMatch(CurrentVersion, Match.Ruleset, seed, [], modules, rules, names));
        checkpoint.Save();
        return checkpoint;
    }

    public static MatchCheckpoint Load(string path)
    {
        var saved = JsonSerializer.Deserialize<SavedMatch>(File.ReadAllText(path))
            ?? throw new InvalidDataException("保存された対局がありません。");
        if (saved.Version != CurrentVersion || saved.Ruleset != Match.Ruleset || saved.Steps == null || saved.Modules is { Length: not 3 } ||
            saved.Names is { Length: not 3 } || saved.Names?.Any(string.IsNullOrWhiteSpace) == true)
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
        if (IsReplaying) throw new InvalidOperationException("再現中の対局に新しい行動は追加できません。");
        saved.Steps.Add(step);
        try { Save(); }
        catch { saved.Steps.RemoveAt(saved.Steps.Count - 1); throw; }
        cursor++;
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

    public void Complete() => File.Delete(path);
}
