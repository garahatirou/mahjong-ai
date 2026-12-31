using System.Text.Json;
using System.Text;
#if !MAHJONG_EMBEDDED
if (!AppContext.TryGetSwitch("Mahjong.SingleFile", out var embedded) || !embedded)
{
    // Read redirected UTF-8 streams explicitly; consume an optional initial BOM.
    Console.SetIn(new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false), true));
    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
}
var settings = JsonDocument.Parse(File.ReadAllText(args[1])).RootElement.GetProperty("strategy");
var strategy = new BasicStrategy(settings);
while (Console.ReadLine() is string line)
{
    using var message = JsonDocument.Parse(line);
    var kind = message.RootElement.GetProperty("type").GetString();
    if (kind == "match_start" && message.RootElement.TryGetProperty("rules", out var optionsJson))
        strategy.Rules = optionsJson.Deserialize<RuleOptions>()!;
    if (kind == "match_end") break;
    if (kind != "action_request") continue;
    var request = JsonSerializer.Deserialize<Request>(line)!;
    var choice = strategy.Decide(request);
    Console.WriteLine(JsonSerializer.Serialize(new Response(request.request_id, choice.id)));
}
#endif

// One strategy instance per seat; transport is supplied by the caller.
public sealed class BasicStrategy(JsonElement settings)
{
    public RuleOptions Rules { get; set; } = RuleOptions.Default;

    public Choice Decide(Request request)
    {
        var options = request.legal_actions;
        return options.FirstOrDefault(c => c.action is "ron" or "tsumo")
            ?? (options.Count == 1 ? options[0] : Choose(request));
    }

    Choice Choose(Request request)
    {
        var state = request.state;
        var hand = state.self.hand.ToList();
        if (state.self.drawn_tile is Tile drawn) hand.Add(drawn);
        var declared = state.players[state.self.seat].melds;
        var actions = request.legal_actions;
        bool kanEnabled = settings.GetProperty("kan_enabled").GetBoolean();
        var pass = actions.FirstOrDefault(a => a.action == "pass");
        if (pass != null)
        {
            if (!settings.GetProperty("call_enabled").GetBoolean()) return pass;
            return ChooseCall(state, hand, declared, actions, pass, kanEnabled);
        }

        int fixedSets = declared.Length;
        var counts = Tiles.Counts(hand.Select(t => t.code));
        var abort = actions.Find(a => a.action == "kyuushu_kyuuhai");
        if (abort != null && Tiles.Shanten(counts) >= 3) return abort;
        if (kanEnabled)
        {
            foreach (var kan in actions.Where(a => a.action is "ankan" or "kakan"))
            {
                var remaining = hand.Where(t => !kan.tile_ids!.Contains(t.id));
                int distance = Tiles.Shanten(Tiles.Counts(remaining.Select(t => t.code)), fixedSets + (kan.action == "ankan" ? 1 : 0));
                if (distance <= Tiles.Shanten(counts, fixedSets)) return kan;
            }
        }
        var preferred = actions.Any(c => c.action == "riichi") && settings.GetProperty("riichi_enabled").GetBoolean() ? "riichi" : "discard";
        var candidates = actions.Where(c => c.action == preferred).DistinctBy(c => hand.Single(t => t.id == c.tile_id).code);
        var dora = ((JsonElement)state.dora).GetProperty("tiles").EnumerateArray().Select(t => t.GetString()).ToArray();
        return candidates.MaxBy(c =>
        {
            var code = hand.Single(t => t.id == c.tile_id).code;
            int i = Tiles.Index(code);
            counts[i]--;
            int distance = Tiles.Shanten(counts, fixedSets);
            int outs = Tiles.Improvements(counts, distance, fixedSets).Sum(j => state.unseen_tile_counts[Tiles.Codes[j]]);
            counts[i]++;
            int bonus = (code[0] == '0' ? 1 : 0) + dora.Count(d => Tiles.Codes[i] == d);
            int safe = state.players.Where(p => p.seat != state.self.seat && p.riichi && p.river.Any(r => Tiles.Index(r.code) == i))
                .Sum(p => state.wareme.Factor(state.self.seat, p.seat));
            return -distance * settings.GetProperty("shanten_weight").GetInt32()
                + outs / 34.0 * settings.GetProperty("effective_tiles_weight").GetInt32()
                - bonus * settings.GetProperty("score_weight").GetInt32() * state.wareme.ExpectedRon(state.self.seat)
                + safe * settings.GetProperty("defense_weight").GetInt32();
        })!;
    }

    Choice ChooseCall(State state, List<Tile> hand, TableMeld[] declared,
        List<Choice> actions, Choice pass, bool kanEnabled)
    {
        var round = (JsonElement)state.round;
        int dealer = round.GetProperty("dealer_seat").GetInt32();
        int seatWind = 27 + (state.self.seat - dealer + 4) % 4;
        int roundWind = round.GetProperty("wind").GetString() switch { "east" => 27, "south" => 28, _ => 29 };
        bool Value(int i) => i >= 31 || i == seatWind || i == roundWind;
        bool Simple(string code) => !Tiles.IsOutside(Tiles.Index(code));
        int target = Tiles.Index(state.target!);
        var counts = Tiles.Counts(hand.Select(t => t.code));
        int current = Tiles.Shanten(counts, declared.Length);
        bool hasValue = declared.Any(m => Value(Tiles.Index(m.tiles[0]))) ||
            Enumerable.Range(27, 7).Any(i => Value(i) && counts[i] >= 3);
        var best = pass;
        int bestScore = 0;
        foreach (var call in actions.Where(a => a.action is "chi" or "pon" or "daiminkan"))
        {
            bool kan = call.action == "daiminkan";
            if (kan && !kanEnabled) continue;
            var used = hand.Where(t => call.tile_ids!.Contains(t.id)).ToArray();
            var keep = hand.Except(used).ToList();
            bool value = Value(target) || hasValue;
            bool simple = Rules.open_tanyao && Simple(state.target!) && declared.SelectMany(m => m.tiles).All(Simple) &&
                used.All(t => Simple(t.code)) && keep.Count(t => !Simple(t.code)) <= (kan ? 0 : 1);
            if (!value && !simple) continue;
            int distance;
            if (kan) distance = Tiles.Shanten(Tiles.Counts(keep.Select(t => t.code)), declared.Length + 1);
            else
            {
                distance = keep.Where(t => !call.forbidden!.Contains(Tiles.Codes[Tiles.Index(t.code)]))
                    .Min(discard => Tiles.Shanten(Tiles.Counts(keep.Where(t => t != discard).Select(t => t.code)), declared.Length + 1));
            }
            if (distance > current || distance == current && !kan && !Value(target)) continue;
            int score = (current - distance) * 10 + (kan ? 3 : 0) + (value ? 2 : 1);
            if (score <= bestScore) continue;
            bestScore = score;
            best = call;
        }
        return best;
    }
}
