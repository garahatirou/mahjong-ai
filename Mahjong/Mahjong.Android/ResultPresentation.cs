using System.Text.Json;
using Mahjong.Gui;

namespace Mahjong.AndroidApp;

internal sealed class ResultPresentation(Func<string, ImageSource> tileSource, Func<int, string> playerName)
{
    static readonly Color Cream = Color.FromArgb("#FFF4D8");
    static readonly Color Gold = Color.FromArgb("#F3CC7A");
    static readonly Color Mint = Color.FromArgb("#A9D3C6");

    static Label Text(string text, double size = 15, Color? color = null, bool bold = false) => new()
    {
        Text = text, FontSize = size, TextColor = color ?? Cream, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        LineBreakMode = LineBreakMode.WordWrap
    };

    static VerticalStackLayout Section() => new() { Spacing = 5, Padding = new Thickness(12, 8), BackgroundColor = Color.FromArgb("#163F3B") };

    static VerticalStackLayout Page() => new() { Spacing = 8, Padding = new Thickness(12, 7), MaximumWidthRequest = 960, HorizontalOptions = LayoutOptions.Fill };

    string Name(int seat) => playerName(seat);

    View TileRow(IEnumerable<string> concealed, IEnumerable<TableMeld>? melds = null, string? last = null)
    {
        var row = new HorizontalStackLayout { Spacing = 2 };
        void Add(string code) => row.Add(new Image { Source = tileSource(code), WidthRequest = 29, HeightRequest = 40, Aspect = Aspect.Fill });
        foreach (string code in concealed) Add(code);
        foreach (var meld in melds ?? [])
        {
            row.Add(new BoxView { WidthRequest = 5, Color = Colors.Transparent });
            foreach (string code in meld.tiles) Add(code);
        }
        if (last != null)
        {
            row.Add(new BoxView { WidthRequest = 8, Color = Colors.Transparent });
            Add(last);
        }
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row, HeightRequest = 43, HorizontalScrollBarVisibility = ScrollBarVisibility.Never };
    }

    void Indicators(VerticalStackLayout parent, string[] dora, string[] ura)
    {
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 12 };
        var face = new VerticalStackLayout { Spacing = 3 };
        face.Add(Text("ドラ表示牌", 13, Gold)); face.Add(TileRow(dora));
        var reverse = new VerticalStackLayout { Spacing = 3 };
        reverse.Add(Text("裏ドラ表示牌", 13, Mint));
        if (ura.Length > 0) reverse.Add(TileRow(ura));
        else reverse.Add(Text("なし", 14));
        grid.Add(face); grid.Add(reverse, 1);
        parent.Add(grid);
    }

    static Grid Scores(IEnumerable<(int Seat, string Heading, string Score, string Delta)> values, int[]? waremeDelta = null)
    {
        var grid = new Grid { ColumnSpacing = 5 };
        int column = 0;
        foreach (var value in values)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var card = Section();
            card.Add(Text(value.Heading, 14, Mint, true));
            card.Add(Text(value.Score, 19, Cream, true));
            card.Add(Text(value.Delta, 13, Gold));
            if (waremeDelta != null && waremeDelta[value.Seat] != 0)
                card.Add(Text($"割れ目分 {waremeDelta[value.Seat]:+#,0;-#,0;0}点", 13, Gold));
            grid.Add(card, column++);
        }
        return grid;
    }

    public View RoundResult(JsonElement result, string[] dora, string roundTitle, CountedYakuman counted)
    {
        var page = Page();
        string reason = result.GetProperty("reason").GetString()!;
        var details = result.GetProperty("details").EnumerateArray().ToArray();
        page.Add(Text(roundTitle + "　" + Round.Label(reason, details.Length), 22, Gold, true));
        var scores = result.GetProperty("scores");
        var delta = result.GetProperty("delta");
        var wareme = result.TryGetProperty("wareme", out var marker) ? marker.Deserialize<WaremeInfo>() : null;
        int[]? waremeDelta = result.TryGetProperty("wareme_delta", out var extra) ? extra.Deserialize<int[]>() : null;
        if (wareme is { enabled: true })
            page.Add(Text(MatchDisplay.WaremeLabel(wareme, Name), 16, Gold, true));
        page.Add(Scores(Enumerable.Range(0, 4).Select(i => (i, Name(i), $"{scores[i].GetInt32():N0}点", $"{delta[i].GetInt32():+#,0;-#,0;0}点")), waremeDelta));
        int pot = result.GetProperty("pot").GetInt32();
        if (pot > 0) page.Add(Text($"供託 {pot}本", 14, Gold));
        var payments = result.TryGetProperty("breakdown", out var breakdown) ? breakdown.Deserialize<PaymentDetail[]>()! : [];
        foreach (var detail in details)
        {
            int seat = detail.GetProperty("winner").GetInt32();
            int[] paid = detail.GetProperty("payments").Deserialize<int[]>()!;
            int points = paid.Sum();
            int sticks = detail.GetProperty("riichi_sticks").GetInt32();
            var card = Section();
            card.Add(Text($"{Name(seat)}　{ScoreText.Value(detail, counted)}　{points:N0}点" + (sticks > 0 ? $"　供託受取 {sticks}本" : ""), 18, Gold, true));
            var part = payments.FirstOrDefault(p => p.winner == seat);
            AddPayments(card, paid, part, sticks);
            var hand = detail.GetProperty("hand").Deserialize<Tile[]>()!.OrderBy(t => Tiles.Index(t.code)).Select(t => t.code);
            card.Add(TileRow(hand, detail.GetProperty("melds").Deserialize<TableMeld[]>(), detail.GetProperty("last").GetString()));
            card.Add(Text(ScoreText.Yaku(detail), 15, Mint));
            Indicators(card, dora, detail.GetProperty("ura_indicators").Deserialize<string[]>() ?? []);
            page.Add(card);
        }
        if (details.Length == 0)
        {
            var card = Section();
            var tenpai = result.GetProperty("tenpai").Deserialize<int[]>()!;
            var nagashi = result.GetProperty("nagashi").EnumerateArray().ToArray();
            if (nagashi.Length > 0)
            {
                card.Add(Text("流し満貫", 17, Gold, true));
                foreach (var winner in nagashi)
                {
                    int seat = winner.GetProperty("seat").GetInt32();
                    int[] paid = winner.GetProperty("payments").Deserialize<int[]>()!;
                    card.Add(Text($"{Name(seat)}　{paid.Sum():N0}点", 16, Gold));
                    AddPayments(card, paid, payments.FirstOrDefault(p => p.winner == seat), 0);
                }
            }
            else if (reason == "exhaustive") card.Add(Text(tenpai.Length == 0 ? "全員不聴" : "聴牌　" + string.Join("・", tenpai.Select(Name)), 17, Gold));
            else if (reason == "riichi_bust") card.Add(Text("立直成立により対局終了", 17, Gold));
            foreach (var reveal in result.GetProperty("revealed").EnumerateArray())
            {
                card.Add(Text(Name(reveal.GetProperty("seat").GetInt32()), 14, Mint));
                card.Add(TileRow(reveal.GetProperty("tiles").Deserialize<string[]>()!.OrderBy(Tiles.Index)));
            }
            Indicators(card, dora, []);
            page.Add(card);
        }
        return page;
    }

    void AddPayments(VerticalStackLayout card, int[] paid, PaymentDetail? breakdown, int sticks)
    {
        if (breakdown != null)
        {
            card.Add(Text(ScoreText.Breakdown(breakdown, sticks), 13, Gold));
            card.Add(Text("支払内訳（本場除く）　" + ScoreText.Payers(breakdown, Name), 13, Mint));
        }
        string actual = MatchDisplay.Payers(paid, Name);
        if (actual.Length > 0) card.Add(Text("実支払額（本場込み）　" + actual, 13, Mint));
    }

    public View FinalResult(MatchResult match, Series series, bool eastOnly)
    {
        var page = Page();
        string format = eastOnly ? "東風戦" : "半荘";
        page.Add(Text($"{series.Completed} / {series.Length} {format}終了", 22, Gold, true));
        page.Add(Text("今回の順位", 16, Mint, true));
        page.Add(Scores(match.results.OrderBy(r => r.rank).Select(r => (r.seat, $"{r.rank}位　{Name(r.seat)}", $"{r.score:N0}点", $"{r.points:+0.0;-0.0;0.0}pt"))));
        page.Add(Text($"通算成績　途中流局 {series.Aborts}回", 18, Gold, true));
        var totalsGrid = new Grid { ColumnDefinitions = [new(new GridLength(1.6, GridUnitType.Star)), new(new GridLength(1, GridUnitType.Star)),
            new(new GridLength(1.5, GridUnitType.Star)), new(new GridLength(1.4, GridUnitType.Star)), new(new GridLength(1.1, GridUnitType.Star))], ColumnSpacing = 8, RowSpacing = 3, Padding = new Thickness(6) };
        string[] headers = ["プレイヤー", "ポイント", "1着/2着/3着/4着", "和了/放銃/鳴き", "最高受取点"];
        totalsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int column = 0; column < headers.Length; column++) totalsGrid.Add(Text(headers[column], 12, Mint, true), column, 0);
        int rank = 0;
        var order = Enumerable.Range(0, 4).OrderByDescending(i => series.Seats[i].Points).ToArray();
        foreach (int seat in order)
        {
            var totals = series.Seats[seat];
            rank++;
            totalsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            totalsGrid.Add(Text($"{rank}　{Name(seat)}", 15, Cream, true), 0, rank);
            totalsGrid.Add(Text($"{totals.Points:+0.0;-0.0;0.0}", 15, Gold, true), 1, rank);
            totalsGrid.Add(Text(string.Join(" / ", totals.Placements), 14), 2, rank);
            totalsGrid.Add(Text($"{totals.Wins} / {totals.DealIns} / {totals.Calls}", 14), 3, rank);
            totalsGrid.Add(Text($"{totals.HighestReceived:N0}点", 14), 4, rank);
        }
        page.Add(totalsGrid);
        page.Add(Text("各プレイヤーの最高得点の手", 18, Gold, true));
        foreach (int seat in order)
        {
            var card = Section();
            var totals = series.Seats[seat];
            var best = totals.Best;
            card.Add(Text(Name(seat), 17, Gold, true));
            if (totals.WaremeRounds > 0 || totals.Busts > 0 || totals.Knockouts > 0 || totals.Awards != 0)
                card.Add(Text($"割れ目 {totals.WaremeRounds}局　追加収支 {totals.WaremeDelta:+#,0;-#,0;0}点　飛ばし {totals.Knockouts}　トビ {totals.Busts}　トビ賞 {totals.Awards:+0.0;-0.0;0.0}pt", 13, Mint));
            if (best == null) card.Add(Text("和了なし", 15, Mint));
            else
            {
                var round = best.Round;
                var hand = best.Hand;
                card.Add(Text($"第{best.MatchNumber}対局　{"東南西"[round.Index / 4]}{round.Index % 4 + 1}局 {round.Honba}本場　{(round.Discarder == null ? "ツモ" : "ロン")}　{hand.Points:N0}点", 16));
                card.Add(TileRow(hand.Hand, hand.Melds, hand.Last));
                card.Add(Text(string.Join("・", hand.Yaku), 15, Mint));
                Indicators(card, round.DoraIndicators ?? [], hand.UraIndicators ?? []);
            }
            page.Add(card);
        }
        return page;
    }
}
