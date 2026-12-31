using System.Text.Json;

namespace Mahjong.AndroidApp;

// The embedded player sees the same serialized seat-specific messages as a process player.
internal sealed class EmbeddedModule(JsonElement settings) : IPlayerModule
{
    readonly BasicStrategy strategy = new(settings);

    public void Start(SeatConfig config, bool captureErrors = false) { }

    public Choice? Exchange(object message, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var json = JsonSerializer.SerializeToElement(message);
        switch (json.GetProperty("type").GetString())
        {
            case "match_start":
                strategy.Rules = json.GetProperty("rules").Deserialize<RuleOptions>()!;
                return null;
            case "action_request" when message is Request request:
                var choice = strategy.Decide(json.Deserialize<Request>()!);
                return request.legal_actions.Find(a => a.id == choice.id)
                    ?? throw new ModuleFailure("illegal_action", $"Unknown action_id {choice.id}");
            default:
                return null;
        }
    }

    public void Finish(object end) { }
    public void Dispose() { }
}
