using System.Text.Json;

sealed class Strategy
{
    readonly Request request;
    readonly Player self;
    readonly Tile[] hand;
    readonly Meld[] melds;
    readonly int[] unseen, dora;
    readonly bool[] river = new bool[34];
    readonly double[] danger = new double[34];
    readonly WinContext context;
    readonly int remaining;
    readonly bool protectLead;

    public Strategy(Request request, RiichiSafety safety, RuleOptions rules)
    {
        this.request = request;
        var state = request.state;
        self = state.players.Single(p => p.seat == state.self.seat);
        hand = state.self.drawn_tile is Tile drawn ? [.. state.self.hand, drawn] : state.self.hand;
        melds = self.melds.Select(m => new Meld(m.tiles, m.from_seat, m.action == "kakan")).ToArray();
        unseen = Tiles.Codes.Select(code => state.unseen_tile_counts[code]).ToArray();
        var round = (JsonElement)state.round;
        int dealer = round.GetProperty("dealer_seat").GetInt32();
        int wind = round.GetProperty("wind").GetString() switch { "east" => 27, "south" => 28, _ => 29 };
        var indicators = ((JsonElement)state.dora).GetProperty("indicators").Deserialize<string[]>()!;
        context = new(self.seat, dealer, wind) { Indicators = indicators, Rules = rules };
        dora = Tiles.Counts(indicators.Select(Tiles.Dora));
        remaining = ((JsonElement)state.wall).GetProperty("live_tiles_remaining").GetInt32();
        protectLead = (wind == 29 || wind == 28 && round.GetProperty("number").GetInt32() == 4)
            && (rules.m_league || self.score >= 30000) && state.players.Where(p => p.seat != self.seat).All(p => self.score > p.score);
        foreach (var discard in self.river) river[Tiles.Index(discard.code)] = true;
        foreach (var opponent in state.players.Where(p => p.seat != self.seat))
            AddDanger(opponent, safety);
    }

    void AddDanger(Player opponent, RiichiSafety safety)
    {
        bool ready = opponent.riichi || opponent.riichi_pending;
        int open = opponent.melds.Count(m => m.from_seat.HasValue);
        double threat = ready ? 1 : open >= 2 && remaining < 44 ? 0.14 * open : 0;
        if (threat == 0) return;
        threat *= request.state.wareme.Factor(self.seat, opponent.seat);
        if (opponent.seat == context.Dealer) threat *= 1.35;
        var safe = opponent.river.Select(r => Tiles.Index(r.code)).ToHashSet();
        if (ready) safe.UnionWith(Enumerable.Range(0, 34).Where(i => safety.Safe(opponent.seat, i)));
        for (int i = 0; i < 34; i++)
        {
            if (safe.Contains(i)) continue;
            // Count possible two-sided sequences. A suji or an exhausted neighbour blocks that side.
            double risk;
            if (i >= 27) risk = unseen[i] switch { 0 => 0.04, 1 => 0.13, 2 => 0.45, _ => 0.68 };
            else
            {
                int rank = i % 9;
                risk = rank is 0 or 8 ? 0.22 : 0.38;
                if (rank >= 3 && !safe.Contains(i - 3) && unseen[i - 1] > 0 && unseen[i - 2] > 0) risk += 0.46;
                if (rank <= 5 && !safe.Contains(i + 3) && unseen[i + 1] > 0 && unseen[i + 2] > 0) risk += 0.46;
            }
            danger[i] += threat * risk * (1 + 0.12 * dora[i]);
        }
    }

    public Choice Choose()
    {
        var actions = request.legal_actions;
        if (actions.Find(a => a.action == "pass") is Choice pass) return ChooseCall(pass);
        var counts = Tiles.Counts(hand.Select(t => t.code));
        int distance = Tiles.Shanten(counts, melds.Length);
        if (distance >= 3 && actions.Find(a => a.action == "kyuushu_kyuuhai") is Choice abort) return abort;
        foreach (var kan in actions.Where(a => a.action is "ankan" or "kakan"))
        {
            var after = Tiles.Counts(Without(kan).Select(t => t.code));
            if (danger.Max() == 0 && Tiles.Shanten(after, melds.Length + (kan.action == "ankan" ? 1 : 0)) <= distance)
                return kan;
        }

        var byId = hand.ToDictionary(t => t.id);
        var candidates = actions.Where(a => a.action is "discard" or "riichi")
            .DistinctBy(a => (a.action, byId[a.tile_id!.Value].code));
        return candidates.MaxBy(action =>
        {
            var discard = byId[action.tile_id!.Value];
            var kept = hand.Where(t => t.id != discard.id).Select(t => t.code).ToArray();
            return EvaluateDiscard(kept, melds, discard.code, action.action == "riichi", distance, true);
        })!;
    }

    Tile[] Without(Choice call) => hand.Where(t => !call.tile_ids!.Contains(t.id)).ToArray();

    Choice ChooseCall(Choice pass)
    {
        int current = Tiles.Shanten(Tiles.Counts(hand.Select(t => t.code)), melds.Length);
        string target = request.state.target!;
        bool closed = melds.All(m => !m.FromSeat.HasValue);
        double best = double.NegativeInfinity;
        Choice choice = pass;
        foreach (var call in request.legal_actions.Where(a => a.action is "chi" or "pon" or "daiminkan"))
        {
            var kept = Without(call);
            string[] used = hand.Where(t => call.tile_ids!.Contains(t.id)).Select(t => t.code).Append(target).ToArray();
            Meld[] next = [.. melds, new Meld(used, request.state.turn_seat)];
            bool kan = call.action == "daiminkan";
            if (kan && (closed || danger.Max() > 0 || current > 1)) continue;
            var cuts = kan ? new Tile?[] { null } : kept.DistinctBy(t => t.code)
                .Where(t => !call.forbidden!.Contains(Tiles.Codes[Tiles.Index(t.code)])).Cast<Tile?>().ToArray();
            foreach (var cut in cuts)
            {
                var codes = kept.Where(t => t.id != cut?.id).Select(t => t.code).ToArray();
                var counts = Tiles.Counts(codes);
                int distance = Tiles.Shanten(counts, next.Length);
                int bonus = codes.Concat(next.SelectMany(m => m.Tiles)).Sum(Bonus);
                bool valuePon = call.action == "pon" && ValueHonor(Tiles.Index(target));
                int yaku = OpenYakuPotential(counts, next);
                if (distance > current || yaku == 0) continue;
                if (distance == current && !kan && !(valuePon && (bonus >= 2 || current >= 2))) continue;
                if (danger.Max() > 0.8 && (distance > 0 || cut != null && danger[Tiles.Index(cut.code)] > 0.8)) continue;
                if (closed && distance >= 2 && yaku < 2 && bonus < 2 && remaining > 24) continue;
                if (distance == 0 && remaining > 8 && TenpaiValue(codes, counts, next,
                    cut == null ? -1 : Tiles.Index(cut.code), false) < 0) continue;
                double score = EvaluateDiscard(codes, next, cut?.code, false, distance, false);
                if (score <= best) continue;
                best = score;
                choice = call;
            }
        }
        return choice;
    }

    bool ValueHonor(int i) => i >= 31 || i == context.SeatWind || i == context.RoundWind;
    int OpenYakuPotential(int[] counts, Meld[] sets)
    {
        var fixedTypes = sets.SelectMany(m => m.Tiles).Select(Tiles.Index).ToArray();
        var types = fixedTypes.Concat(Enumerable.Range(0, 34).Where(i => counts[i] > 0)).ToArray();
        if ((context.Rules.open_tanyao && types.All(i => !Tiles.IsOutside(i)))
            || types.Where(i => i < 27).Select(i => i / 9).Distinct().Count() <= 1
            || sets.Any(m => ValueHonor(Tiles.Index(m.Tiles[0])))
            || Enumerable.Range(27, 7).Any(i => counts[i] >= 3 && ValueHonor(i))) return 2;
        bool valuePair = Enumerable.Range(27, 7).Any(i => counts[i] == 2 && ValueHonor(i) && unseen[i] > 0);
        bool nearTanyao = context.Rules.open_tanyao && fixedTypes.All(i => !Tiles.IsOutside(i))
            && Enumerable.Range(0, 34).Where(Tiles.IsOutside).Sum(i => counts[i]) == 1;
        return valuePair || nearTanyao ? 1 : 0;
    }

    int Bonus(string code) => dora[Tiles.Index(code)] + (code[0] == '0' ? 1 : 0);

    double EvaluateDiscard(string[] kept, Meld[] sets, string? discard, bool riichi, int bestDistance, bool lookAhead)
    {
        var counts = Tiles.Counts(kept);
        int distance = Tiles.Shanten(counts, sets.Length);
        int cut = discard == null ? -1 : Tiles.Index(discard);
        int bonus = kept.Concat(sets.SelectMany(m => m.Tiles)).Sum(Bonus);
        double score = -36 * distance;
        if (distance == 0)
            score += TenpaiValue(kept, counts, sets, cut, riichi);
        else
        {
            var improvements = Tiles.Improvements(counts, distance, sets.Length).Where(i => unseen[i] > 0).ToArray();
            int outs = improvements.Sum(i => unseen[i]);
            score += 4.5 * Math.Sqrt(outs) + 3.8 * Math.Min(4, bonus);
            if (lookAhead && distance == 1 && bestDistance == 1 && outs > 0)
                score += FutureWaits(counts, sets, improvements, outs, cut);
            if (Enumerable.Range(27, 7).Any(i => counts[i] >= 2 && ValueHonor(i))) score += 2.5;
            if (sets.Any(m => m.FromSeat.HasValue)) score += 7 * OpenYakuPotential(counts, sets);
            // Isolated middle tiles offer more future connections than terminals or singleton honors.
            score += Enumerable.Range(0, 27).Where(i => counts[i] > 0)
                .Sum(i => 0.32 * Math.Min(i % 9, 8 - i % 9));
        }
        if (cut >= 0)
        {
            double fold = bestDistance switch { <= 0 => 16, 1 => 48, _ => 104 };
            if (remaining <= 16 && bestDistance == 1) fold *= 1.3;
            if (protectLead) fold *= 1.45;
            score -= danger[cut] * fold / (1 + Math.Min(bonus, 4) * 0.12);
        }
        return score;
    }

    double TenpaiValue(string[] kept, int[] counts, Meld[] sets, int cut, bool riichi)
    {
        var waits = Tiles.WinningTiles(counts, sets);
        bool furiten = waits.Any(i => river[i] || i == cut);
        double value = 0;
        foreach (int i in waits.Where(i => unseen[i] > 0))
        {
            var ctx = context with { Riichi = riichi ? 1 : 0 };
            string win = Tiles.Codes[i];
            var tsumo = Scoring.Evaluate(kept, win, sets, ctx);
            var ron = furiten ? null : Scoring.Evaluate(kept, win, sets,
                ctx with { Discarder = (self.seat + 1) % 4 });
            // Riichi discourages discards but adds ippatsu and ura opportunities.
            var w = request.state.wareme;
            int drawPoints = tsumo == null ? 0 : tsumo.Payments.Select((n, s) => n * w.Factor(s, self.seat)).Sum();
            double draw = Math.Sqrt(drawPoints / 1000.0);
            double claim = Math.Sqrt((ron?.Total ?? 0) * w.ExpectedRon(self.seat) / 1000.0);
            value += unseen[i] * (draw + (riichi ? 1.45 : 2.1) * claim);
        }
        double score = value > 0 ? 6 * Math.Sqrt(value) : -27;
        if (riichi)
            score += (remaining >= 20 ? 4 : 0) - (protectLead ? 5 : 0) - (furiten ? 7 : 0) - (value == 0 ? 15 : 0);
        return score;
    }

    double FutureWaits(int[] counts, Meld[] sets, int[] improvements, int outs, int firstCut)
    {
        double weighted = 0;
        foreach (int draw in improvements)
        {
            counts[draw]++;
            int copies = unseen[draw]--;
            double best = 0;
            for (int cut = 0; cut < 34; cut++)
            {
                if (counts[cut] == 0 || cut == draw) continue;
                counts[cut]--;
                var waits = Tiles.WinningTiles(counts, sets);
                int live = waits.Sum(i => unseen[i]);
                bool furiten = waits.Any(i => river[i] || i == firstCut || i == cut);
                best = Math.Max(best, live * (furiten ? 0.4 : 1));
                counts[cut]++;
            }
            unseen[draw]++;
            counts[draw]--;
            weighted += copies * Math.Sqrt(best);
        }
        return 4.0 * weighted / outs;
    }
}
