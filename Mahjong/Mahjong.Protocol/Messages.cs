public record Tile(int id, string code);
public record Choice(int id, string action, int? tile_id = null, bool tsumogiri = false,
    int[]? tile_ids = null, int? meld_index = null, int? discard_index = null, string[]? forbidden = null);
public record Discard(string code, bool tsumogiri, bool riichi, bool called = false);
public record TableMeld(string action, string[] tiles, int? from_seat = null, int? discard_index = null);
public record Player(int seat, int score, bool riichi, int concealed_count, List<Discard> river, TableMeld[] melds,
    int riichi_level, bool riichi_pending, bool ippatsu);
public record Furiten(bool discard, bool temporary, bool riichi)
{
    public bool active => discard || temporary || riichi;
}
public record Own(int seat, Tile[] hand, Tile? drawn_tile, Furiten furiten);
public record WaremeInfo(bool enabled = false, int? seat = null, int multiplier = 1, string method = "dice",
    int[]? dice = null, bool apply_honba = false, bool apply_nagashi = false, bool apply_noten = false,
    bool big = false)
{
    public int Factor(int payer, int winner) => enabled && (seat == payer || seat == winner) ? multiplier : 1;
    public double ExpectedRon(int winner) => !enabled ? 1 : winner == seat ? multiplier : (multiplier + 2) / 3.0;
}

public record State(object round, int turn_seat, Player[] players, Own self, object wall, object dora,
    Dictionary<string, int> unseen_tile_counts, string? target, string? pending_kan = null, bool rinshan = false)
{
    public WaremeInfo wareme { get; init; } = new();
}
public record Request(int request_id, string phase, State state, List<Choice> legal_actions, string type = "action_request");
public record Response(int request_id, int action_id, string type = "action_response");
