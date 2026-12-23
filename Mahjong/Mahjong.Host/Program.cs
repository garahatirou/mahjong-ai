using System.Text;
using System.Text.Json;
if (!AppContext.TryGetSwitch("Mahjong.SingleFile", out var embedded) || !embedded)
    Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
if (args.FirstOrDefault() == "--replay")
{
    Environment.ExitCode = ReplayCommand.Run(args.Skip(1).ToArray(), Console.In, Console.Out, Console.Error);
    return;
}
LiveGame session;
try
{
    session = new LiveGame(args.ElementAtOrDefault(0) ?? "Config/settings.json")
    {
        Faulted = Console.Error.WriteLine,
        RoundFinished = (match, game) =>
            Console.WriteLine($"{"東南西"[match.RoundIndex / 4]}{match.RoundIndex % 4 + 1}局 {match.Honba}本場  {game.ResultLabel}  {string.Join(" ", match.Scores)}  供託{match.Pot}本" + (game.Wareme.enabled ? "  " + ScoreText.WaremeLabel(game.Wareme) : ""))
    };
}
catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"設定エラー  {ex.Message}");
    Environment.ExitCode = 2;
    return;
}
int seed = args.Length > 1 ? int.Parse(args[1]) : MatchSeed.Next();
string replayDir = args is [_, _, "--replay-dir", var directory] ? directory : "Replays";
var humanSeat = session.HumanSeat;
var human = humanSeat is int seat ? new HumanPlayer(seat, Console.In, Console.Out, session.CountedMode) : null;
session.Started = path => Console.WriteLine(human == null ? $"四人打ち対局  {path}" : $"四人打ち対局  あなたは席{humanSeat}  AI 3席");
try
{
    var end = session.Play(seed, replayDir, human == null ? null : human.Exchange);
    if (human != null) Console.WriteLine($"牌譜  {session.ReplayPath}");
    foreach (var result in end.results)
    {
        if (human == null) Console.WriteLine(new { result.rank, result.seat, result.score, result.points });
        else Console.WriteLine($"{result.rank}位  席{result.seat}  {result.score}点  {result.points:+0.0;-0.0;0.0}" +
            (result.seat == humanSeat ? "  あなた" : ""));
    }
}
catch (Exception ex)
{
    if (human != null) Console.WriteLine($"牌譜  {session.ReplayPath}");
    Console.Error.WriteLine(ex.Message);
    Environment.ExitCode = 1;
}
