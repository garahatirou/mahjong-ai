static class ScoringTests
{
    static readonly WinContext Ron = new(1, 0, 27, 2) { Rules = RuleOptions.Legacy };
    static readonly WinContext Tsumo = new(1, 0, 27) { Rules = RuleOptions.Legacy };
    static int checks;

    // Compact notation, last tile wins.
    static string[] Parse(string text)
    {
        var result = new List<string>();
        var digits = new List<char>();
        foreach (char ch in text)
        {
            if (char.IsDigit(ch)) digits.Add(ch);
            else
            {
                if (!"mpsz".Contains(ch) || digits.Count == 0) throw new Exception(text);
                result.AddRange(digits.Select(digit => $"{digit}{ch}"));
                digits.Clear();
            }
        }
        if (digits.Count != 0) throw new Exception(text);
        return result.ToArray();
    }

    static Meld Call(string text, int? source = 3) => new(Parse(text), source);

    static HandScore? Score(string text, WinContext context, params Meld[] melds)
    {
        var tiles = Parse(text);
        if (tiles.Length != 14 - 3 * melds.Length) throw new Exception("Incorrect fixture size: " + text);
        return Scoring.Evaluate(tiles.Take(tiles.Length - 1).ToArray(), tiles[tiles.Length - 1], melds, context);
    }

    static void Check(bool ok, string description)
    {
        checks++;
        if (!ok) throw new Exception(description);
    }

    static HandScore Expect(string text, WinContext context, string names, params Meld[] melds)
    {
        var score = Score(text, context, melds) ?? throw new Exception("Missing win: " + text + " " + names);
        string actual = string.Join(" ", score.Yaku.Select(y => y.Name).OrderBy(x => x));
        string expected = string.Join(" ", names.Split(' ').OrderBy(x => x));
        Check(actual == expected, $"{text} expected {expected}, got {actual}");
        return score;
    }

    static void ScoringOptions()
    {
        int[] boundaries = [12, 13, 25, 26, 38, 39, 51, 52];
        int[][] expected =
        [
            [6000,6000,6000,6000,6000,6000,6000,6000],
            [6000,8000,8000,8000,8000,8000,8000,8000],
            [6000,8000,8000,16000,16000,16000,16000,16000],
            [6000,8000,8000,16000,16000,24000,24000,32000]
        ];
        foreach (var mode in ((CountedYakuman[])Enum.GetValues(typeof(CountedYakuman))))
        {
            for (int i = 0; i < boundaries.Length; i++)
                Check(Points.Basic(boundaries[i], 30, counted: mode) == expected[(int)mode][i], $"limit {mode} {boundaries[i]}");

            var rules = new RuleOptions { counted_yakuman = mode };
            var context = Ron with { Rules = rules, Indicators = ["1p"] };
            var hand = Score("22334455667788p", context)!;
            Check(hand.Han == 13 && hand.Yakuman == 0 && hand.Total == (mode == CountedYakuman.Off ? 24000 : 32000),
                $"13 han best decomposition {mode}");
            var high = Score("78977m", context with { Riichi = 1, Indicators = ["9m", "9m", "2m", "4m"],
                UraIndicators = ["9m","2m","4m","6m"] }, Call("1111m", null), Call("3333m", null), Call("5555m", null))!;
            Check(high.Han == 42 && high.Total == expected[(int)mode][5] * 4 && high.Payments[2] == high.Total,
                $"three concealed kans, dora, ura and single payer {mode}");
            var natural = Score("19m19p19s12345677z", context with { Riichi = 1, Indicators = ["6z","6z","6z","6z"] })!;
            Check(natural.Yakuman == 1 && natural.Han == 0 && natural.Total == 32000, "natural yakuman only");
        }
        foreach (int fu in new[] { 2, 4 })
        {
            var rules = new RuleOptions { double_wind_pair_fu = fu };
            var dealer = Ron with { Winner = 0, Riichi = 2, Rules = rules };
            var east = Score("111m234p456s11z34p5p", dealer)!;
            Check(east.Fu == (fu == 2 ? 40 : 50) && east.Total == (fu == 2 ? 3900 : 4800), "double east rounding");
            Check(Score("111m234p456s22z34p5p", dealer with { RoundWind = 28, Winner = 1 })?.Fu == east.Fu,
                "double south rounding");
            Check(Score("111m234p456s11z34p5p", dealer with { Winner = 1 })?.Fu == 40, "round wind only");
            Check(Score("11m44m77p22s99s1122z", dealer)?.Fu == 25, "seven pairs fixed");
            Check(Score("123m456p678s11z34m5m", dealer)!.Yaku.All(y => y.Name != "平和"), "double wind blocks pinfu");
            Check(Score("111m234p456s345p11z", dealer)?.Fu == 50, "tanki stacks with pair");
            Check(Score("111m234p11z34p5p", dealer with { Riichi = 0 }, Call("555z"))?.Fu == 40, "open double wind");
            var winds = Score("111z234p456s66m34p5p", dealer with { Riichi = 0 })!;
            Check(winds.Han == 2, "double wind triplet unchanged");
        }
        foreach (var invalid in new[] { new RuleOptions { counted_yakuman = (CountedYakuman)4 },
            new RuleOptions { double_wind_pair_fu = 3 } })
        {
            try { invalid.Validate(); throw new Exception("invalid scoring setting accepted"); }
            catch (InvalidDataException) { }
        }
    }

    static void LocalYaku()
    {
        const string noYaku = "123m456p789s11z34m5m";
        const string wheel = "22334455667788p";
        WinContext First(LocalRules local) => Ron with { Discarder = 0, BeforeFirstDraw = true, Rules = new() { local = local } };
        Check(Score(noYaku, First(new())) == null, "renhou disabled");
        var five = First(new(Renhou.FiveHan));
        Check(Expect(noYaku, five, "人和").Total == 8000, "renhou only");
        Check(Expect("123456m234p66s34s5s", five, "平和 人和").Total == 12000, "renhou with pinfu");
        Check(Score(wheel, five with { Rules = five.Rules with { counted_yakuman = CountedYakuman.Single } })?.Total == 32000,
            "five han counts towards counted yakuman");
        Check(Score(noYaku, five with { BeforeFirstDraw = false }) == null &&
            Score(noYaku, five with { Winner = 0, Discarder = 1 }) == null, "first draw and dealer exclusions");
        Check(Score(noYaku, five with { Chankan = true })!.Yaku.All(y => y.Name != "人和"), "no renhou on chankan");
        var floor = First(new(Renhou.Baiman));
        Check(Expect(noYaku, floor with { Indicators = ["4z"] }, "人和").Total == 16000, "fixed baiman without dora");
        Check(Expect(noYaku, First(new(Renhou.Mangan)), "人和").Total == 8000, "fixed mangan");
        Check(Score(wheel, floor)!.Total == 24000, "normal hand beats baiman");
        Check(Expect("11224455778899p", floor, "清一色 七対子 人和（同点）").Han == 8, "renhou tie");
        var limit = First(new(Renhou.Yakuman));
        Check(Expect(noYaku, limit, "人和").Total == 32000, "renhou yakuman");
        Check(Expect("19m19p19s12345677z", limit, "国士無双").Yakuman == 1, "no stacking");
        Check(Expect("19m19p19s12345677z", First(new(Renhou.Yakuman, true)), "国士無双 人和").Yakuman == 2, "stack renhou");
        var wheels = new LocalRules(daisharin: true, daisuurin: true, daichikurin: true);
        WinContext Regular(LocalRules local) => Ron with { Rules = new() { local = local } };
        var all = Regular(wheels);
        Check(Expect("22334450667788p", all with { Riichi = 1 }, "大車輪").Total == 32000, "red and riichi");
        Expect("22334455667788m", all, "大数隣");
        Expect("22334455667788s", all, "大竹林");
        Check(Score(wheel, Regular(wheels with { daisharin = false }))!.Yakuman == 0, "suit disabled");
        var sequence = Regular(wheels with { range = WheelRange.Consecutive });
        Check(Score("11223344556677p", all)!.Yakuman == 0, "middle only");
        Expect("11223344556677p", sequence, "大車輪");
        Expect("33445566778899p", sequence, "大車輪");
        Check(Score("11224455778899p", sequence)!.Yakuman == 0, "not consecutive");
        var any = Regular(wheels with { range = WheelRange.Any });
        Expect("11224455778899p", any, "大車輪");
        Check(Score("22223344556677p", any)!.Yakuman == 0, "four copies not two pairs");
        Check(Score("22334455678p", any, Call("678p"))!.Yakuman == 0, "open hand excluded");
        Check(Score("223344556677p11z", any)!.Yakuman == 0, "honors excluded");
        var doubled = wheels with { value = WheelValue.Double };
        Check(Expect(wheel, Regular(doubled), "大車輪").Total == 64000, "double wheel");
        var heavenly = Regular(doubled) with { Winner = 0, Discarder = null, FirstDraw = true };
        Check(Expect(wheel, heavenly, "天和 大車輪").Total == 144000, "triple heavenly wheel");
        Check(Expect(wheel, heavenly with { Rules = new() { local = doubled with { wheel_stack = false } } },
            "大車輪").Total == 96000, "higher single limit");
        Check(Expect(wheel, heavenly with { Winner = 1 }, "地和 大車輪").Total == 96000, "earthly wheel");
        var baiman = Regular(wheels with { value = WheelValue.Baiman, range = WheelRange.Any });
        Check(Score(wheel, baiman)!.Total == 24000, "wheel keeps higher normal hand");
        Expect("11224455778899p", baiman, "七対子 清一色 大車輪（同点）");
        foreach (bool a in new[] { false, true })
        foreach (bool b in new[] { false, true })
        {
            var context = First(doubled with { renhou = Renhou.Yakuman, renhou_stack = a, wheel_stack = b });
            Check(Score(wheel, context)!.Yakuman == (a && b ? 3 : 2), "both permissions for stacking");
        }
    }

    public static void Run()
    {
        LocalYaku();
        ScoringOptions();
        const string flat = "123456m234p66s34s5s";
        var pinfu = Expect(flat, Ron, "平和");
        Check(pinfu.Wait == WaitKind.Ryanmen && pinfu.Fu == 30 && pinfu.Total == 1000, "pinfu ron");
        var draw = Expect(flat, Tsumo, "門前清自摸和 平和");
        Check(draw.Fu == 20 && draw.Payments.SequenceEqual(new[] { 700, 0, 400, 400 }), "pinfu tsumo");
        var riichi = Ron with { Riichi = 1 };
        var edge = Expect("12m456m234p66s345s3m", riichi, "立直");
        Check(edge.Wait == WaitKind.Penchan && edge.Fu == 40, "edge");
        var middle = Expect("13m456m234p66s345s2m", riichi, "立直");
        Check(middle.Wait == WaitKind.Kanchan && middle.Fu == 40, "middle");
        var single = Expect("123456m234p345s66s", riichi, "立直");
        Check(single.Wait == WaitKind.Tanki && single.Fu == 40, "single");
        Check(Score("13m456m234p66s345s2m", Ron with { Indicators = ["1m"] }) == null, "dora alone");
        Check(Score("123456m234p66s34s9m", riichi) == null, "invalid shape");
        Check(Score("11111m222p333s444z", riichi) == null, "fifth copy");
        Check(Score("123456m234p66s34s0s", Ron with { Indicators = ["4s"] })?.Han == 3, "red dora");
        var bonus = Expect("123456m234p66s34s0s", riichi with
        {
            Ippatsu = true, Indicators = ["4s", "4s"], UraIndicators = ["5s"]
        }, "立直 一発 平和 赤ドラ ドラ 裏ドラ");
        Check(bonus.Han == 8 && bonus.BasicPoints == 4000, "duplicate indicators");
        Expect(flat, Ron with { Riichi = 2, Ippatsu = true }, "平和 両立直 一発");
        Expect(flat, Ron with { LastTile = true }, "平和 河底撈魚");
        Expect(flat, Tsumo with { LastTile = true }, "平和 海底摸月 門前清自摸和");
        Expect(flat, Ron with { Chankan = true }, "平和 槍槓");
        Expect(flat, Tsumo with { FirstDraw = true }, "地和");
        Expect(flat, Tsumo with { Winner = 0, FirstDraw = true }, "天和");

        var pairs = Expect("11m44m77p22s99s1122z", Ron, "七対子");
        Check(pairs.Fu == 25 && pairs.Han == 2 && pairs.Total == 1600, "seven pairs");
        var ambiguous = Expect("112233m445566p77s", Ron, "二盃口");
        Check(ambiguous.Kind == HandKind.Standard && ambiguous.Total == 5200, "best of seven pairs and standard");
        var assignment = Expect("12345m234p345s44z3m", Ron, "平和");
        Check(assignment.Wait == WaitKind.Ryanmen, "best winning block");
        Expect("112233m456p66s34s5s", Ron, "平和 一盃口");
        Expect("123m123p123s55p78s9s", Ron, "平和 三色同順");
        Expect("123456789m55p34s2s", Ron, "平和 一気通貫");
        Expect("222m222p22s456m88p2s", Ron, "断么九 三色同刻");
        var shanpon = Expect("111m222p333s44z55m5m", Ron, "三暗刻 対々和");
        Check(shanpon.Wait == WaitKind.Shanpon && shanpon.Fu == 50, "ron triplet open");
        Expect("111m222p333s44z55m5m", Tsumo, "四暗刻");
        Expect("111m222p333s555m44z", Ron, "四暗刻");
        Expect("123m789p111s999m44z", Ron, "混全帯么九");
        Expect("123m789p111s999m11p", Ron, "純全帯么九");
        Expect("111999m111p44z55z5z", Ron, "混老頭 対々和 白 三暗刻");
        Expect("123m456p55566677z", Ron, "小三元 白 發");
        Expect("123m456p777z88s34s5s", Ron, "中");
        Expect("111z123456m77p34s5s", Ron with { Winner = 0 }, "自風牌 場風牌");
        Expect("123456789m111z33m", Ron, "混一色 一気通貫 場風牌");
        Expect("123456789m222m44m", Ron, "清一色 一気通貫");

        var orphan = Expect("19m19p19s12345677z", Ron, "国士無双");
        Check(orphan.Wait == WaitKind.KokushiThirteen && orphan.Yakuman == 1, "thirteen-sided");
        Check(Expect("119m19p19s1234567z", Ron, "国士無双").Wait == WaitKind.Kokushi, "single orphan");
        Expect("11123456789995m", Ron, "九蓮宝燈");
        Expect("11122233344z123s", Ron, "小四喜");
        Expect("111999m111p99s11s1s", Ron, "清老頭");
        Expect("234234666888s66z", Ron, "緑一色");
        Expect("11223344556677z", Ron, "字一色");
        var stacked = Expect("11122233344455z", Ron, "四暗刻 字一色 大四喜");
        Check(stacked.Total == 96000 && stacked.Yakuman == 3, "multiple yakuman");

        var closedOnly = Ron with { Rules = new RuleOptions { open_tanyao = false } };
        Check(Score("234p678s55m34s5s", closedOnly, Call("234m")) == null, "no open tanyao alone");
        Expect("234p234s678s55m", closedOnly, "三色同順", Call("234m"));
        Expect("222m222p22s456m88p2s", closedOnly, "断么九 三色同刻");
        var open = Expect("234p234s678s55m", Ron, "断么九 三色同順", Call("234m"));
        Check(open.Han == 2 && open.Fu == 30, "open sanshoku");
        var openFlat = Expect("234p678s55m34s5s", Ron, "断么九", Call("234m"));
        Check(openFlat.Fu == 30, "open no-fu ron");
        Expect("456789m55p34s2s", Ron, "一気通貫", Call("123m"));
        Expect("789p111s999m44z", Ron, "混全帯么九", Call("123m"));
        Expect("789p111s999m11p", Ron, "純全帯么九", Call("123m"));
        Expect("456789m111z33m", Ron, "混一色 一気通貫 場風牌", Call("123m"));
        Expect("456789m222m44m", Ron, "清一色 一気通貫", Call("123m"));
        Check(Score("456m234p66s34s5s", Ron, Call("123m")) == null, "open pinfu");
        var kan = Expect("456m234p66s34s5s", Tsumo with { Rinshan = true, LastTile = true },
            "門前清自摸和 嶺上開花", Call("1111m", null));
        Check(kan.Fu == 60, "closed terminal kan");
        var kans = Expect("456m77p", Ron, "三槓子", Call("1111m"), Call("2222s"), Call("3333p", null));
        Check(kans.Fu == 70, "kan fu");
        Expect("77p", Ron, "四槓子", Call("1111m"), Call("2222s"), Call("3333p", null), Call("4444p"));

        Meld[] dragons = [Call("555z", 0), Call("666z", 2), Call("777z", 3)];
        var pao = Expect("123s44p", Ron with { Honba = 1 }, "大三元", dragons);
        Check(pao.Payments.SequenceEqual(new[] { 0, 0, 16300, 16000 }), "ron responsibility");
        var full = Expect("123s44p", Tsumo with { Honba = 1 }, "大三元", dragons);
        Check(full.Payments[3] == 32300 && full.Total == 32300, "tsumo responsibility");
        var mixed = Expect("11122z", Tsumo, "大三元 字一色", dragons);
        Check(mixed.Payments.SequenceEqual(new[] { 16000, 0, 8000, 40000 }), "partial responsibility");
        var winds = Expect("33p", Ron, "大四喜", Call("111z"), Call("222z"), Call("333z"), Call("444z", 0));
        Check(winds.Payments[0] == 16000, "wind responsibility");
        Check(Points.Basic(4, 30) == 1920 && Points.Basic(3, 60) == 1920, "no kiriage");
        Check(Points.Basic(4, 30, true) == 2000 && Points.Basic(3, 60, true) == 2000 &&
            Points.Basic(4, 25, true) == 1600 && Points.Basic(3, 50, true) == 1600, "kiriage thresholds");
        var fourHan = riichi with { Indicators = ["5s"] };
        Check(Score(flat, fourHan)?.Total == 7700 &&
            Score(flat, fourHan with { Rules = new RuleOptions { kiriage_mangan = true } })?.Total == 8000,
            "kiriage ron payment");
        Check(Points.Basic(3, 70) == 2000 && Points.Basic(5, 30) == 2000, "mangan");
        Check(Points.Basic(6, 30) == 3000 && Points.Basic(8, 30) == 4000 &&
            Points.Basic(11, 30) == 6000 && Points.Basic(26, 30) == 8000, "limits");
        Check(Expect(flat, Ron with { Winner = 0, Honba = 1 }, "平和").Total == 1800, "dealer ron");
        Check(Expect(flat, Tsumo with { Winner = 0, Honba = 2 }, "平和 門前清自摸和").Total == 2700, "dealer tsumo");
        var league = riichi with { Rules = RuleOptions.Default };
        Check(Score("111m234p456s11z34p5p", league with { Winner = 0 })?.Fu == 40, "league double wind");
        Check(Score(flat, league with { Indicators = ["5s", "5s", "5s", "5s", "5s"], UraIndicators = ["5s"] })?.Total == 24000,
            "league caps counted hands at sanbaiman");
        var leaguePao = Score("123s44p", league with { Riichi = 0, Honba = 1 }, dragons);
        Check(leaguePao!.Payments.SequenceEqual(new[] { 0, 0, 16000, 16300 }), "league responsibility pays honba");
        var doubleWind = Expect("111m234p456s11z34p5p", riichi with { Winner = 0 }, "立直");
        Check(doubleWind.Fu == 50, "double wind pair adds four fu");
        var highest = Expect("111222333m456p77s", Ron, "三暗刻");
        Check(highest.Fu == 50 && highest.Total == 3200, "triplets beat three identical runs");
        var sanankou = Expect("111m222p33s456p44z3s", Tsumo, "門前清自摸和 三暗刻");
        Check(sanankou.Fu == 40, "tsumo completes a concealed triplet");
        Check(Score("111m222p33s456p44z3s", Ron) == null, "ron cancels third concealed triplet");
        var noUra = Expect(flat, Ron with { UraIndicators = ["5s"] }, "平和");
        Check(noUra.Han == 1, "no ura without riichi");
        var closedKan = Expect("456m234p66s34s5s", riichi, "立直", Call("1111m", null));
        Check(closedKan.Fu == 70, "concealed kan preserves closed ron fu");
        var redCall = Expect("234p678s55m34s5s", Ron with { Indicators = ["4m"] },
            "断么九 赤ドラ ドラ", Call("340m"));
        Check(redCall.Han == 5 && redCall.Yaku.Single(y => y.Name == "ドラ").Han == 3,
            "two concealed fives and one called red five");
        Check(Tiles.WinningTiles(Tiles.Counts(Parse("1111m234p567p789s"))).Length == 0, "no fifth copy wait");
        Check(Tiles.WinningTiles(Tiles.Counts(Parse("19m19p19s1234567z"))).Length == 13, "all orphan waits");
        Check(Tiles.WinningTiles(Tiles.Counts(Parse("1112345678999m"))).Length == 9, "all nine gates waits");
        Console.WriteLine($"{checks} scoring checks passed");
    }
}
