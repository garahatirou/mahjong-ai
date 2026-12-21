public static class Scoring
{
    // concealed excludes the winning tile and every declared meld, including concealed kans.
    public static HandScore? Evaluate(string[] concealed, string winningTile, Meld[] melds, WinContext context)
    {
        if (melds.Length > 4 || concealed.Length != 13 - 3 * melds.Length) return null;
        if (context.Winner is < 0 or > 3 || context.Dealer is < 0 or > 3 ||
            context.Discarder is < 0 or > 3 || context.Discarder == context.Winner ||
            context.RoundWind is < 27 or > 30 || context.Riichi is < 0 or > 2 || context.Honba < 0 ||
            melds.Any(m => m.FromSeat is < 0 or > 3 || m.FromSeat == context.Winner))
            throw new ArgumentException("Invalid seat, wind or declaration");

        var hand = concealed.Append(winningTile).ToArray();
        var all = hand.Concat(melds.SelectMany(m => m.Tiles)).ToArray();
        if (all.Any(c => !Tiles.Codes.Contains(c) && c is not ("0m" or "0p" or "0s"))) return null;
        var counts = Tiles.Counts(all);
        if (counts.Any(n => n > 4) || all.Where(c => c[0] == '0').GroupBy(c => c).Any(g => g.Count() > 1))
            return null;
        var fixedBlocks = melds.Select(Block.Parse).ToArray();
        bool closed = fixedBlocks.All(b => !b.Open);
        if (!closed && context.Riichi > 0) return null;
        var types = Enumerable.Range(0, 34).Where(i => counts[i] > 0).ToArray();
        int suits = types.Where(i => i < 27).Select(i => i / 9).Distinct().Count();
        bool honors = types.Any(i => i >= 27);
        int red = context.Rules.red_fives ? all.Count(c => c[0] == '0') : 0;
        int dora = Bonus(context.Indicators);
        int ura = context.Riichi > 0 ? Bonus(context.UraIndicators) : 0;
        int Bonus(string[] indicators) => indicators.Sum(code => counts[Tiles.Index(Tiles.Dora(code))]);

        var local = context.Rules.local;
        var renhou = context.BeforeFirstDraw && !context.Tsumo && !context.Chankan && context.Winner != context.Dealer
            && melds.Length == 0 ? local.renhou : Renhou.Off;
        string? wheel = melds.Length == 0 && suits == 1 && !honors && types.Length == 7 && types.All(t => counts[t] == 2)
            ? WheelName(types, local) : null;
        int guarantee = renhou switch { Renhou.Mangan => 2000, Renhou.Baiman => 4000, _ => 0 };

        HandScore? best = null;
        foreach (var shape in HandShape.Enumerate(Tiles.Counts(hand), fixedBlocks, Tiles.Index(winningTile), context.Tsumo))
        {
            var sets = shape.Blocks.Where(b => !b.Sequence).ToArray();
            var sequences = shape.Blocks.Where(b => b.Sequence).Select(b => b.Tile).ToArray();
            int concealedSets = sets.Count(b => !b.Open);
            int kans = sets.Count(b => b.Kan);
            int dragons = sets.Count(b => b.Tile >= 31);
            int winds = sets.Count(b => b.Tile is >= 27 and <= 30);
            var yaku = new List<Yaku>();
            void Limit(string name, int? responsible = null) => yaku.Add(new Yaku(name, 0, true, responsible));
            void Add(string name, int han = 1)
            {
                if (han > 0) yaku.Add(new Yaku(name, han));
            }

            CheckYakuman();
            int yakuman = ApplyLocalLimits(yaku, local, renhou, wheel);
            int fu = 0;
            if (yakuman == 0)
            {
                if (renhou == Renhou.FiveHan) Add("人和", 5);
                CheckCommonYaku();
                if (shape.Kind == HandKind.SevenPairs)
                {
                    Add("七対子", 2);
                    fu = 25;
                }
                else fu = ScoreStandardHand();

                if (yaku.Count == 0 && guarantee == 0) continue;
                if (yaku.Count > 0)
                {
                    Add("ドラ", dora);
                    Add("赤ドラ", red);
                    Add("裏ドラ", ura);
                }
            }

            int han = yaku.Sum(y => y.Han);
            int basic = yakuman > 0 ? 8000 * yakuman : han == 0 ? 0 : Points.Basic(han, fu,
                context.Rules.kiriage_mangan, context.Rules.counted_yakuman);
            // Keep ordinary yaku on ties. A fixed award uses zero fu to distinguish it from a five-han yaku.
            if (basic < guarantee)
            {
                basic = guarantee;
                han = basic == 2000 ? 5 : 8;
                fu = 0;
                yaku.Clear();
                Add("人和", han);
            }
            else if (basic == guarantee && guarantee != 0) yaku.Add(new("人和（同点）", 0));
            // Seven pairs + full flush already guarantees at least baiman.
            if (wheel != null && local.value == WheelValue.Baiman && basic == 4000)
                yaku.Add(new(wheel + "（同点）", 0));
            var score = new HandScore(shape.Kind, shape.Wait, yaku.ToArray(), han, fu, yakuman, basic,
                Points.Payments(basic, context, yaku));
            if (best == null || (score.Total, yakuman, fu > 0, han, fu)
                .CompareTo((best.Total, best.Yakuman, best.Fu > 0, best.Han, best.Fu)) > 0)
                best = score;

            void CheckYakuman()
            {
                if (context.FirstDraw && context.Tsumo && melds.Length == 0)
                    Limit(context.Winner == context.Dealer ? "天和" : "地和");
                if (shape.Kind == HandKind.Orphans) Limit("国士無双");
                if (concealedSets == 4) Limit("四暗刻");
                if (dragons == 3) Limit("大三元", Responsible(31, 33));
                if (winds == 4) Limit("大四喜", Responsible(27, 30));
                if (winds == 3 && shape.Pair is >= 27 and <= 30) Limit("小四喜");
                if (suits == 0) Limit("字一色");
                if (types.All(i => i is 19 or 20 or 21 or 23 or 25 or 32)) Limit("緑一色");
                if (!honors && types.All(Tiles.IsOutside)) Limit("清老頭");
                if (kans == 4)
                {
                    bool directFourthKan = context.Rules.m_league && !melds[melds.Length - 1].AddedKan;
                    Limit("四槓子", directFourthKan ? melds[melds.Length - 1].FromSeat : null);
                }
                if (suits == 1 && !honors && melds.Length == 0 && types.Length == 9 &&
                    counts[types[0]] >= 3 && counts[types[types.Length - 1]] >= 3) Limit("九蓮宝燈");
            }

            void CheckCommonYaku()
            {
                if (context.Riichi == 2) Add("両立直", 2);
                if (context.Riichi == 1) Add("立直");
                if (context.Rules.ippatsu && context.Riichi > 0 && context.Ippatsu) Add("一発");
                if (closed && context.Tsumo) Add("門前清自摸和");
                if (context.Rinshan && context.Tsumo) Add("嶺上開花");
                if (context.Chankan && !context.Tsumo) Add("槍槓");
                if (context.LastTile && !context.Rinshan && !context.Chankan)
                    Add(context.Tsumo ? "海底摸月" : "河底撈魚");
                if ((closed || context.Rules.open_tanyao) && types.All(i => !Tiles.IsOutside(i))) Add("断么九");
                if (types.All(Tiles.IsOutside)) Add("混老頭", 2);
                if (suits == 1)
                {
                    if (honors) Add("混一色", closed ? 3 : 2);
                    else Add("清一色", closed ? 6 : 5);
                }
            }

            int ScoreStandardHand()
            {
                int pairFu = 2 * ValueCount(shape.Pair, context);
                if (pairFu == 4) pairFu = context.Rules.double_wind_pair_fu;
                bool pinfu = closed && sequences.Length == 4 && pairFu == 0 && shape.Wait == WaitKind.Ryanmen;
                if (pinfu) Add("平和");
                if (closed)
                {
                    int doubles = sequences.GroupBy(i => i).Sum(g => g.Count() / 2);
                    if (doubles == 2) Add("二盃口", 3);
                    if (doubles == 1) Add("一盃口");
                }
                foreach (var set in sets)
                {
                    if (set.Tile >= 31) Add(new[] { "白", "發", "中" }[set.Tile - 31]);
                    if (set.Tile == context.SeatWind) Add("自風牌");
                    if (set.Tile == context.RoundWind) Add("場風牌");
                }
                if (sets.Length == 4) Add("対々和", 2);
                if (concealedSets == 3) Add("三暗刻", 2);
                if (kans == 3) Add("三槓子", 2);
                if (dragons == 2 && shape.Pair >= 31) Add("小三元", 2);
                if (ThreeSuits(sequences)) Add("三色同順", closed ? 2 : 1);
                if (ThreeSuits(sets.Select(b => b.Tile))) Add("三色同刻", 2);
                if (sequences.Any(i => i % 9 == 0 && sequences.Contains(i + 3) && sequences.Contains(i + 6)))
                    Add("一気通貫", closed ? 2 : 1);
                if (sequences.Length > 0 && sequences.All(i => i % 9 is 0 or 6) &&
                    sets.All(b => Tiles.IsOutside(b.Tile)) && Tiles.IsOutside(shape.Pair))
                {
                    if (honors) Add("混全帯么九", closed ? 2 : 1);
                    else Add("純全帯么九", closed ? 3 : 2);
                }
                return CalculateFu(sets, shape.Wait, pairFu, closed, context.Tsumo, pinfu);
            }
        }
        return best;

        int? Responsible(int first, int last)
        {
            int remaining = last - first + 1;
            for (int i = 0; i < fixedBlocks.Length; i++)
            {
                if (fixedBlocks[i].Tile < first || fixedBlocks[i].Tile > last) continue;
                if (--remaining == 0) return melds[i].FromSeat;
            }
            return null;
        }
    }

    static string? WheelName(int[] types, LocalRules local)
    {
        if (local.range != WheelRange.Any && types[types.Length - 1] - types[0] != 6) return null;
        if (local.range == WheelRange.Middle && types[0] % 9 != 1) return null;
        return (types[0] / 9) switch
        {
            0 when local.daisuurin => "大数隣",
            1 when local.daisharin => "大車輪",
            2 when local.daichikurin => "大竹林",
            _ => null
        };
    }

    static int ApplyLocalLimits(List<Yaku> yaku, LocalRules local, Renhou renhou, string? wheel)
    {
        int units = yaku.Count;
        bool renhouLimit = renhou == Renhou.Yakuman;
        if (wheel != null && local.value != WheelValue.Baiman)
        {
            int wheelUnits = local.value == WheelValue.Double ? 2 : 1;
            if (!local.wheel_stack)
            {
                if (units >= wheelUnits) return units;
                yaku.Clear();
                units = 0;
            }
            yaku.Add(new(wheel, 0, true));
            units += wheelUnits;
            renhouLimit &= local.wheel_stack;
        }
        if (renhouLimit && (units == 0 || local.renhou_stack))
        {
            yaku.Add(new("人和", 0, true));
            units++;
        }
        return units;
    }

    static bool ThreeSuits(IEnumerable<int> tiles) =>
        tiles.Where(i => i < 27).Distinct().GroupBy(i => i % 9).Any(g => g.Count() == 3);

    static int ValueCount(int tile, WinContext context) =>
        (tile >= 31 ? 1 : 0) + (tile == context.SeatWind ? 1 : 0) + (tile == context.RoundWind ? 1 : 0);

    static int CalculateFu(Block[] sets, WaitKind wait, int pairFu, bool closed, bool tsumo, bool pinfu)
    {
        if (pinfu) return tsumo ? 20 : 30;
        int fu = 20 + pairFu;
        if (tsumo) fu += 2;
        else if (closed) fu += 10;
        if (wait is WaitKind.Tanki or WaitKind.Kanchan or WaitKind.Penchan) fu += 2;
        foreach (var set in sets)
        {
            int value = set.Open ? 2 : 4;
            if (Tiles.IsOutside(set.Tile)) value *= 2;
            if (set.Kan) value *= 4;
            fu += value;
        }
        return Math.Max(30, (fu + 9) / 10 * 10);
    }
}
