using System.Text;
using System.Text.Json;

// One lifecycle for both front ends. Only the host owns the modules and full replay.
public sealed class LiveGame(Settings settings)
{
    public LiveGame(string settingsPath) : this(Settings.Load(settingsPath)) { }
    internal static object StartMessage(int seat, RuleOptions rules, int[] scores) =>
        new { type = "match_start", protocol_version = 1, seat, ruleset = Match.Ruleset, rules, scores };
    public IReadOnlyDictionary<int, string> PlayerNames => settings.players.Where(p => !string.IsNullOrWhiteSpace(p.name))
        .ToDictionary(p => p.seat, p => p.name!.Trim());
    public CountedYakuman CountedMode => settings.rules.counted_yakuman;
    public int? HumanSeat => settings.players.SingleOrDefault(p => string.IsNullOrWhiteSpace(p.module))?.seat;
    public string? ReplayPath { get; private set; }
    public Action<string>? Started { get; set; }
    public Action<string>? Faulted { get; init; }
    public Action<int, string>? PlayerFaulted { get; init; }
    public Action<Match, Round>? RoundFinished { get; init; }
    public Func<SeatConfig, IPlayerModule>? PlayerModuleFactory { get; init; }

    public MatchResult Play(int seed, string replayDir, Func<object, Choice?>? human, TableViewer? viewer = null, bool optionalReplay = false)
    {
        if (HumanSeat.HasValue != (human != null)) throw new InvalidOperationException("人間席の設定が一致しません。");
        if (viewer != null && (viewer.Seat is < 0 or > 3 || HumanSeat is int seat && viewer.Seat != seat))
            throw new InvalidOperationException("表示する席が対局設定と一致しません。");
        using var log = new ReplayOutput(replayDir, seed, optionalReplay);
        ReplayPath = log.Path;
        var humanSeat = HumanSeat;
        var bots = settings.players.Where(p => p.seat != humanSeat)
            .ToDictionary(p => p.seat, p => PlayerModuleFactory?.Invoke(p) ?? new Module(settings.response_timeout_ms));
        if (ReplayPath != null) Started?.Invoke(ReplayPath);
        var match = new Match(seed, settings.rules);
        const string ruleset = Match.Ruleset;
        void Record(object data)
        {
            log.Record(data);
            ReplayPath = log.Path;
        }
        void Fault(int s, string code, string message, Request? request = null)
        {
            string phase = request?.phase ?? (code == "startup" ? "startup" : "notification");
            string reason = $"Seat {s} [{code}]: {message}";
            Record(new { type = "fault", seat = s, code, reason, phase, request_id = request?.request_id,
                round = match.RoundIndex, honba = match.Honba });
            match.Disable(s);
            bots[s].Dispose();
            if (settings.mode == "test") throw new IOException(reason);
            Faulted?.Invoke(reason);
            PlayerFaulted?.Invoke(s, reason);
        }
        Choice? Send(int s, object data)
        {
            if (s == humanSeat) return human!(data);
            if (!match.Broken(s))
            {
                try { return bots[s].Exchange(data); }
                catch (ModuleFailure e) { Fault(s, e.Code, e.Message, data as Request); }
            }
            return data is Request request ? Match.Substitute(request) : null;
        }
        void Finish(object end)
        {
            Record(end);
            foreach (var (s, bot) in bots)
                if (!match.Broken(s)) bot.Finish(end);
        }
        var table = new TableIO(Send, Record, match.Broken) { Viewer = viewer, RevealHands = humanSeat == null };
        try
        {
            Record(new { type = "header", settings, seed, wall_version = "net10-shuffle-v1", protocol_version = 1, ruleset });
            foreach (var config in settings.players)
            {
                if (config.seat == humanSeat) continue;
                try { bots[config.seat].Start(config); }
                catch (OperationCanceledException ex) when (ex.CancellationToken.IsCancellationRequested) { throw; }
                catch (Exception e)
                {
                    Fault(config.seat, "startup", e.Message);
                    continue;
                }
                Send(config.seat, StartMessage(config.seat, settings.rules, match.Scores));
            }
            var end = match.Play(table, game => RoundFinished?.Invoke(match, game));
            Finish(end);
            return end;
        }
        catch (Exception ex)
        {
            string reason = ex is OperationCanceledException { CancellationToken.IsCancellationRequested: true }
                ? "対局を中断しました。" : ex.Message;
            Finish(new { type = "match_end", status = "aborted", reason,
                scores = match.Scores, pot = match.Pot, round = match.RoundIndex, honba = match.Honba });
            throw;
        }
        finally { foreach (var (s, bot) in bots) if (!match.Broken(s)) bot.Dispose(); }
    }
}
