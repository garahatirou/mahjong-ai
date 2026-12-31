public sealed record RuleOptions
{
    static bool Defined<T>(T value) where T : struct, Enum => Enum.IsDefined(typeof(T), value);
    public static RuleOptions Default { get; } = new();
    public static RuleOptions Legacy { get; } = new()
    {
        m_league = false, nagashi_mangan = true, kiriage_mangan = false,
        counted_yakuman = CountedYakuman.Single, double_wind_pair_fu = 4,
        ron = new(RonMode.Double), bust = new(BustLimit.Negative, Minimum.Thousand),
        draws = new() { nine = NineMode.Optional, first = FirstDiscards.Winds, four_riichi = true, kans = KanDraw.Multiple }
    };
    public bool m_league { get; init; } = true;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool east_only { get; init; }
    public bool red_fives { get; init; } = true;
    public bool open_tanyao { get; init; } = true;
    public bool ippatsu { get; init; } = true;
    public bool nagashi_mangan { get; init; }
    public bool kiriage_mangan { get; init; } = true;

    public CountedYakuman counted_yakuman { get; init; }
    public int double_wind_pair_fu { get; init; } = 2;
    public WaremeRules wareme { get; init; } = new();
    public LocalRules local { get; init; } = new();
    public RonRules ron { get; init; } = new();
    public BustRules bust { get; init; } = new();
    public DrawRules draws { get; init; } = new();

    public void Validate()
    {
        if (wareme == null || !Defined(wareme.mode) || !Defined(wareme.method) || wareme.seat is < 0 or > 3)
            throw new InvalidDataException("割れ目の種類・決定方法・席番号が不正です。");
        if (local == null || !Defined(local.renhou) || !Defined(local.range) || !Defined(local.value))
            throw new InvalidDataException("ローカル役の設定が不正です。");
        if (!Defined(counted_yakuman) || double_wind_pair_fu is not (2 or 4))
            throw new InvalidDataException("数え役満は0～3、連風牌の雀頭は2符か4符を指定してください。");
        if (ron == null || bust == null || draws == null ||
            !Defined(ron.mode) || !Defined(ron.honba) || ron.honba == Split.None ||
            !Defined(ron.triple_honba) || !Defined(bust.limit) || !Defined(bust.minimum) ||
            bust.limit != BustLimit.Off && bust.minimum == Minimum.Free ||
            !Defined(bust.ron_split) || !Defined(bust.nagashi_split) ||
            bust.award is < 0 or > 999.9m || decimal.Round(bust.award, 1) != bust.award ||
            !Defined(draws.nine) || draws.threshold is < 9 or > 11 ||
            !Defined(draws.first) || !Defined(draws.kans) || !Defined(draws.timing) ||
            new[] { draws.terminals, draws.discards, draws.riichi, draws.kan }.Any(p =>
                p == null || !Defined(p.dealer) || !Defined(p.honba)))
            throw new InvalidDataException("複数ロン・トビ終了・途中流局の設定が不正です。");
    }
}

public enum WaremeMode { Off, Normal, Big, Quadruple }
public enum WaremeMethod { Dice, Random, Fixed }
public record WaremeRules(WaremeMode mode = WaremeMode.Off, WaremeMethod method = WaremeMethod.Dice,
    int seat = 0, bool keep = false, bool apply_honba = false, bool apply_nagashi = false, bool apply_noten = false);

public enum Renhou { Off, FiveHan, Mangan, Baiman, Yakuman }
public enum WheelRange { Middle, Consecutive, Any }
public enum WheelValue { Baiman, Yakuman, Double }
public record LocalRules(Renhou renhou = Renhou.Off, bool renhou_stack = false,
    bool daisharin = false, bool daisuurin = false, bool daichikurin = false,
    WheelRange range = WheelRange.Middle, WheelValue value = WheelValue.Yakuman, bool wheel_stack = true);

public enum CountedYakuman { Off, Single, Double, PerThirteen }
public enum RonMode { Head, Double, Triple }
public enum Split { First, Equal, Each, None }
public enum HonbaChange { Add, Keep, Clear }
public enum DealerChange { Repeat, Rotate, Tenpai }
public enum BustLimit { Off, Negative, NonPositive }
public enum Minimum { Free, Thousand, Above }
public enum NineMode { Off, Optional, Forced }
public enum FirstDiscards { Off, Winds, Honors, All }
public enum KanDraw { Off, Multiple, Always }
public enum KanTiming { Immediate, Rinshan, Discard }

public record RonRules(RonMode mode = RonMode.Head, Split honba = Split.Each, bool share_sticks = false,
    bool first_dealer = false, bool triple_rotate = false, HonbaChange triple_honba = HonbaChange.Add);

public record BustRules(BustLimit limit = BustLimit.Off, Minimum minimum = Minimum.Free,
    bool immediate = false, decimal award = 0, Split ron_split = Split.First, Split nagashi_split = Split.First)
{
    public bool Out(int score) => limit == BustLimit.Negative && score < 0 || limit == BustLimit.NonPositive && score <= 0;
    public bool CanDeclare(int score) => minimum == Minimum.Free || score >= (minimum == Minimum.Thousand ? 1000 : 1001);
}

public record AbortPolicy(DealerChange dealer = DealerChange.Repeat, HonbaChange honba = HonbaChange.Add);
public record DrawRules
{
    public NineMode nine { get; init; }
    public int threshold { get; init; } = 9;
    public FirstDiscards first { get; init; }
    public bool four_riichi { get; init; }
    public KanDraw kans { get; init; }
    public KanTiming timing { get; init; }
    public AbortPolicy terminals { get; init; } = new();
    public AbortPolicy discards { get; init; } = new();
    public AbortPolicy riichi { get; init; } = new();
    public AbortPolicy kan { get; init; } = new();
}

public static class Distribution
{
    public static int Share(int units, int index, int count, Split mode) => mode switch
    {
        Split.Each => units,
        Split.Equal => units / count + (index < units % count ? 1 : 0),
        Split.First when index == 0 => units,
        _ => 0
    };
}
