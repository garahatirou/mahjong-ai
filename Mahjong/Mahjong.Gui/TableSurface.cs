using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Mahjong.Gui;

enum PlaySpeed { Standard, Medium, Fast }

sealed partial class TableSurface
{
    internal sealed record Hit(string Key, Rect Bounds, Action Invoke);
    internal IReadOnlyList<Hit> ControlsOnScreen => hits;
    readonly List<Hit> hits = [];
    string? hover, pressed, selectedMode;
    int? selected;
    Request? request;
    State? state;
    string[][]? visibleHands;
    Action<Choice>? choose;
    string eventName = "", notice = "";
    bool spectator, finished;
    internal PlaySpeed Speed { get; set; }
    IReadOnlyDictionary<int, string>? names;
    JsonElement? result;
    internal JsonElement? RoundResult => result;
    MatchResult? final;
    string? path, error;
    Action? proceed;
    public Action Interrupt { get; set; } = () => { };
    public Action Restart { get; set; } = () => { };
    public Action<PlaySpeed> SpeedChanged { get; set; } = _ => { };

    public void Begin(bool watching, IReadOnlyDictionary<int, string>? playerNames = null)
    {
        names = playerNames;
        spectator = watching;
        state = null;
        visibleHands = null;
        StopAutoAdvance();
        final = null;
        result = null;
        path = error = null;
        notice = "";
        finished = false;
        ResetInput();
    }

    void ResetInput()
    {
        hits.Clear();
        selected = null;
        selectedMode = hover = pressed = null;
        choose = null;
        request = null;
        Cursor = Cursors.Arrow;
        InvalidateVisual();
    }

    public void Update(State snapshot, string kind, string[][]? hands = null)
    {
        visibleHands = spectator ? hands : null;
        state = snapshot;
        eventName = kind;
        result = null;
        ResetInput();
    }

    public void Prompt(Request r, Action<Choice> submit)
    {
        Update(r.state, r.phase);
        request = r;
        choose = submit;
    }

    internal string[] ResultIndicators { get; private set; } = [];
    internal string[] ResultUra { get; private set; } = [];

    public void Settle(JsonElement summary, string[] indicators, Action next)
    {
        ResetInput();
        result = summary;
        ResultIndicators = indicators;
        // All winners share the same wall. Only riichi winners disclose ura.
        ResultUra = summary.GetProperty("details").EnumerateArray()
            .Select(win => win.GetProperty("ura_indicators"))
            .FirstOrDefault(row => row.GetArrayLength() > 0) is { ValueKind: JsonValueKind.Array } ura
            ? ura.Deserialize<string[]>()! : [];
        proceed = next;
        ScheduleAutoAdvance();
    }

    public void Notify(string message)
    {
        notice = message;
        InvalidateVisual();
    }

    public Series Series { get; set; } = new(1);
    int selectedStatsSeat;
    public void Finish(MatchResult end, string? replay, IEnumerable<RoundSummary> rounds)
    {
        Series.Complete(end, rounds);
        selectedStatsSeat = Enumerable.Range(0, 4).OrderByDescending(s => Series.Seats[s].Points).First();
        final = end;
        End(replay);
        ScheduleAutoAdvance();
    }
    public void Failed(string message, string? replay) { error = message; End(replay); }

    void End(string? replay)
    {
        ResetInput();
        path = replay;
        result = null;
        finished = true;
    }

    internal Hit? At(Point point) => hits.LastOrDefault(h => h.Bounds.Contains(point));
    protected override void OnMouseMove(MouseEventArgs e)
    {
        string? next = At(e.GetPosition(this))?.Key;
        if (next == hover) return;
        hover = next;
        Cursor = hover == null ? Cursors.Arrow : Cursors.Hand;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        pressed = hover = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        pressed = At(e.GetPosition(this))?.Key;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var hit = At(e.GetPosition(this));
        if (hit != null && pressed == hit.Key) hit.Invoke();
        pressed = null;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.IsRepeat) return;
        if (e.Key == Key.Escape) { selectedMode = null; selected = null; InvalidateVisual(); }
        if (e.Key == Key.Enter && selected != null) hits.Find(h => h.Key == "confirm")?.Invoke();
    }

    void Button(string key, string caption, double x, double y, double w, double h,
        Action? callback, bool main = false, double font = 17)
    {
        bool enabled = callback != null;
        bool hot = enabled && hover == key;
        string bg = !enabled ? "#203A3F" : main ? hot ? "#FFE2A0" : Gold : hot ? "#305D60" : "#15373C";
        string edge = !enabled ? "#365054" : main ? "#FFDE92" : hot ? Mint : "#547879";
        Box(x, y + 3, w, h, "#49031617", 8);
        Box(x, y, w, h, bg, 8, edge);
        Text(caption, x + w / 2, y + h / 2, font, !enabled ? "#86A39E" : main ? Ink : Cream, true, true);
        if (callback != null) hits.Add(new Hit(key, new Rect(x,y,w,h), callback));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        dc = drawingContext;
        hits.Clear();
        Field();
        if (state is { } s)
        {
            DrawTable(s);
            Controls(s);
        }
        else if (!finished) Text("対局を準備しています", 680, 410, 22, Cream, true, true);
        if (notice != "" && !finished)
        {
            Box(16, 6, 504, 52, "#622C2C", 6);
            Text("AI障害・代行中  " + notice, 30, 32, 15, max: 476);
        }
        if (finished || result != null) Overlay();
    }

    void Submit(Choice choice)
    {
        if (choose is not { } reply) return;
        ResetInput();
        reply(choice);
    }

    static string ActionName(string action) => action switch
    {
        "chi" => "チー", "pon" => "ポン", "ankan" => "暗槓", "kakan" => "加槓",
        "daiminkan" => "大明槓", "riichi" => "立直", "tsumo" => "ツモ", "ron" => "ロン",
        "kyuushu_kyuuhai" => "九種九牌", "pass" => "見送り", _ => ""
    };

    static string TileName(string code) => code[1] == 'z' ? "東南西北白發中"[code[0] - '1'].ToString() :
        (code[0] == '0' ? "赤五" : "一二三四五六七八九"[code[0] - '1'].ToString()) + "萬筒索"["mps".IndexOf(code[1])];

    internal string PlayerName(int seat) => names?.GetValueOrDefault(seat) ??
        (!spectator && seat == state?.self.seat ? "あなた" : $"AI {seat + 1}");

    void Controls(State s)
    {
        var hand = s.self.hand.OrderBy(t => Tiles.Index(t.code)).ToList();
        var draw = s.self.drawn_tile;
        if (draw != null) hand.Add(draw);
        bool declaring = selectedMode == "riichi";
        string verb = declaring ? "riichi" : "discard";
        var candidates = request?.legal_actions ?? [];
        bool canRiichi = candidates.Any(a => a.action == "riichi");
        bool showRiichi = request?.phase is "draw" or "after_call";
        bool canDiscard = candidates.Any(a => a.action == verb);
        var confirm = candidates.Find(a => a.action == verb && a.tile_id == selected);
        var melds = s.players[s.self.seat].melds;
        double start = melds.Length == 0 ? 677 - (hand.Count - 1) * 30.5 - (draw != null ? 11 : 0) : 273;
        double left = 1115;
        foreach (var meld in Enumerable.Reverse(melds))
        {
            left -= 38 * meld.tiles.Length;
            DrawMeld(meld, left, 788, 38);
            left -= 12;
        }
        for (int i = 0; i < hand.Count; i++)
        {
            var t = hand[i];
            string key = $"tile-{t.id}";
            var action = candidates.Find(a => a.action == verb && a.tile_id == t.id);
            bool raised = selected == t.id;
            double x = start + i * 61 + (draw == t ? 22 : 0);
            double y = 793 - (raised ? 18 : hover == key ? 9 : 0);
            if (raised || hover == key) Box(x - 30, y - 43, 60, 86, Gold, 7);
            TileImage(t.code, x, y, 63.5, opacity: canDiscard && action == null ? .48 : 1);
            if (action == null) continue;
            hits.Add(new Hit(key, new Rect(x - 30, raised ? 732 : 749, 60, raised ? 104 : 87), () =>
            {
                if (raised) Submit(action);
                else { selected = t.id; InvalidateVisual(); }
            }));
        }

        var pass = candidates.Find(a => a.action == "pass");
        if (pass != null) Button("pass", "見送り", 1147, 760, 173, 62, () => Submit(pass));
        else if (!spectator)
            Button("confirm", declaring ? "立直して打牌" : "打牌", 1147, 760, 173, 62,
                confirm == null ? null : () => Submit(confirm), true, 20);

        string hint = eventName switch
        {
            "round_start" => "配牌", "discard" => $"{PlayerName(s.turn_seat)} の打牌",
            "after_call" => "鳴き後の打牌", "draw" => s.rinshan ? "嶺上ツモ" : "あなたの番",
            "reaction" => $"{PlayerName(s.turn_seat)} の捨牌", "chankan" => $"{PlayerName(s.turn_seat)} の{ActionName(s.pending_kan!)}宣言",
            _ => $"{PlayerName(s.turn_seat)}  {ActionName(eventName)}"
        };
        Dot(43, 682, 5, request != null ? Gold : Mint);
        Text(hint, 60, 681, 19, Cream, true);
        if (s.target != null) TileImage(s.target, 254, 680, 40);
        if (canDiscard)
        {
            string instruction = confirm != null ? $"{TileName(hand.Single(t => t.id == selected).code)} を選択中" :
                declaring ? "宣言牌を選択" : canRiichi ? "リーチできます" : "切る牌を選択";
            Text(instruction, 245, 682, 17, Gold, true);
        }
        if (s.self.furiten.active)
        {
            var f = s.self.furiten;
            Text(f.riichi ? "立直後フリテン" : f.temporary ? "同巡フリテン" : "フリテン", 444, 682, 16, "#FFCCA3", true);
        }
        if (showRiichi)
            Button("riichi", declaring ? "リーチを取消" : "リーチ", 1180, 658, 140, 46, canRiichi ? () =>
            {
                selectedMode = declaring ? null : "riichi";
                if (!declaring && !candidates.Any(a => a.action == "riichi" && a.tile_id == selected))
                    selected = null;
                InvalidateVisual();
            } : null, !declaring);
        var special = candidates.Where(a => a.action is not ("riichi" or "discard" or "pass")).ToList();
        double step = Math.Min(174, 736.0 / Math.Max(1, special.Count));
        double right = showRiichi ? 1168 : 1331;
        foreach (var action in special)
        {
            right -= step;
            string key = $"choice-{action.id}";
            bool win = action.action is "tsumo" or "ron";
            var codes = action.tile_ids?.Select(id => hand.Single(t => t.id == id).code).ToArray() ?? [];
            Button(key, codes.Length == 0 ? ActionName(action.action) : "", right, 657, step - 10, 48, () => Submit(action), win);
            if (codes.Length == 0) continue;
            double tileWidth = Math.Min(25, (step - 78) / codes.Length);
            Text(ActionName(action.action), right + 10, 681, 15, Cream, true);
            for (int i = 0; i < codes.Length; i++)
                TileImage(codes[i], right + step - 20 - (codes.Length - i - .5) * tileWidth, 681, tileWidth);
        }
    }
}
