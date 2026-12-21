using System.Diagnostics;
using System.Text;
using System.Text.Json;

static class HumanTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Human seat: " + message);
    }

    static void CheckPrompts()
    {
        // Use actual requests from the engine so the displayed numbers match the host's candidates.
        var sample = new Scenario().Hand(0, "1m 2m 3m 1p 2p 3p 1s 2s 3s 5z 5z 5z 0m").At(52, "9s");
        sample.Play(r => r.legal_actions.Any(a => a.action == "riichi" && a.tsumogiri) ? "riichi" : null);
        var turn = sample.Requests[0];
        var ready = turn.legal_actions.First(a => a.action == "riichi" && a.tsumogiri);
        using var output = new StringWriter();
        var ui = new HumanPlayer(0, new StringReader($"0\nabc\n999\n{ready.id}\n2\n"), output);
        ui.Exchange(new { type = "event", event_type = "draw", payload = new { seat = 3, tile = (Tile?)null } });
        Check(output.ToString() == "", "private draw displayed");
        Check(ui.Exchange(turn) == ready, "invalid input changed the choice");
        var text = output.ToString();
        Check(text.Contains("赤5萬") && text.Contains("立直 ツモ切り 9索") && text.Contains("残り69枚") &&
              text.Split(new[] { "表示されている番号" }, StringSplitOptions.None).Length == 4, "turn display or retry");
        output.GetStringBuilder().Clear();
        var state = turn.state with { turn_seat = 3, pending_kan = "kakan", target = "5m",
            self = turn.state.self with { drawn_tile = null } };
        var reaction = new Request(2, "chankan", state, [new(1, "ron"), new(2, "pass")]);
        Check(ui.Exchange(reaction)?.action == "pass" && output.ToString().Contains("席3の加槓宣言（槍槓）") &&
              output.ToString().Contains("ロン") && output.ToString().Contains("見送り"), "chankan");
    }

    static object Bot(int seat) => new
    {
        seat, module = Path.Combine(AppContext.BaseDirectory, "Mahjong.Tests.exe"),
        arguments = new[] { "--fault-player", "ok" }
    };

    static void RunHost(object[] players, int human, string input, int expected, string mode = "test")
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"MahjongHuman-{Guid.NewGuid():N}"));
        try
        {
            var settings = new { mode, response_timeout_ms = 5000, players };
            File.WriteAllText(Path.Combine(folder.FullName, "settings.json"), JsonSerializer.Serialize(settings));
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Mahjong.Host.exe"))
            {
                WorkingDirectory = folder.FullName, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
#if !NETFRAMEWORK
                StandardInputEncoding = new UTF8Encoding(false),
#endif
                Arguments = "settings.json 123"
            };
            using var host = Process.Start(start) ?? throw new Exception("Host failed to start");
            var output = host.StandardOutput.ReadToEndAsync();
            var error = host.StandardError.ReadToEndAsync();
            host.StandardInput.Write(input);
            host.StandardInput.Close();
            if (!host.WaitForExit(30000))
            {
                TestProcess.Stop(host);
                throw new Exception("Human seat test timed out");
            }
            Check(host.ExitCode == expected, $"exit {host.ExitCode}: {error.Result}");
            string logs = Path.Combine(folder.FullName, "Replays");
            if (expected == 2)
            {
                Check(!Directory.Exists(logs) && error.Result.Contains("設定エラー"), "invalid settings started play");
                return;
            }
            string path = Directory.GetFiles(logs, "*.jsonl").Single();
            ReplayTests.CheckMatch(path, expected == 1);
            string text = output.Result;
            Check(text.Contains($"あなたは席{human}") && text.Contains("行動番号") && text.Contains("ドラ"), "missing prompt");
            var lines = File.ReadAllLines(path);
            Check(!lines.Any(l => l.Contains("\"type\":\"fault\"") || l.Contains("\"substitute\":true") ||
                  l.Contains("\"event_type\":\"penalty\"")), "human treated as a failed bot");
            for (int i = 0; i < 4; i++)
            {
                string end = Path.Combine(folder.FullName, $"end-{i}.txt");
                if (i == human) Check(!File.Exists(end), "bot launched for human");
                else Check(File.ReadAllText(end) == (expected == 1 ? "aborted" : "completed"), "bot shutdown");
            }
            if (expected == 0)
            {
                Check(text.Contains("鳴き後の打牌") && text.Contains("局収支") && text.Contains("1位"), "incomplete game display");
                Check(lines.Any(l => l.StartsWith($"{{\"type\":\"decision\",\"seat\":{human},")), "missing human decisions");
            }
            else Check(error.Result.Contains(input.Length == 0 ? "入力終了" : "中断しました"), "abort reason");
        }
        finally { folder.Delete(recursive: true); }
    }

    public static void Run()
    {
        CheckPrompts();
        RunHost([Bot(0), Bot(1), new { seat = 2 }, new { seat = 3, module = " " }], -1, "", 2);
        RunHost([Bot(0), Bot(1), Bot(1)], -1, "", 2);
        RunHost([Bot(0), Bot(1), Bot(4)], -1, "", 2);
        RunHost([new { seat = 0, module = (string?)null }, Bot(1), Bot(2), Bot(3)], 0, "q\n", 1);
        RunHost([Bot(0), new { seat = 1, module = "" }, Bot(2), Bot(3)], 1, "", 1, "match");
        RunHost([Bot(0), Bot(1), Bot(2), new { seat = 3 }], 3, "Q\n", 1);

        // Supply the same decisions as the deterministic test modules, except seat 2 calls when possible.
        var moves = new StringBuilder();
        Choice? Choose(int seat, object message)
        {
            if (message is not Request request) return null;
            if (seat != 2) return Match.Substitute(request);
            Choice choice = request.legal_actions.Find(a => a.action is "chi" or "pon") ?? Match.Substitute(request);
            moves.AppendLine(choice.id.ToString());
            return choice;
        }
        new Match(123).Play(new TableIO(Choose, _ => { }, _ => false));
        RunHost([Bot(3), Bot(0), Bot(1)], 2, moves.ToString(), 0);
        Console.WriteLine("Human seat settings, menus, cancellation, three bots and replay passed");
    }
}
