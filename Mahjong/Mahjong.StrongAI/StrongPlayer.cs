using System.Text.Json;

// One player instance per seat, shared by the console process and Android.
sealed class StrongPlayer
{
    RiichiSafety safety = new();
    RuleOptions rules = RuleOptions.Default;

    public Choice? Receive(JsonElement message)
    {
        switch (message.GetProperty("type").GetString())
        {
            case "match_start":
                if (message.TryGetProperty("rules", out var options)) rules = options.Deserialize<RuleOptions>()!;
                break;
            case "round_start":
                safety = new RiichiSafety();
                break;
            case "event":
                safety.Observe(message);
                break;
            case "action_request":
                var request = message.Deserialize<Request>()!;
                return request.legal_actions.Find(a => a.action is "tsumo" or "ron")
                    ?? (request.legal_actions.Count == 1 ? request.legal_actions[0] : new Strategy(request, safety, rules).Choose());
        }
        return null;
    }
}
