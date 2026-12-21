using System.Text.Json;

// Receives the same seat-specific messages as a module, never the full wall or replay.
public sealed class HumanPlayer(int seat, TextReader input, TextWriter output, CountedYakuman countedMode = CountedYakuman.Off)
{
    static string Name(string code)
    {
        if (code[1] == 'z') return "東南西北白發中"[code[0] - '1'].ToString();
        string rank = code[0] == '0' ? "赤5" : code.Substring(0, 1);
        return rank + "萬筒索"["mps".IndexOf(code[1])];
    }

    static string Show(IEnumerable<string> codes) => string.Join(" ", codes.Select(Name));
    static string Hand(IEnumerable<Tile> tiles) => Show(tiles.Select(t => t.code).OrderBy(Tiles.Index));
    static string Call(string action) => action switch
    {
        "chi" => "チー", "pon" => "ポン", "daiminkan" => "大明槓", "ankan" => "暗槓", "kakan" => "加槓",
        _ => throw new InvalidDataException("不明な副露です。")
    };

    static string MeldText(TableMeld m) => $"{Call(m.action)}[{Show(m.tiles)}]";
    string Who(int actor) => actor == seat ? $"席{actor}(あなた)" : $"席{actor}";

    public Choice? Exchange(object message)
    {
        if (message is Request request) return Ask(request);
        var data = JsonSerializer.SerializeToElement(message);
        switch (data.GetProperty("type").GetString())
        {
            case "round_start":
                var state = data.GetProperty("state").Deserialize<State>()!;
                output.WriteLine();
                if (state.wareme.enabled) output.WriteLine(ScoreText.WaremeLabel(state.wareme));
                if (state.turn_seat != seat) Board(state, "配牌");
                break;
            case "event":
                Event(data.GetProperty("event_type").GetString()!, data.GetProperty("payload"));
                break;
            case "round_end":
                if (data.TryGetProperty("breakdown", out var breakdown))
                    foreach (var part in breakdown.Deserialize<PaymentDetail[]>()!)
                    {
                        int sticks = data.GetProperty("details").EnumerateArray().Where(d => d.GetProperty("winner").GetInt32() == part.winner)
                            .Sum(d => d.GetProperty("riichi_sticks").GetInt32());
                        output.WriteLine($"{Who(part.winner)}　{ScoreText.Breakdown(part, sticks)}　{ScoreText.Payers(part, Who)}");
                    }
                foreach (var win in data.GetProperty("details").EnumerateArray())
                {
                    string method = data.GetProperty("reason").GetString() == "ron" ? "ロン" : "ツモ";
                    string yaku = ScoreText.Yaku(win);
                    string value = ScoreText.Value(win, countedMode);
                    int points = win.GetProperty("payments").EnumerateArray().Sum(p => p.GetInt32());
                    output.WriteLine($"{Who(win.GetProperty("winner").GetInt32())}  {method} {Name(win.GetProperty("last").GetString()!)}  {yaku}  {value}  {points}点");
                    var melds = win.GetProperty("melds").Deserialize<TableMeld[]>()!;
                    output.WriteLine($"和了手牌  {Hand(win.GetProperty("hand").Deserialize<Tile[]>()!)}  {string.Join(" ", melds.Select(MeldText))}");
                    var ura = win.GetProperty("ura_indicators").Deserialize<string[]>()!;
                    if (ura.Length > 0) output.WriteLine($"裏表示 {Show(ura)}  裏ドラ {Show(ura.Select(Tiles.Dora))}");
                }
                foreach (var entry in data.GetProperty("nagashi").EnumerateArray())
                    output.WriteLine($"{Who(entry.GetProperty("seat").GetInt32())}  流し満貫");
                foreach (var player in data.GetProperty("revealed").EnumerateArray())
                    output.WriteLine($"{Who(player.GetProperty("seat").GetInt32())}  公開手牌 {Show(player.GetProperty("tiles").Deserialize<string[]>()!)}");
                output.WriteLine("局収支  " + string.Join("  ", data.GetProperty("delta").EnumerateArray()
                    .Select((n, s) => $"{Who(s)} {n.GetInt32():+0;-0;0}")));
                break;
        }
        return null;
    }

    void Event(string kind, JsonElement payload)
    {
        if (kind == "draw") return; // The player's own draw appears at the decision prompt.
        if (kind == "dora")
        {
            output.WriteLine($"槓ドラ表示 {Name(payload.GetProperty("indicator").GetString()!)} → {Name(payload.GetProperty("tile").GetString()!)}");
            return;
        }
        string actor = Who(payload.GetProperty("seat").GetInt32());
        switch (kind)
        {
            case "discard":
                var d = payload.GetProperty("discard").Deserialize<Discard>()!;
                output.WriteLine($"{actor}  {(d.riichi ? "立直宣言 " : "")}{(d.tsumogiri ? "ツモ切り" : "手出し")} {Name(d.code)}");
                break;
            case "riichi": output.WriteLine($"{actor}  立直成立"); break;
            case "kan_declared":
                output.WriteLine($"{actor}  {Call(payload.GetProperty("action").GetString()!)}宣言 {Name(payload.GetProperty("tile").GetString()!)}");
                break;
            case "meld": output.WriteLine($"{actor}  {MeldText(payload.GetProperty("meld").Deserialize<TableMeld>()!)}"); break;
            case "penalty": output.WriteLine($"{actor}  罰点 −9000点  他家各+3000点"); break;
        }
    }

    void Board(State state, string label)
    {
        if (state.self.seat != seat) throw new InvalidDataException("人間席の情報が一致しません。");
        var round = JsonSerializer.SerializeToElement(state.round);
        var wall = JsonSerializer.SerializeToElement(state.wall);
        var dora = JsonSerializer.SerializeToElement(state.dora);
        string wind = round.GetProperty("wind").GetString() switch { "east" => "東", "south" => "南", _ => "西" };
        int dealer = round.GetProperty("dealer_seat").GetInt32();
        output.WriteLine($"── {wind}{round.GetProperty("number")}局 {round.GetProperty("honba")}本場  供託{round.GetProperty("riichi_sticks")}本  残り{wall.GetProperty("live_tiles_remaining")}枚 ──");
        output.WriteLine($"表示牌 {Show(dora.GetProperty("indicators").Deserialize<string[]>()!)}  ドラ {Show(dora.GetProperty("tiles").Deserialize<string[]>()!)}");
        foreach (var p in state.players)
        {
            char direction = "東南西北"[(p.seat - dealer + 4) % 4];
            string ready = p.riichi_pending ? " 立直宣言中" : p.riichi_level == 2 ? " 両立直" : p.riichi ? " 立直" : "";
            string river = string.Join(" ", p.river.Select(d => Name(d.code) + (d.riichi ? "*" : "") + (d.called ? "×" : "")));
            string sets = p.melds.Length == 0 ? "" : "  " + string.Join(" ", p.melds.Select(MeldText));
            output.WriteLine($"{direction} {Who(p.seat)} {p.score}点{ready}{sets}  河 {(river.Length == 0 ? "―" : river)}");
        }
        string draw = state.self.drawn_tile is Tile t ? $"  {(state.rinshan ? "嶺上ツモ" : "ツモ")} {Name(t.code)}" : "";
        output.WriteLine($"{label}  {Hand(state.self.hand)}{draw}");
        var f = state.self.furiten;
        if (f.active)
            output.WriteLine("フリテン" + (f.discard ? " 自分の捨牌" : "") + (f.temporary ? " 同巡内" : "") + (f.riichi ? " 立直後の見逃し" : ""));
    }

    Choice Ask(Request request)
    {
        var state = request.state;
        Board(state, "手牌");
        if (state.target != null)
        {
            string source = state.pending_kan == null ? "捨牌" : Call(state.pending_kan) + "宣言（槍槓）";
            output.WriteLine($"{Who(state.turn_seat)}の{source}  {Name(state.target)}");
        }
        if (request.phase == "after_call") output.WriteLine("鳴き後の打牌");
        var tiles = state.self.hand.ToDictionary(t => t.id, t => t.code);
        if (state.self.drawn_tile is Tile draw) tiles.Add(draw.id, draw.code);
        string Describe(Choice choice) => choice.action switch
        {
            "discard" or "riichi" => (choice.action == "riichi" ? "立直 " : "") +
                (choice.tsumogiri ? "ツモ切り " : "打 ") + Name(tiles[choice.tile_id!.Value]),
            "tsumo" => "ツモ和了", "ron" => "ロン", "pass" => "見送り", "kyuushu_kyuuhai" => "九種九牌",
            _ => $"{Call(choice.action)} [{Show(choice.tile_ids!.Select(id => tiles[id]))}]"
        };
        foreach (var group in request.legal_actions.Chunk(3))
            output.WriteLine(string.Join("   ", group.Select(a => $"{a.id,2}. {Describe(a)}")));
        while (true)
        {
            output.Write("行動番号（Qで対局中断）> ");
            output.Flush();
            string? line = input.ReadLine()?.Trim();
            if (line == null || line.Equals("q", StringComparison.OrdinalIgnoreCase))
                throw new OperationCanceledException(line == null ? "人間席の入力終了により対局を中断しました。" : "人間席が対局を中断しました。");
            if (int.TryParse(line, out int id) && request.legal_actions.Find(a => a.id == id) is Choice chosen)
                return chosen;
            output.WriteLine("表示されている番号を入力してください。");
        }
    }
}
