using System.Text;
using System.Text.Json;

public static class ReplayCommand
{
    public static int Run(string[] args, TextReader input, TextWriter output, TextWriter error)
    {
        if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] is not ("--summary" or "--step"))
        {
            error.WriteLine("使用方法  Mahjong.Host --replay <牌譜.jsonl> [--summary | --step]");
            return 2;
        }
        try
        {
            var log = ReplayLog.Load(args[0]);
            var view = new ReplayView(args.ElementAtOrDefault(1));
            var frames = view.Build(log);
            output.WriteLine($"牌譜再生  シード {log.Seed}  {log.Ruleset}  " +
                (log.Current ? "再計算一致" : "旧版・記録点で再生"));
            if (args.ElementAtOrDefault(1) == "--step") Navigate(frames, input, output);
            else foreach (var frame in frames) output.WriteLine(frame.Text);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or NotSupportedException)
        {
            error.WriteLine($"牌譜エラー  {ex.Message}");
            return 1;
        }
    }

    static void Navigate(List<ReplayFrame> frames, TextReader input, TextWriter output)
    {
        int position = 0;
        while (position < frames.Count)
        {
            output.WriteLine($"[{position + 1}/{frames.Count}] {frames[position].Text}");
            output.Write("Enter 次へ  B 戻る  N 次局  Q 終了 > ");
            string? key = input.ReadLine()?.Trim().ToLowerInvariant();
            if (key is null or "q") return;
            if (key == "b") position = Math.Max(0, position - 1);
            else if (key == "n")
            {
                int next = frames.FindIndex(position + 1, f => f.RoundStart);
                position = next < 0 ? frames.Count - 1 : next;
            }
            else if (key == "") position++;
        }
    }
}

public record ReplayBoard(State State, string[][] Hands, string RoundTitle, string? LastEvent = null);
public record ReplayFrame(string Text, bool RoundStart = false, ReplayBoard? Board = null, JsonElement? Result = null);

public static class ReplayTimeline
{
    public static IReadOnlyList<ReplayFrame> Build(ReplayLog log) => new ReplayView("--visual").Build(log);
}

internal sealed class ReplayView(string? mode)
{
    readonly List<ReplayFrame> frames = [];
    readonly List<Discard>[] rivers = [[], [], [], []];
    readonly List<TableMeld>[] melds = [[], [], [], []];
    readonly Choice?[] choices = new Choice?[4];
    readonly bool[] substitutes = new bool[4];
    readonly List<string> indicators = [];
    readonly int[] riichi = new int[4];
    readonly Tile?[] drawn = new Tile?[4];
    string[] playerNames = [];
    List<Tile>[] hands = [];
    int[] scores = [25000, 25000, 25000, 25000];
    int pot;
    int round;
    int remaining;
    int sourceSeat;
    int turnSeat, honba;
    WaremeInfo wareme = new();
    string title = "";
    int line;
    CountedYakuman countedMode;

    public List<ReplayFrame> Build(ReplayLog log)
    {
        countedMode = log.CountedMode;
        if (mode == "--visual") playerNames = ReplayCatalog.PlayerNames(log.Rows[0]);
        foreach (var row in log.Rows)
        {
            line++;
            try { Read(row); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or JsonException or
                KeyNotFoundException or ArgumentException or IndexOutOfRangeException or FormatException or OverflowException)
            {
                throw new InvalidDataException($"{line}行目の記録が不正です。{ex.Message}", ex);
            }
        }
        return frames;
    }

    string Seat(int seat) => $"{(mode == "--visual" ? playerNames[seat] : $"席{seat}")}({"東南西北"[(seat - round % 4 + 4) % 4]})" +
        (substitutes[seat] ? " 代行" : "");
    string ScoreLine() => $"点数 {string.Join(" / ", scores)}  供託{pot}本";
    static string ActionName(string action) => action switch
    {
        "chi" => "チー", "pon" => "ポン", "ankan" => "暗槓", "daiminkan" => "大明槓", "kakan" => "加槓",
        _ => throw new InvalidDataException("不明な副露です。")
    };

    string Board()
    {
        var lines = new StringBuilder();
        for (int seat = 0; seat < hands.Length; seat++)
        {
            var codes = hands[seat].Select(t => t.code).OrderBy(Tiles.Index);
            lines.Append($"  {Seat(seat)}  {string.Join(" ", codes)}");
            foreach (var set in melds[seat]) lines.Append($"  {ActionName(set.action)}[{string.Join(" ", set.tiles)}]");
            if (rivers[seat].Count != 0) lines.Append($"  河 {string.Join(" ", rivers[seat].Select(d => d.code + (d.riichi ? "*" : "") + (d.called ? "×" : "")))}");
            lines.AppendLine();
        }
        return lines.ToString().TrimEnd();
    }

    void Add(string text, bool summary = false, bool start = false, JsonElement? result = null, string? lastEvent = null)
    {
        if (!summary && mode == "--summary") return;
        if (mode == "--step" && hands.Length > 0)
        {
            string dora = string.Join(" ", indicators.Select(c => $"{c}→{Tiles.Dora(c)}"));
            text = $"{title}  {ScoreLine()}  残り{remaining}枚  表示牌→ドラ {dora}\n{text}\n{Board()}";
        }
        ReplayBoard? board = mode == "--visual" && hands.Length > 0 ? Snapshot(lastEvent) : null;
        frames.Add(new ReplayFrame(text, start, board, mode == "--visual" ? result : null));
    }

    ReplayBoard Snapshot(string? lastEvent)
    {
        var players = Enumerable.Range(0, 4).Select(i => new Player(i, scores[i], riichi[i] > 0, hands[i].Count,
            [.. rivers[i]], [.. melds[i]], riichi[i], false, false)).ToArray();
        var own = new Own(0, hands[0].Where(t => t.id != drawn[0]?.id).ToArray(), drawn[0], new Furiten(false, false, false));
        var state = new State(new { wind = new[] { "east", "south", "west" }[round / 4], number = round % 4 + 1,
            dealer_seat = round % 4, honba, riichi_sticks = pot }, turnSeat, players, own,
            new { live_tiles_remaining = remaining }, new { indicators = indicators.ToArray() }, [], null) { wareme = wareme };
        return new ReplayBoard(state, hands.Select(h => h.OrderBy(t => Tiles.Index(t.code)).Select(t => t.code).ToArray()).ToArray(), title, lastEvent);
    }

    void Read(JsonElement row)
    {
        switch (row.GetProperty("type").GetString())
        {
            case "header": break;
            case "round_start":
                round = row.GetProperty("round").GetInt32();
                honba = row.GetProperty("honba").GetInt32();
                turnSeat = round % 4;
                remaining = 70;
                title = $"{"東南西"[round / 4]}{round % 4 + 1}局 {row.GetProperty("honba")}本場";
                wareme = row.TryGetProperty("wareme", out var w) ? w.Deserialize<WaremeInfo>()! : new();
                if (wareme.enabled) title += "　" + ScoreText.WaremeLabel(wareme);
                scores = row.GetProperty("scores").Deserialize<int[]>()!;
                pot = row.GetProperty("pot").GetInt32();
                hands = row.GetProperty("hands").Deserialize<List<Tile>[]>()!;
                indicators.Clear();
                indicators.Add(row.GetProperty("wall")[130].GetString()!);
                Array.Clear(choices, 0, choices.Length);
                Array.Clear(riichi, 0, riichi.Length);
                Array.Clear(drawn, 0, drawn.Length);
                foreach (var river in rivers) river.Clear();
                foreach (var sets in melds) sets.Clear();
                Add(mode is "--step" or "--visual" ? "配牌" : $"\n{title}  {ScoreLine()}  表示牌 {indicators[0]} → ドラ {Tiles.Dora(indicators[0])}\n{Board()}",
                    start: true);
                break;
            case "draw":
                int seat = row.GetProperty("seat").GetInt32();
                var tile = row.GetProperty("drawn").Deserialize<Tile>()!;
                hands[seat].Add(tile);
                turnSeat = seat;
                drawn[seat] = tile;
                bool rinshan = row.TryGetProperty("rinshan", out var flag) && flag.GetBoolean();
                if (!rinshan) remaining--;
                Add($"{Seat(seat)}  {(rinshan ? "嶺上ツモ" : "ツモ")} {tile.code}");
                break;
            case "decision":
                int actor = row.GetProperty("seat").GetInt32();
                substitutes[actor] = row.GetProperty("substitute").GetBoolean();
                choices[actor] = row.GetProperty("choice").Deserialize<Choice>() ?? throw new InvalidDataException("選択がありません。");
                if (choices[actor]!.action == "pass") Add($"{Seat(actor)}  見送り");
                if (choices[actor]!.action == "ron") Add($"{Seat(actor)}  ロン宣言");
                break;
            case "event":
                Event(row.GetProperty("event_type").GetString()!, row.GetProperty("payload"));
                break;
            case "fault":
                Add($"障害  {Reason(row)}", summary: true);
                break;
            case "round_end":
                RoundEnd(row);
                break;
            case "match_end":
                if (row.GetProperty("status").GetString() == "aborted")
                {
                    Add($"対局中断  {title}  {ScoreLine()}  {Reason(row)}", summary: true, result: row);
                    break;
                }
                hands = [];
                var results = row.GetProperty("results").Deserialize<Standing[]>()!;
                string sticks = pot > 0 ? $"  残供託{pot}本を席{results[0].seat}へ" : "";
                Add($"最終順位{sticks}\n" + string.Join("\n", results.Select(r =>
                    $"  {r.rank}位  {(mode == "--visual" ? playerNames[r.seat] : $"席{r.seat}")}  {r.score}点  {r.points:+0.0;-0.0;0.0}")), summary: true, result: row);
                break;
        }
    }

    static string Reason(JsonElement row) => new((row.GetProperty("reason").GetString() ?? "")
        .Where(c => !char.IsControl(c)).ToArray());

    string Remove(int seat, int id)
    {
        var tile = hands[seat].SingleOrDefault(t => t.id == id) ?? throw new InvalidDataException("手牌にない牌IDです。");
        hands[seat].Remove(tile);
        return tile.code;
    }

    void Event(string tag, JsonElement payload)
    {
        if (tag == "dora")
        {
            remaining--;
            indicators.Add(payload.GetProperty("indicator").GetString()!);
            Add($"槓ドラ表示 {indicators[indicators.Count - 1]} → {Tiles.Dora(indicators[indicators.Count - 1])}");
            return;
        }
        int seat = payload.GetProperty("seat").GetInt32();
        switch (tag)
        {
            case "discard":
                sourceSeat = seat;
                var discard = payload.GetProperty("discard").Deserialize<Discard>() ?? throw new InvalidDataException("打牌がありません。");
                if (choices[seat] is not { tile_id: int id } answer || Remove(seat, id) != discard.code ||
                    answer.tsumogiri != discard.tsumogiri || answer.action != (discard.riichi ? "riichi" : "discard"))
                    throw new InvalidDataException("打牌と選択が一致しません。");
                rivers[seat].Add(discard);
                drawn[seat] = null;
                turnSeat = seat;
                Add($"{Seat(seat)}  {(discard.riichi ? "立直宣言 " : "")}{(discard.tsumogiri ? "ツモ切り" : "手出し")} {discard.code}", lastEvent: "discard");
                break;
            case "riichi":
                scores = payload.GetProperty("scores").Deserialize<int[]>()!;
                pot = payload.GetProperty("pot").GetInt32();
                bool first = payload.TryGetProperty("level", out var level) && level.GetInt32() == 2;
                riichi[seat] = first ? 2 : 1;
                Add($"{Seat(seat)}  {(first ? "両立直" : "立直")}成立  {ScoreLine()}");
                break;
            case "kan_declared":
                sourceSeat = seat;
                turnSeat = seat;
                Add($"{Seat(seat)}  {ActionName(payload.GetProperty("action").GetString()!)}宣言 {payload.GetProperty("tile")}");
                break;
            case "meld":
                CommitMeld(seat, payload);
                break;
            case "penalty":
                substitutes[seat] = true;
                scores = payload.GetProperty("scores").Deserialize<int[]>()!;
                Add($"罰点  席{seat} −9000点  他家各+3000点  {ScoreLine()}", summary: true);
                break;
            default: throw new InvalidDataException("不明なイベントです。");
        }
    }

    void CommitMeld(int seat, JsonElement payload)
    {
        var meld = payload.GetProperty("meld").Deserialize<TableMeld>() ?? throw new InvalidDataException("副露がありません。");
        int index = payload.GetProperty("meld_index").GetInt32();
        if (choices[seat] is not { tile_ids: { } ids } choice || choice.action != meld.action)
            throw new InvalidDataException("副露と選択が一致しません。");
        var used = ids.Select(id => Remove(seat, id)).ToArray();
        string source = "";
        if (meld.action == "kakan")
        {
            var pon = melds[seat][index];
            if (pon.action != "pon") throw new InvalidDataException("元のポンがありません。");
            melds[seat][index] = pon with { action = "kakan", tiles = [.. pon.tiles, .. used] };
        }
        else
        {
            if (meld.from_seat is int from && meld.discard_index is int discardIndex)
            {
                var river = rivers[from];
                string called = river[discardIndex].code;
                used = [.. used, called];
                river[discardIndex] = river[discardIndex] with { called = true };
                source = $"  席{from}から {called}";
            }
            if (index != melds[seat].Count) throw new InvalidDataException("副露の位置が不正です。");
            melds[seat].Add(meld with { tiles = used });
        }
        var actual = melds[seat][index];
        if (!CallRules.PublicMeld(actual).tiles.SequenceEqual(meld.tiles))
            throw new InvalidDataException("副露牌が一致しません。");
        turnSeat = seat;
        drawn[seat] = null;
        Add($"{Seat(seat)}  {ActionName(actual.action)} [{string.Join(" ", actual.tiles)}]{source}");
    }

    void RoundEnd(JsonElement row)
    {
        scores = row.GetProperty("scores").Deserialize<int[]>()!;
        pot = row.GetProperty("pot").GetInt32();
        var details = row.GetProperty("details");
        var reason = row.GetProperty("reason").GetString();
        var label = Round.Label(reason, details.GetArrayLength());
        if (reason == "ron") label += $"  放銃 {Seat(sourceSeat)}";
        var delta = row.GetProperty("delta").Deserialize<int[]>()!;
        var text = new StringBuilder($"{title}  {label}  {ScoreLine()}");
        text.Append($"  局収支 {string.Join(" / ", delta.Select(n => n.ToString("+0;-0;0")))}");
        foreach (var win in details.EnumerateArray())
        {
            int winner = win.GetProperty("winner").GetInt32();
            string value = ScoreText.Value(win, countedMode);
            text.Append($"\n  {Seat(winner)}  和了牌 {win.GetProperty("last")}  {value}");
            if (win.TryGetProperty("yaku", out _)) text.Append("  " + ScoreText.Yaku(win));
            if (win.TryGetProperty("payments", out var payments))
                text.Append($"  {payments.EnumerateArray().Sum(p => p.GetInt32())}点");
            if (win.TryGetProperty("riichi_sticks", out var sticks) && sticks.GetInt32() > 0)
                text.Append($"  供託受取{sticks}本");
            if (win.TryGetProperty("ura_indicators", out var ura) && ura.GetArrayLength() > 0)
                text.Append("  裏表示 " + string.Join(" ", ura.EnumerateArray()));
            else if (win.TryGetProperty("ura", out var first) && first.ValueKind == JsonValueKind.String)
                text.Append($"  裏表示 {first}");
        }
        if (row.TryGetProperty("breakdown", out var breakdown))
            foreach (var part in breakdown.Deserialize<PaymentDetail[]>()!)
            {
                int pool = details.EnumerateArray().Where(d => d.GetProperty("winner").GetInt32() == part.winner)
                    .Sum(d => d.GetProperty("riichi_sticks").GetInt32());
                text.Append($"\n  {Seat(part.winner)}　{ScoreText.Breakdown(part, pool)}　{ScoreText.Payers(part, Seat)}");
            }
        if (row.TryGetProperty("tenpai", out var ready) && ready.GetArrayLength() > 0)
            text.Append("  聴牌 " + string.Join(" ", ready.EnumerateArray().Select(s => Seat(s.GetInt32()))));
        if (row.TryGetProperty("nagashi", out var nagashi))
            foreach (var entry in nagashi.EnumerateArray()) text.Append($"  成立 {Seat(entry.GetProperty("seat").GetInt32())}");
        Add(text.ToString(), summary: true, result: row);
    }
}
