using System.Text;
using System.Text.Json;

// A real child process with the same stdin/stdout contract as BasicAI.
static class FaultPlayer
{
    public static void Run(string behavior)
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        int seat = -1;
        int round = 0;
        while (Console.ReadLine() is string line)
        {
            using var message = JsonDocument.Parse(line);
            var root = message.RootElement;
            switch (root.GetProperty("type").GetString())
            {
                case "match_start":
                    seat = root.GetProperty("seat").GetInt32();
                    if (behavior == "no-read") Thread.Sleep(15000);
                    if (behavior == "stderr") Console.Error.WriteLine("test diagnostic");
                    break;
                case "round_start":
                    round++;
                    break;
                case "action_request":
                    var request = root.Deserialize<Request>()!;
                    if (!Reply(request, behavior, round)) return;
                    break;
                case "match_end":
                    File.WriteAllText($"end-{seat}.txt", root.GetProperty("status").GetString());
                    return;
            }
        }
    }

    static bool Reply(Request request, string behavior, int round)
    {
        int id = request.request_id;
        var actions = request.legal_actions;
        var choice = actions.Find(a => a.action is "tsumo" or "ron")
            ?? actions.Find(a => a.action == "pass" || a.action == "discard" && a.tsumogiri)
            ?? actions.First(a => a.action == "discard");
        bool inject = behavior switch
        {
            "ok" or "stderr" or "declare" => false,
            "second-round" => round == 2,
            "after-riichi" => id > 1 && actions.Any(a => a.action is "ron" or "tsumo"),
            "reaction" => request.phase == "reaction",
            "after-call" => request.phase == "after_call",
            _ => true
        };
        if (!inject)
        {
            if (id == 1 && behavior is "after-riichi" or "declare")
                choice = actions.First(a => a.action == "riichi" && a.tsumogiri);
            if (behavior == "after-call" && request.phase == "reaction")
                choice = actions.Find(a => a.action is "chi" or "pon") ?? choice;
            Console.WriteLine(JsonSerializer.Serialize(new Response(id, choice.id)));
            return true;
        }

        switch (behavior)
        {
            case "exit":
                Environment.ExitCode = 23;
                return false;
            case "partial":
                Console.Write("{\"type\":");
                goto case "timeout";
            case "timeout":
                Console.ReadLine();
                return false;
            case "bad-utf8":
                Console.OpenStandardOutput().Write(new byte[] { 0xff, 10 }, 0, 2);
                break;
            case "malformed":
                Console.WriteLine("{");
                break;
            case "blank":
                Console.WriteLine();
                break;
            case "non-object":
                Console.WriteLine("[]");
                break;
            case "wrong-type":
                Console.WriteLine(JsonSerializer.Serialize(new Response(id, choice.id, "event")));
                break;
            case "missing-id":
                Console.WriteLine(JsonSerializer.Serialize(new { type = "action_response", action_id = choice.id }));
                break;
            case "wrong-request":
                Console.WriteLine(JsonSerializer.Serialize(new Response(id + 1, choice.id)));
                break;
            case "string-id":
                Console.WriteLine(JsonSerializer.Serialize(new { type = "action_response", request_id = id, action_id = "1" }));
                break;
            case "duplicate-field":
                Console.WriteLine($"{{\"type\":\"action_response\",\"request_id\":{id},\"action_id\":0,\"action_id\":{choice.id}}}");
                break;
            case "duplicate-response":
                var response = JsonSerializer.Serialize(new Response(id, choice.id));
                Console.WriteLine(response);
                Console.WriteLine(response);
                break;
            case "illegal":
            case "second-round":
            case "reaction":
            case "after-call":
            case "after-riichi":
                Console.WriteLine(JsonSerializer.Serialize(new Response(id, 0)));
                break;
            default:
                throw new ArgumentException(behavior);
        }
        return true;
    }
}
