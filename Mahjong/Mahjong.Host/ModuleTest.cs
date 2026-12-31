using System.Diagnostics;

public record ModuleTestResult(string Code, string Message, long Milliseconds, string Diagnostic = "");

public static class ModuleTest
{
    // Stop inside the second request, before the round can affect any real scores.
    sealed class Completed : Exception { }

    public static ModuleTestResult Run(SeatConfig player, RuleOptions rules, int timeout,
        CancellationToken cancellation = default, Func<IPlayerModule>? factory = null)
    {
        var timer = Stopwatch.StartNew();
        Task<string>? diagnostic = null;
        string code, message;
        try
        {
            using var bot = factory?.Invoke() ?? new Module(timeout);
            cancellation.ThrowIfCancellationRequested();
            rules.Validate();
            bot.Start(player, captureErrors: true);
            if (bot is Module process) diagnostic = process.ReadDiagnostics();
            int[] scores = [25000, 25000, 25000, 25000];
            bot.Exchange(LiveGame.StartMessage(player.seat, rules, scores), cancellation);
            int replies = 0;
            Choice? Send(int seat, object data)
            {
                cancellation.ThrowIfCancellationRequested();
                if (seat != player.seat)
                    return data is Request request ? Match.Substitute(request) : null;
                var reply = bot.Exchange(data, cancellation);
                cancellation.ThrowIfCancellationRequested();
                if (data is Request current)
                {
                    if (reply == null) throw new ModuleFailure("invalid_response", "行動要求に応答がありません。");
                    if (!current.legal_actions.Any(a => a.id == reply.id)) throw new ModuleFailure("illegal_action", $"Unknown action_id {reply.id}");
                    if (++replies == 2) throw new Completed();
                }
                return reply;
            }

            // Make the tested seat dealer. TableIO sends only its private view and public events.
            var io = new TableIO(Send, _ => { }, seat => seat != player.seat);
            var round = new Round(player.seat, 0, 0, scores, Tiles.Wall(new Random(100), rules.red_fives), io, rules);
            try
            {
                round.Play();
                return new("incomplete", "2回の応答を確認する前にテスト局が終了しました。", timer.ElapsedMilliseconds);
            }
            catch (Completed)
            {
                timer.Stop();
                bot.Finish(new { type = "match_end", status = "aborted", reason = "接続テスト完了",
                    scores, pot = round.Pot, round = player.seat, honba = 0 });
                return new("ok", "正常応答（2回）", timer.ElapsedMilliseconds);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return new("cancelled", "中止しました。", timer.ElapsedMilliseconds);
        }
        catch (ModuleFailure ex)
        {
            code = ex.Code;
            message = code switch
            {
                "exit" => "応答前に終了したか、標準出力が閉じられました。",
                "timeout" => $"応答期限（{timeout} ms）を超えました。",
                "invalid_utf8" => "標準出力を UTF-8 にしてください。",
                "invalid_json" => "JSON が不正です。標準出力は応答だけを1行ずつ送ってください。",
                "invalid_response" => "type、request_id、action_id の形式を確認してください。",
                "request_mismatch" => "request_id が一致しません。応答の重複も確認してください。",
                "illegal_action" => "action_id が合法手に含まれていません。",
                _ => $"通信エラー　{ex.Message}"
            };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            code = "startup";
            message = ex switch
            {
                System.ComponentModel.Win32Exception { NativeErrorCode: 2 or 3 } =>
                    $"起動失敗　{Path.GetFileName(player.module)} が見つかりません。パスを確認してください。",
                System.ComponentModel.Win32Exception { NativeErrorCode: 5 } =>
                    "起動失敗　実行ファイルへのアクセスが拒否されました。",
                System.ComponentModel.Win32Exception { NativeErrorCode: 193 } =>
                    "起動失敗　実行ファイルの形式が不正です。EXE、Python、JavaScript を指定してください。",
                _ => $"起動失敗　{ex.Message}"
            };
        }
        if (diagnostic != null && !diagnostic.IsCompleted) Task.WhenAny(diagnostic, Task.Delay(200)).GetAwaiter().GetResult();
        string detail = diagnostic is { Status: TaskStatus.RanToCompletion } ? diagnostic.Result : "";
        return new(code, message, timer.ElapsedMilliseconds, detail);
    }
}
