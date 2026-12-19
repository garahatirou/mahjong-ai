using System.Text.Json;

// Assign only the tiles needed for a scenario, then fill from one real 136-tile wall.
sealed class Scenario
{
    readonly Dictionary<int, string> assigned = [];
    public readonly List<Request> Requests = [];
    readonly List<JsonElement> events = [];
    public JsonElement End { get; private set; }

    public Scenario Hand(int seat, string codes)
    {
        int index = seat;
        foreach (var code in codes.Split(' '))
        {
            assigned.Add(index, code);
            index += 4;
        }
        return this;
    }

    public Scenario At(int index, string code)
    {
        assigned.Add(index, code);
        return this;
    }

    public IEnumerable<JsonElement> Events(string type) =>
        events.Where(e => e.GetProperty("event_type").GetString() == type).Select(e => e.GetProperty("payload"));

    public bool HasYaku(string name) => End.GetProperty("details").EnumerateArray()
        .Any(d => d.GetProperty("yaku").EnumerateArray().Any(y => y.GetProperty("name").GetString() == name));

    public string Reason => End.GetProperty("reason").GetString()!;
    public int[] Scores { get; init; } = [25000, 25000, 25000, 25000];
    public RuleOptions Rules { get; init; } = RuleOptions.Legacy;
    public int InitialPot { get; init; }
    public int Honba { get; init; }
    public (bool dealer, bool draw, bool canStop) Outcome { get; private set; }

    public Round Game { get; private set; } = null!;

    public void Play(Func<Request, string?> choose)
    {
        var unused = Tiles.Wall(new Random(89), Rules.red_fives).ToList();
        foreach (string code in assigned.Values) Check(unused.Remove(code), "impossible fixture " + code);
        var wall = new string[136];
        int position = 0;
        for (int i = 0; i < wall.Length; i++)
            wall[i] = assigned.TryGetValue(i, out var tile) ? tile : unused[position++];
        var io = new TableIO(Send, Record, _ => false);
        var round = Game = new Round(0, Honba, InitialPot, Scores, wall, io, Rules);
        Outcome = round.Play();
        Check(Scores.Sum() + round.Pot * 1000 == 100000, "point conservation");

        Choice? Send(int seat, object msg)
        {
            if (msg is not Request request)
            {
                var data = JsonSerializer.SerializeToElement(msg);
                if (data.GetProperty("type").GetString() == "round_start")
                {
                    var info = data.GetProperty("state").GetProperty("wareme");
                    Check(info.GetProperty("enabled").GetBoolean() == (Rules.wareme.mode != WaremeMode.Off)
                        && !info.TryGetProperty("seed", out _), "public wareme at deal");
                }
                if (data.TryGetProperty("event_type", out var tag) && tag.GetString() == "draw")
                {
                    var payload = data.GetProperty("payload");
                    bool privateDraw = payload.GetProperty("tile").ValueKind != JsonValueKind.Null;
                    Check(privateDraw == (seat == payload.GetProperty("seat").GetInt32()), "hidden draw");
                }
                return null;
            }
            Requests.Add(request);
            var state = request.state;
            Check(state.self.seat == seat && state.unseen_tile_counts.Values.All(n => n is >= 0 and <= 4), "seat visibility");
            var json = JsonSerializer.SerializeToElement(state);
            Check(json.GetProperty("self").GetProperty("furiten").GetProperty("active").GetBoolean() == state.self.furiten.active &&
                json.GetProperty("players").EnumerateArray().All(p => !p.TryGetProperty("furiten", out _) &&
                    !p.TryGetProperty("hand", out _)), "furiten and hand only on self");
            Check(state.players.All(p => p.riichi == (p.riichi_level > 0)), "riichi flag");
            Check(state.players.All(p => !p.ippatsu || p.riichi), "ippatsu requires riichi");
            var options = request.legal_actions;
            Check(options.Select(a => a.id).Distinct().Count() == options.Count, "unique ids");
            string? wanted = choose(request);
            if (wanted == "riichi") return options.Single(a => a.action == wanted && a.tsumogiri);
            if (wanted != null) return options.FirstOrDefault(a => a.action == wanted) ??
                throw new Exception($"Missing {wanted} at {request.request_id}");
            return options.Find(a => a.action == "pass" || a.action == "discard" && a.tsumogiri)
                ?? options.First(a => a.action == "discard");
        }

        void Record(object msg)
        {
            var data = JsonSerializer.SerializeToElement(msg);
            if (data.TryGetProperty("event_type", out _)) events.Add(data);
            if (data.GetProperty("type").GetString() == "round_end") End = data;
        }
    }

    public static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
    }

    public static bool Offers(Request r, string action) => r.legal_actions.Any(a => a.action == action);
}
