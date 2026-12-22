using System.Text.Json;
using System.Windows.Threading;

namespace Mahjong.Gui;

sealed partial class TableSurface
{
    internal CountedYakuman CountedMode { get; set; }
    DispatcherTimer? advanceTimer;
    internal int RoundResultSeconds { get; set; }
    internal int FinalResultSeconds { get; set; }
    int CurrentDelay => result != null ? RoundResultSeconds : FinalResultSeconds;

    public void StopAutoAdvance()
    {
        advanceTimer?.Stop();
        advanceTimer = null;
    }

    public void ScheduleAutoAdvance()
    {
        StopAutoAdvance();
        int advanceSeconds = CurrentDelay;
        if (advanceSeconds == 0 || (result == null && final == null) || (final != null && Series.Finished)) return;
        advanceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(advanceSeconds) };
        advanceTimer.Tick += (sender, _) =>
        {
            if (ReferenceEquals(sender, advanceTimer)) AdvanceResult();
        };
        advanceTimer.Start();
    }

    void AdvanceResult()
    {
        StopAutoAdvance();
        if (result != null)
        {
            var next = proceed;
            proceed = null;
            result = null;
            ResetInput();
            next?.Invoke();
        }
        else if (final != null && !Series.Finished) Restart();
    }

    string PaymentName(int seat)
    {
        string name = PlayerName(seat);
        return name.Length <= 6 ? name : $"プレイヤー{seat + 1}";
    }

    void DrawResultIndicators()
    {
        Box(153, 217, 276, 238, "#0B2529", 14, "#425E51");
        Row("ドラ表示牌", ResultIndicators, 246, Gold);
        Row("裏ドラ表示牌", ResultUra, 354, Mint);
        void Row(string label, string[] codes, double y, string color)
        {
            Text(label, 291, y, 17, color, true, true);
            for (int i = 0; i < 5; i++)
                TileImage(i < codes.Length ? codes[i] : "back", 291 + (i - 2) * 47, y + 49, 46);
        }
    }

    void Overlay()
    {
        hits.Clear();
        Box(0, 0, Width, Height, "#B2041418");
        double extra = result != null ? 150 : 0;
        Box(264 - extra, 90, 832 + 2 * extra, 680, "#0E2C30", 20, "#76907A", 2);
        Box(278 - extra, 104, 804 + 2 * extra, 652, "#0F3032", 14, "#425E51");
        if (result != null || final != null)
        {
            SpeedControl(853, 151);
            if (!Series.Finished) AutoAdvanceControl();
        }
        void AutoAdvanceControl()
        {
            Text("自動進行", 322, 151, 15, Mint);
            Button("auto", CurrentDelay == 0 ? "手動  ›" : $"{CurrentDelay}秒  ›", 394, 132, 95, 39, () =>
            {
                int next = Settings.ResultDelays.FirstOrDefault(seconds => seconds > CurrentDelay);
                if (result != null) RoundResultSeconds = next;
                else FinalResultSeconds = next;
                ScheduleAutoAdvance();
                InvalidateVisual();
            });
        }
        if (result is JsonElement data)
        {
            string label = Round.Label(data.GetProperty("reason").GetString(), data.GetProperty("details").GetArrayLength());
            Text(roundTitle + "    " + label, 680, 157, label.Length > 5 ? 21 : 30, Gold, true, true, true);
            DrawResultIndicators();
            dc.PushTransform(new System.Windows.Media.TranslateTransform(extra, 0));
            PaymentDetail[] parts = data.TryGetProperty("breakdown", out var split) ? split.Deserialize<PaymentDetail[]>()! : [];
            bool triple = data.GetProperty("details").GetArrayLength() == 3;
            int i = 0;
            foreach (var win in data.GetProperty("details").EnumerateArray())
            {
                int seat = win.GetProperty("winner").GetInt32();
                string value = ScoreText.Value(win, CountedMode);
                int points = win.GetProperty("payments").EnumerateArray().Sum(p => p.GetInt32());
                int sticks = win.GetProperty("riichi_sticks").GetInt32();
                string bonus = sticks == 0 ? "" : $"   供託受取 {sticks}本";
                bool single = data.GetProperty("details").GetArrayLength() == 1;
                var part = parts.FirstOrDefault(p => p.winner == seat);
                double y = single ? (part == null ? 250 : 211) : triple ? 194 + 99 * i : 210 + 146 * i;
                i++;
                string heading = part == null ? $"{PlayerName(seat)}     {value}     {points:N0} 点{bonus}" :
                    $"{PlayerName(seat)}　{value}";
                Text(heading, 326, y, single ? 20 : 16, Cream, true, max: 710);
                if (part != null)
                {
                    Text(ScoreText.Breakdown(part, sticks), 326, y + (single ? 35 : 20), single ? 18 : 14, Gold, true, max: 710);
                    if (single)
                    {
                        string payers = ScoreText.Payers(part, PaymentName);
                        Text("支払内訳（本場除く）　" + payers, 326, 424, 16, Mint, max: 710);
                    }
                }
                var hand = win.GetProperty("hand").Deserialize<Tile[]>()!.OrderBy(t => Tiles.Index(t.code)).Select(t => t.code);
                var sets = win.GetProperty("melds").Deserialize<TableMeld[]>()!;
                double w = single && sets.Length < 3 ? 40 : triple ? (part == null ? 27 : 24) : 36;
                double x = 346, ty = y + (single ? 74 : triple ? 33 : 43) + (part == null ? 0 : single ? 34 : triple ? 20 : 17);
                foreach (string code in hand) { TileImage(code, x, ty, w); x += w; }
                foreach (var set in sets)
                {
                    x += 8;
                    foreach (string code in set.tiles) { TileImage(code, x, ty, w); x += w; }
                }
                TileImage(win.GetProperty("last").GetString()!, x + 16, ty, w);
                string yaku = ScoreText.Yaku(win);
                Text(yaku, 326, ty + (single ? 67 : triple ? 27 : 42), Math.Min(single ? 19 : 16, 710.0 / Math.Max(1, yaku.Length)), Mint, max: 711);
            }
            if (i == 0)
            {
                var ready = data.GetProperty("tenpai").Deserialize<int[]>()!;
                var nagashi = data.GetProperty("nagashi").EnumerateArray().Select(n => PlayerName(n.GetProperty("seat").GetInt32())).ToArray();
                string note = nagashi.Length != 0 ? "流し満貫  " + string.Join(" ・ ", nagashi) :
                    ready.Length > 0 ? "聴牌  " + string.Join(" ・ ", ready.Select(PlayerName)) :
                    data.GetProperty("reason").GetString() == "exhaustive" ? "全員不聴" :
                    data.GetProperty("reason").GetString() == "riichi_bust" ? "立直成立により半荘終了" : "途中流局";
                bool showPayments = nagashi.Length > 0 && parts.Length > 0;
                Text(note, 680, showPayments ? 194 : 214, 19, Mint, true, true, max: 715);
                if (showPayments)
                    for (int n = 0; n < parts.Length; n++)
                        Text($"{PlayerName(parts[n].winner)}　{ScoreText.Payers(parts[n], PaymentName)}　計 {parts[n].received:N0}点",
                            326, 221 + n * 21, 14, Gold, max: 710);
                foreach (var reveal in data.GetProperty("revealed").EnumerateArray())
                {
                    double y = showPayments ? 241 + parts.Length * 21 + i++ * 43 : 263 + i++ * 54;
                    Text(PlayerName(reveal.GetProperty("seat").GetInt32()), 330, y, 17);
                    double x = 463;
                    foreach (var code in reveal.GetProperty("tiles").Deserialize<string[]>()!.OrderBy(Tiles.Index))
                    { TileImage(code, x, y, showPayments ? 29 : 35); x += 35; }
                }
            }
            dc.Pop();
            if (data.TryGetProperty("wareme", out var marker))
            {
                var w = marker.Deserialize<WaremeInfo>()!;
                Text($"{PaymentName(w.seat!.Value)}　{(w.big ? "大割れ目" : "割れ目")} ×{w.multiplier}", 680, 643, 15, Gold, true, true);
                var waremeDelta = data.GetProperty("wareme_delta").Deserialize<int[]>()!;
                for (int seat = 0; seat < 4; seat++)
                    if (waremeDelta[seat] != 0) Text($"割れ目分 {waremeDelta[seat]:+#,0;-#,0}", 410 + 180 * seat, 620, 13, Gold, center: true);
            }
            Line(164, 490, 1196, 490, "#587467");
            for (int seat = 0; seat < 4; seat++)
            {
                int delta = data.GetProperty("delta")[seat].GetInt32();
                int score = data.GetProperty("scores")[seat].GetInt32();
                double x = 410 + 180 * seat;
                Text(PlayerName(seat), x, 527, 16, Mint, true, true);
                Text($"{score:N0}", x, 560, 24, Cream, true, true);
                Text(delta.ToString("+#,0;-#,0;0"), x, 597, 19, delta < 0 ? "#FFA68F" : Gold, true, true);
            }
            Button("next", "次へ", 565, 658, 230, 56, AdvanceResult, true, 20);
            Button("stop", "中断", 934, 666, 96, 40, Interrupt);
            return;
        }
        if (final != null)
        {
            DrawSeriesResult(final);
        }
        else
        {
            Text("対局を続行できません", 680, 211, 28, Gold, true, true);
            var message = new FormattedError(error ?? "");
            int i = 0;
            foreach (var line in message.Lines) Text(line, 340, 300 + 27 * i++, 16, Cream, max: 680);
        }
        if (path != null) Text("牌譜   " + path, 680, 635, 14, Mint, center: true, max: 700);
        Button("close", "初期設定へ", Series.Finished ? 570 : 448, 655, 205, 56, Interrupt);
        if (!Series.Finished)
            Button("restart", error == null ? "次の半荘へ" : "再試行", 676, 655, 240, 56, error == null ? AdvanceResult : Restart, true);
    }

    void DrawSeriesResult(MatchResult standings)
    {
        Text($"{Series.Completed} / {Series.Length} 半荘終了", 680, 150, 26, Gold, true, true);
        Text("今回の半荘順位", 314, 197, 19, Mint, true);
        for (int i = 0; i < standings.results.Length; i++)
        {
            var row = standings.results[i];
            double x = 314 + 185 * i;
            Text($"{row.rank}位  {PlayerName(row.seat)}", x, 232, 18, Cream, true, max: 179);
            Text($"{row.score:N0}点  ({row.points:+0.0;-0.0;0.0})", x, 258, 15);
        }
        Line(314, 282, 1046, 282, "#587467");
        Text("通算成績", 314, 307, 20, Gold, true);
        Text("ポイント", 551, 307, 15, Mint, center: true);
        Text("1着 / 2着 / 3着 / 4着", 715, 307, 15, Mint, center: true);
        Text("和了", 871, 307, 15, Mint, center: true);
        Text("放銃", 941, 307, 15, Mint, center: true);
        Text("鳴き", 1011, 307, 15, Mint, center: true);
        int rank = 0;
        foreach (int seat in Enumerable.Range(0, 4).OrderByDescending(s => Series.Seats[s].Points))
        {
            var totals = Series.Seats[seat];
            double y = 341 + rank++ * 35;
            Box(309, y - 16, 740, 32, seat == selectedStatsSeat ? "#28544B" : Ink, 5);
            Text($"{rank}  {PlayerName(seat)}", 320, y, 16, Cream, true, max: 170);
            Text($"{totals.Points:+0.0;-0.0;0.0}", 551, y, 17, Gold, true, true);
            Text(string.Join("   /   ", totals.Placements), 715, y, 16, center: true);
            Text($"{totals.Wins}", 871, y, 16, center: true);
            Text($"{totals.DealIns}", 941, y, 16, center: true);
            Text($"{totals.Calls}", 1011, y, 16, center: true);
            hits.Add(new Hit($"stats-{seat}", new System.Windows.Rect(309, y - 16, 740, 32),
                () => { selectedStatsSeat = seat; InvalidateVisual(); }));
        }
        Text($"最高得点の手　{PlayerName(selectedStatsSeat)}", 314, 510, 18, Mint, true, max: 330);
        var selected = Series.Seats[selectedStatsSeat];
        Text($"割れ目 {selected.WaremeRounds}局　　追加収支 {selected.WaremeDelta:+#,0;-#,0;0}点　　最高受取点 {selected.HighestReceived:N0}点", 314, 481, 15, Gold);
        Text($"飛ばし {selected.Knockouts}　トビ {selected.Busts}　トビ賞 {selected.Awards:+0.0;-0.0;0.0}", 650, 510, 15, Cream);
        Text($"途中流局 {Series.Aborts}回", 1030, 510, 14, Mint, center: true);
        if (Series.Seats[selectedStatsSeat].Best is not { } best)
        {
            Text("和了なし", 314, 563, 18);
            return;
        }
        var round = best.Round;
        var hand = best.Hand;
        Text($"第{best.MatchNumber}半荘　{"東南西"[round.Index / 4]}{round.Index % 4 + 1}局 {round.Honba}本場　{(round.Discarder == null ? "ツモ" : "ロン")}　{hand.Points:N0}点", 655, 534, 16, Cream, true, true);
        double xTile = 340;
        foreach (string code in hand.Hand) { TileImage(code, xTile, 570, 31); xTile += 31; }
        foreach (var meld in hand.Melds)
        {
            xTile += 9;
            foreach (var code in meld.tiles) { TileImage(code, xTile, 570, 31); xTile += 31; }
        }
        TileImage(hand.Last, xTile + 14, 570, 31);
        Text(string.Join(" ・ ", hand.Yaku), 322, 609, 16, Mint, max: 716);
    }

    sealed class FormattedError(string message)
    {
        public IEnumerable<string> Lines => message.Split('\n').SelectMany(line =>
            line.Chunk(40).Select(chunk => new string(chunk))).Take(10);
    }
}
