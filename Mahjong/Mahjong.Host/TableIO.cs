// GUI snapshots use the same seat filtering as module requests.
public record TableViewer(int Seat, Action<State, string, string[][]?> Show, Action<object, string[]> RoundEnd)
{
    public Action? Drawn { get; init; }
}

public sealed class TableIO(Func<int, object, Choice?> send, Action<object> record, Func<int, bool> substitute)
{
    public TableViewer? Viewer { get; init; }
    internal bool RevealHands { get; init; }
    int requestId;
    int eventId;

    public void Start(object fullState, Func<int, State> view)
    {
        record(fullState);
        for (int seat = 0; seat < 4; seat++)
            send(seat, new { type = "round_start", state = view(seat) });
    }

    public void Broadcast(object message)
    {
        record(message);
        for (int seat = 0; seat < 4; seat++) send(seat, message);
    }

    public void Event(string kind, object payload) =>
        Broadcast(new { type = "event", event_id = ++eventId, event_type = kind, payload });

    public void Draw(int seat, Tile drawn, bool rinshan)
    {
        record(new { type = "draw", seat, drawn, rinshan });
        Viewer?.Drawn?.Invoke();
        eventId++;
        for (int i = 0; i < 4; i++)
            send(i, new { type = "event", event_id = eventId, event_type = "draw",
                payload = new { seat, tile = i == seat ? drawn : null, rinshan } });
    }

    public Choice Ask(int seat, string phase, State state, List<Choice> actions)
    {
        var request = new Request(++requestId, phase, state, actions);
        var choice = send(seat, request) ?? throw new InvalidOperationException("Missing decision");
        record(new { type = "decision", seat, requestId, phase, choice, substitute = substitute(seat) });
        return choice;
    }
}
