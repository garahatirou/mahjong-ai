public sealed class Round
{
    static readonly int[] Seats = [0, 1, 2, 3];
    readonly RuleOptions rules;
    public WaremeInfo Wareme { get; }
    readonly WaremeSettlement settlement;
    readonly int round;
    readonly int dealer;
    readonly int honba;
    readonly int[] scores;
    readonly string[] wall;
    readonly TableIO io;
    readonly List<Tile>[] hands;
    readonly List<Discard>[] rivers = Seats.Select(_ => new List<Discard>()).ToArray();
    readonly List<TableMeld>[] melds = Seats.Select(_ => new List<TableMeld>()).ToArray();
    readonly int[] riichiLevel = new int[4];
    readonly bool[] ippatsu = new bool[4];
    readonly bool[] missed = new bool[4];
    readonly int[][] waits;
    readonly List<(int Seat, HandScore Score)> winners = [];
    int turn;
    int next = 52;
    int kans;
    bool interrupted;
    string last = "";
    string? reason;

    bool fourthPending;
    public List<int> Recipients { get; } = [];
    public int[] BeforeSettlement { get; private set; } = [];
    public bool ImmediateBust => reason == "riichi_bust";
    AbortPolicy? Policy => reason switch
    {
        "kyuushu_kyuuhai" => rules.draws.terminals,
        "four_winds" or "four_honors" or "four_same" => rules.draws.discards,
        "four_riichi" => rules.draws.riichi,
        "four_kans" => rules.draws.kan,
        "triple_ron" => new(rules.ron.triple_rotate ? DealerChange.Rotate : DealerChange.Repeat, rules.ron.triple_honba),
        _ => null
    };
    public int NextHonba(bool dealerRepeats, bool draw) => Policy?.honba switch
    {
        HonbaChange.Keep => honba,
        HonbaChange.Clear => 0,
        _ => dealerRepeats || draw ? honba + 1 : 0
    };

    int HonbaPoints(int index) => 100 * Distribution.Share(honba * 3, index, winners.Count,
        winners.Count == 1 ? Split.Each : rules.ron.honba);

    public RoundSummary Summary() => new(round, honba, reason == "ron" ? turn : null,
        melds.Select(sets => sets.Count(m => m.action != "ankan")).ToArray(),
        winners.Select((w, i) => new WinningHand(w.Seat, w.Score.Payments.Sum() - HonbaPoints(i),
            hands[w.Seat].OrderBy(t => Tiles.Index(t.code)).Select(t => t.code).ToArray(), [.. melds[w.Seat]],
            last, w.Score.Yaku.Select(y => y.Name).ToArray(), settlement.Details[i].received,
            Ready(w.Seat) ? Indicators(1) : [])).ToArray(),
        Policy != null, Wareme.seat, settlement.Delta, Indicators(0));

    public int Pot { get; private set; }
    public string ResultLabel => Label(reason, winners.Count);
    public static string Label(string? reason, int winnerCount) => reason switch
    {
        "four_honors" => "四字連打",
        "four_same" => "四同連打",
        "riichi_bust" => "立直料によるトビ終了",
        "ron" => winnerCount == 3 ? "トリプルロン" : winnerCount == 2 ? "ダブロン" : "ロン",
        "tsumo" => "ツモ",
        "exhaustive" => "荒牌流局",
        "kyuushu_kyuuhai" => "九種九牌",
        "four_winds" => "四風連打",
        "four_riichi" => "四家立直",
        "four_kans" => "四槓散了",
        "triple_ron" => "三家和",
        "nagashi_mangan" => "流し満貫",
        _ => throw new InvalidOperationException("Round has no result")
    };
    int Remaining => 122 - kans - next;
    bool CanKan => kans < 4 && Remaining > 0;
    bool Ready(int seat) => riichiLevel[seat] > 0;
    string[] Indicators(int offset) => Enumerable.Range(0, kans + 1).Select(i => wall[130 + offset - 2 * i]).ToArray();

    public Round(int round, int honba, int pot, int[] scores, string[] wall, TableIO io, RuleOptions? options = null,
        WaremeInfo? wareme = null)
    {
        rules = options ?? RuleOptions.Default;
        Wareme = wareme ?? new WaremeDraw(0).Next(round, rules);
        settlement = new(Wareme);
        this.round = round;
        this.honba = honba;
        Pot = pot;
        this.scores = scores;
        this.wall = wall;
        this.io = io;
        turn = dealer = round % 4;
        hands = Deal(wall, dealer);
        waits = Seats.Select(Waits).ToArray();
    }

    public static List<Tile>[] Deal(string[] wall, int dealer) => Seats.Select(s => Enumerable.Range(0, 13)
        .Select(i => new Tile(i, wall[i * 4 + (s - dealer + 4) % 4])).ToList()).ToArray();

    int[] Waits(int seat) => Tiles.WinningTiles(Tiles.Counts(hands[seat].Select(t => t.code)),
        CallRules.ForScoring(melds[seat]));

    Furiten FuritenFor(int seat)
    {
        // The river retains called discards. Recheck the entire current wait after a hand change.
        bool discard = rivers[seat].Any(d => waits[seat].Contains(Tiles.Index(d.code)));
        return new Furiten(discard, missed[seat] && !Ready(seat), missed[seat] && Ready(seat));
    }

    bool FirstTurn => !interrupted && rivers[turn].Count == 0;

    void Show(string kind)
    {
        if (io.Viewer is { } viewer)
            viewer.Show(View(viewer.Seat), kind, io.RevealHands
                ? hands.Select(hand => hand.Select(tile => tile.code).OrderBy(Tiles.Index).ToArray()).ToArray()
                : null);
    }

    State View(int seat, Tile? drawn = null, string? target = null, string? pendingKan = null, bool rinshan = false)
    {
        var indicators = Indicators(0);
        var visible = hands[seat].Select(t => t.code)
            .Concat(rivers.SelectMany(r => r.Where(d => !d.called).Select(d => d.code)))
            .Concat(melds.SelectMany(m => m).SelectMany(m => m.tiles))
            .Concat(indicators);
        if (drawn != null) visible = visible.Append(drawn.code);
        var counts = Tiles.Counts(visible);
        if (pendingKan != null) counts[Tiles.Index(target!)] += pendingKan == "ankan" ? 4 : 1;
        bool declaration = target != null && pendingKan == null && rivers[turn][rivers[turn].Count - 1].riichi;
        var players = Seats.Select(i => new Player(i, scores[i], Ready(i),
            hands[i].Count + (drawn != null && i == seat ? 1 : 0), [.. rivers[i]],
            melds[i].Select(m => i == seat ? m : CallRules.PublicMeld(m)).ToArray(),
            riichiLevel[i], i == turn && declaration, ippatsu[i])).ToArray();
        return new State(new { wind = new[] { "east", "south", "west" }[round / 4], number = round % 4 + 1,
            dealer_seat = dealer, honba, riichi_sticks = Pot }, turn, players,
            new Own(seat, hands[seat].ToArray(), drawn, FuritenFor(seat)),
            new { live_tiles_remaining = Remaining, rinshan_draws_remaining = 4 - kans },
            new { indicators, tiles = indicators.Select(Tiles.Dora).ToArray() },
            Tiles.Codes.ToDictionary(c => c, c => 4 - counts[Tiles.Index(c)]), target, pendingKan, rinshan) { wareme = Wareme };
    }

    HandScore? Evaluate(int seat, bool tsumo, bool rinshan = false, string? pendingKan = null)
    {
        if (!waits[seat].Contains(Tiles.Index(last))) return null;
        if (!tsumo && FuritenFor(seat).active) return null;
        var context = new WinContext(seat, dealer, 27 + round / 4, tsumo ? null : turn)
        {
            Rules = rules,
            Riichi = riichiLevel[seat],
            Ippatsu = ippatsu[seat],
            FirstDraw = tsumo && FirstTurn,
            BeforeFirstDraw = !tsumo && pendingKan == null && !interrupted && rivers[seat].Count == 0,
            LastTile = Remaining == 0,
            Rinshan = rinshan,
            Chankan = pendingKan != null,
            Indicators = Indicators(0),
            UraIndicators = Indicators(1),
            Honba = honba
        };
        var score = Scoring.Evaluate(hands[seat].Select(t => t.code).ToArray(), last,
            CallRules.ForScoring(melds[seat]), context);
        return pendingKan == "ankan" && score?.Kind != HandKind.Orphans ? null : score;
    }

    // All claims refer to the same discard or proposed kan. Commit only after all replies.
    (int Seat, Choice Action)? Reactions(string? pendingKan = null)
    {
        (int Seat, Choice Action)? claim = null;
        for (int offset = 1; offset <= 3; offset++)
        {
            int seat = (turn + offset) % 4;
            var options = new List<Choice>();
            var score = Evaluate(seat, false, pendingKan: pendingKan);
            if (score != null) options.Add(new(1, "ron"));
            if (pendingKan == null && !fourthPending && !Ready(seat) && Remaining > 0)
                CallRules.AddReactions(options, hands[seat], last, rivers[turn].Count - 1, offset == 1, CanKan);
            if (options.Count == 0) continue;
            options.Add(new(options.Count + 1, "pass"));
            var choice = io.Ask(seat, pendingKan == null ? "reaction" : "chankan",
                View(seat, target: last, pendingKan: pendingKan), options);
            if (choice.action == "ron")
            {
                winners.Add((seat, score!));
                continue;
            }
            if (score != null) missed[seat] = true;
            if (choice.action == "pass") continue;
            if (claim == null || claim.Value.Action.action == "chi" && choice.action != "chi")
                claim = (seat, choice);
        }
        if (winners.Count == 0) return claim;
        if (rules.ron.mode == RonMode.Head && winners.Count > 1)
            winners.RemoveRange(1, winners.Count - 1);
        reason = winners.Count == 3 && rules.ron.mode == RonMode.Double ? "triple_ron" : "ron";
        if (reason == "triple_ron") winners.Clear();
        return null;
    }

    Choice ChooseTurn(Tile? drawn, HandScore? tsumo, string[] forbidden, bool rinshan)
    {
        var options = new List<Choice>();
        if (tsumo != null) options.Add(new(1, "tsumo"));
        var hand = hands[turn];
        if (drawn != null && CanKan) CallRules.AddOwnKans(options, hand, drawn, melds[turn], Ready(turn));
        var all = drawn == null ? hand.ToArray() : hand.Append(drawn).ToArray();
        bool nine = rules.draws.nine != NineMode.Off && drawn != null && FirstTurn &&
            all.Select(t => Tiles.Index(t.code)).Where(Tiles.IsOutside).Distinct().Count() >= rules.draws.threshold;
        if (nine && rules.draws.nine == NineMode.Forced || fourthPending && rules.draws.timing == KanTiming.Rinshan)
        {
            var abort = new Choice(tsumo == null ? 1 : 2, nine ? "kyuushu_kyuuhai" : "pass");
            if (tsumo == null) return abort;
            return io.Ask(turn, "draw", View(turn, drawn, rinshan: rinshan), [new(1, "tsumo"), abort]);
        }
        if (nine) options.Add(new(options.Count + 1, "kyuushu_kyuuhai"));
        bool permitted = rules.bust.CanDeclare(scores[turn]) && Remaining >= (rules.m_league ? 1 : 4);
        bool canDeclare = drawn != null && !Ready(turn) && permitted &&
            melds[turn].All(m => m.action == "ankan");
        foreach (var tile in all)
        {
            if (Ready(turn) && tile != drawn) continue;
            if (forbidden.Contains(Tiles.Codes[Tiles.Index(tile.code)])) continue;
            options.Add(new(options.Count + 1, "discard", tile.id, tile == drawn));
            if (canDeclare && Tiles.WinningTiles(Tiles.Counts(all.Where(t => t != tile).Select(t => t.code)),
                CallRules.ForScoring(melds[turn])).Length > 0)
                options.Add(new(options.Count + 1, "riichi", tile.id, tile == drawn));
        }
        return io.Ask(turn, drawn == null ? "after_call" : "draw", View(turn, drawn, rinshan: rinshan), options);
    }

    bool EstablishRiichi()
    {
        riichiLevel[turn] = !interrupted && rivers[turn].Count == 1 ? 2 : 1;
        ippatsu[turn] = rules.ippatsu;
        scores[turn] -= 1000;
        Pot++;
        io.Event("riichi", new { seat = turn, level = riichiLevel[turn], scores, pot = Pot });
        Show("riichi");
        if (rules.bust.immediate && rules.bust.Out(scores[turn])) reason = "riichi_bust";
        else if (rules.draws.four_riichi && Seats.All(Ready)) reason = "four_riichi";
        else return true;
        return false;
    }

    bool CommitMeld(int caller, Choice choice)
    {
        var hand = hands[caller];
        var used = choice.tile_ids!.Select(id => hand.Single(t => t.id == id)).ToArray();
        var codes = used.Select(t => t.code).ToArray();
        var action = choice.action;
        if (action is "ankan" or "kakan")
        {
            last = action == "ankan" ? Tiles.Codes[Tiles.Index(codes[0])] : codes[0];
            io.Event("kan_declared", new { seat = caller, action, tile = last, choice.meld_index });
            if (action != "ankan" || !rules.m_league) Reactions(action);
            if (reason != null) return false;
        }

        foreach (var tile in used) hand.Remove(tile);
        interrupted = true;
        Array.Clear(ippatsu, 0, ippatsu.Length);
        int index = choice.meld_index ?? melds[caller].Count;
        TableMeld meld;
        if (action == "kakan")
        {
            var pon = melds[caller][index];
            meld = pon with { action = action, tiles = [.. pon.tiles, codes[0]] };
            melds[caller][index] = meld;
        }
        else
        {
            if (action == "ankan") meld = new TableMeld(action, codes);
            else
            {
                var river = rivers[turn];
                river[river.Count - 1] = river[river.Count - 1] with { called = true };
                meld = new TableMeld(action, [.. codes, last], turn, river.Count - 1);
            }
            melds[caller].Add(meld);
        }
        turn = caller;
        io.Event("meld", new { seat = caller, meld_index = index, meld = CallRules.PublicMeld(meld) });
        Show(action);
        if (!CallRules.IsKan(action))
        {
            // The previous wait is no longer valid between a call and its mandatory discard.
            waits[caller] = [];
            return true;
        }
        kans++;
        fourthPending = kans == 4 && (rules.draws.kans == KanDraw.Always ||
            rules.draws.kans == KanDraw.Multiple && melds[caller].Count(m => CallRules.IsKan(m.action)) < 4);
        if (fourthPending && rules.draws.timing == KanTiming.Immediate)
        {
            reason = "four_kans";
            return false;
        }
        waits[caller] = Waits(caller);
        string indicator = wall[130 - 2 * kans];
        io.Event("dora", new { indicator, tile = Tiles.Dora(indicator), live_tiles_remaining = Remaining });
        return true;
    }

    public (bool dealer, bool draw, bool canStop) Play()
    {
        var before = scores.ToArray();
        object start = Wareme.enabled
            ? new { type = "round_start", round, honba, pot = Pot, wall, hands, scores, wareme = Wareme }
            : new { type = "round_start", round, honba, pot = Pot, wall, hands, scores };
        io.Start(start, s => View(s));
        Show("round_start");
        bool rinshan = false;
        string[]? forbidden = null;
        while (Remaining > 0 || rinshan || forbidden != null)
        {
            Tile? drawn = null;
            HandScore? tsumo = null;
            if (forbidden == null)
            {
                int index = rinshan ? 131 + kans : next++;
                last = wall[index];
                drawn = new Tile(index, last);
                io.Draw(turn, drawn, rinshan);
                if (!Ready(turn)) missed[turn] = false;
                tsumo = Evaluate(turn, true, rinshan);
            }
            var choice = ChooseTurn(drawn, tsumo, forbidden ?? [], rinshan);
            forbidden = null;
            rinshan = false;
            if (choice.action == "tsumo")
            {
                winners.Add((turn, tsumo!));
                reason = "tsumo";
                break;
            }
            var hand = hands[turn];
            if (drawn != null) hand.Add(drawn);
            if (choice.action == "pass") { reason = "four_kans"; break; }
            if (choice.action == "kyuushu_kyuuhai")
            {
                reason = choice.action;
                break;
            }
            if (choice.action is "ankan" or "kakan")
            {
                if (!CommitMeld(turn, choice)) break;
                rinshan = true;
                continue;
            }

            ippatsu[turn] = false;
            var discard = hand.Single(t => t.id == choice.tile_id);
            hand.Remove(discard);
            last = discard.code;
            bool declare = choice.action == "riichi";
            rivers[turn].Add(new(last, choice.tsumogiri, declare));
            waits[turn] = Waits(turn);
            io.Event("discard", new { seat = turn, discard = rivers[turn][rivers[turn].Count - 1] });
            Show("discard");
            var claim = Reactions();
            if (reason != null) break;
            if (declare && !EstablishRiichi()) break;
            if (fourthPending) { reason = "four_kans"; break; }
            int tile = Tiles.Index(last);
            if (claim == null && !interrupted && rivers.All(r => r.Count == 1 && Tiles.Index(r[0].code) == tile) &&
                (rules.draws.first == FirstDiscards.All || rules.draws.first == FirstDiscards.Honors && tile >= 27 ||
                 rules.draws.first == FirstDiscards.Winds && tile is >= 27 and <= 30))
            {
                reason = rules.draws.first == FirstDiscards.All ? "four_same" :
                    rules.draws.first == FirstDiscards.Honors ? "four_honors" : "four_winds";
                break;
            }
            if (claim is { } call)
            {
                if (!CommitMeld(call.Seat, call.Action)) break;
                rinshan = call.Action.action == "daiminkan";
                forbidden = call.Action.forbidden;
            }
            else turn = (turn + 1) % 4;
        }
        return Settle(before);
    }

    bool DealerTenpai()
    {
        var hand = hands[dealer];
        if (hand.Count % 3 == 1) return Waits(dealer).Length > 0;
        return hand.Any(discard => Tiles.WinningTiles(Tiles.Counts(hand.Where(t => t != discard).Select(t => t.code)),
            CallRules.ForScoring(melds[dealer])).Length > 0);
    }

    void Pay(int winner, int[] payments)
    {
        foreach (int payer in Seats) scores[payer] -= payments[payer];
        scores[winner] += payments.Sum();
    }

    bool QualifiesForNagashi(int seat) => rivers[seat].Count > 0 &&
        rivers[seat].All(d => !d.called && Tiles.IsOutside(Tiles.Index(d.code)));

    (bool dealer, bool draw, bool canStop) Settle(int[] before)
    {
        var details = new List<object>();
        BeforeSettlement = scores.ToArray();
        for (int i = 0; i < winners.Count; i++)
        {
            var (winner, score) = winners[i];
            Recipients.Add(winner);
            if (winners.Count > 1)
            {
                int payer = rules.m_league ? score.Yaku.FirstOrDefault(y => y.Responsible.HasValue)?.Responsible ?? turn : turn;
                score.Payments[payer] += HonbaPoints(i) - 300 * honba;
            }
            int sticks = Distribution.Share(Pot, i, winners.Count, rules.ron.share_sticks ? Split.Equal : Split.First);
            var normal = Points.WithoutHonba(score, winner, dealer, reason == "ron" ? turn : null);
            var payments = settlement.Apply(winner, normal, score.Payments);
            Pay(winner, payments);
            scores[winner] += sticks * 1000;
            details.Add(new
            {
                winner, han = score.Han, fu = score.Fu, yakuman = score.Yakuman,
                yaku = score.Yaku.Select(y => new { name = y.Name, han = y.Han, yakuman = y.Yakuman, responsible = y.Responsible }),
                wait = score.Wait.ToString(), payments, riichi_sticks = sticks,
                last, hand = hands[winner], melds = melds[winner], ura = Ready(winner) ? wall[131] : null,
                ura_indicators = Ready(winner) ? Indicators(1) : []
            });
        }
        if (winners.Count > 0) Pot = 0;
        bool exhausted = reason == null;
        int[] tenpai = exhausted ? Seats.Where(s => waits[s].Length > 0).ToArray() : [];
        var nagashi = new List<object>();
        if (exhausted)
        {
            foreach (int seat in Seats.Where(s => rules.nagashi_mangan && QualifiesForNagashi(s)))
            {
                var normal = Points.NagashiPayments(seat, dealer);
                var payments = settlement.Apply(seat, normal, normal, nagashi: true);
                Recipients.Add(seat);
                Pay(seat, payments);
                nagashi.Add(new { seat, payments });
            }
            reason = nagashi.Count > 0 ? "nagashi_mangan" : "exhaustive";
            if (nagashi.Count == 0) settlement.Noten(scores, tenpai);
        }
        bool draw = winners.Count == 0;
        bool canStop = winners.Take(rules.ron.first_dealer ? 1 : winners.Count).Any(w => w.Seat == dealer) || tenpai.Contains(dealer);
        bool repeat = Policy?.dealer switch
        {
            DealerChange.Repeat => true,
            DealerChange.Rotate => false,
            DealerChange.Tenpai => DealerTenpai(),
            _ => canStop
        };
        int[] reveal = reason == "kyuushu_kyuuhai" ? [turn] : tenpai;
        var revealed = reveal.Select(seat => new { seat, tiles = hands[seat].Select(t => t.code).ToArray() }).ToArray();
        var delta = Seats.Select(s => scores[s] - before[s]).ToArray();
        object result = Wareme.enabled
            ? new { type = "round_end", reason, details, scores, tenpai, revealed, nagashi, dealer_repeats = repeat,
                delta, pot = Pot, wareme = Wareme, wareme_delta = settlement.Delta, breakdown = settlement.Details }
            : new { type = "round_end", reason, details, scores, tenpai, revealed, nagashi, dealer_repeats = repeat, delta, pot = Pot };
        io.Broadcast(result);
        // A rinshan win may precede the next UI snapshot. An immediate four-kan
        // draw, on the other hand, ends before the last indicator is revealed.
        if (io.Viewer is { } viewer)
        {
            var indicators = Indicators(0);
            if (fourthPending && rules.draws.timing == KanTiming.Immediate)
                indicators = indicators.Take(4).ToArray();
            viewer.RoundEnd(result, indicators);
        }
        return (repeat, draw, canStop);
    }
}
