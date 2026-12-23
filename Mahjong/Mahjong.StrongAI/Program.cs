using System.Text;
using System.Text.Json;

if (!AppContext.TryGetSwitch("Mahjong.SingleFile", out var embedded) || !embedded)
{
    // Read redirected UTF-8 streams explicitly; consume an optional initial BOM.
    Console.SetIn(new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false), true));
    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
}
var safety = new RiichiSafety();
var rules = RuleOptions.Default;
while (Console.ReadLine() is string line)
{
    using var message = JsonDocument.Parse(line);
    var root = message.RootElement;
    switch (root.GetProperty("type").GetString())
    {
        case "match_start":
            if (root.TryGetProperty("rules", out var options)) rules = options.Deserialize<RuleOptions>()!;
            break;
        case "match_end":
            return;
        case "round_start":
            safety = new RiichiSafety();
            break;
        case "event":
            safety.Observe(root);
            break;
        case "action_request":
            var request = root.Deserialize<Request>()!;
            var choice = request.legal_actions.Find(a => a.action is "tsumo" or "ron")
                ?? (request.legal_actions.Count == 1 ? request.legal_actions[0] : new Strategy(request, safety, rules).Choose());
            Console.WriteLine(JsonSerializer.Serialize(new Response(request.request_id, choice.id)));
            break;
    }
}
