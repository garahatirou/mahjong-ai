public record WinContext(int Winner, int Dealer, int RoundWind, int? Discarder = null)
{
    public RuleOptions Rules { get; init; } = RuleOptions.Default;
    public bool Tsumo => Discarder == null;
    public int SeatWind => 27 + (Winner - Dealer + 4) % 4;
    public int Riichi { get; init; } // 0 = none, 1 = riichi, 2 = double riichi
    public bool Ippatsu { get; init; }
    // No previous draw by the winner and no calls or kans by anyone.
    public bool BeforeFirstDraw { get; init; }
    public bool FirstDraw { get; init; }
    public bool LastTile { get; init; }
    public bool Rinshan { get; init; }
    public bool Chankan { get; init; }
    public string[] Indicators { get; init; } = [];
    public string[] UraIndicators { get; init; } = [];
    public int Honba { get; init; }
}

public record Yaku(string Name, int Han, bool Yakuman = false, int? Responsible = null);

public record HandScore(HandKind Kind, WaitKind Wait, Yaku[] Yaku, int Han, int Fu,
    int Yakuman, int BasicPoints, int[] Payments)
{
    public int Total => Payments.Sum();
}

public static class Points
{
    public static int[] NagashiPayments(int winner, int dealer)
    {
        int[] payments = new int[4];
        AddTsumoPayments(payments, 2000, winner, dealer, 0);
        return payments;
    }

    public static int CountedMultiplier(int han, CountedYakuman mode) => mode switch
    {
        CountedYakuman.Off => 0,
        CountedYakuman.Single => Math.Min(1, han / 13),
        CountedYakuman.Double => Math.Min(2, han / 13),
        CountedYakuman.PerThirteen => han / 13,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    public static int Basic(int han, int fu, bool kiriage = false, CountedYakuman counted = CountedYakuman.Single) => han switch
    {
        <= 0 => throw new ArgumentOutOfRangeException(nameof(han)),
        >= 13 => Math.Max(6000, 8000 * CountedMultiplier(han, counted)),
        >= 11 => 6000,
        >= 8 => 4000,
        >= 6 => 3000,
        >= 5 => 2000,
        4 when kiriage && fu == 30 => 2000,
        3 when kiriage && fu == 60 => 2000,
        _ => Math.Min(2000, fu << (han + 2))
    };

    public static int[] WithoutHonba(HandScore score, int winner, int dealer, int? discarder) =>
        Payments(score.BasicPoints, new WinContext(winner, dealer, 27, discarder), [.. score.Yaku]);

    // Amount paid by each seat, including honba. Round distributes riichi sticks separately.
    internal static int[] Payments(int basic, WinContext context, List<Yaku> yaku)
    {
        int[] payments = new int[4];
        int factor = context.Winner == context.Dealer ? 6 : 4;
        foreach (var item in yaku)
        {
            if (item.Responsible is not int liable) continue;
            basic -= 8000;
            int share = 8000 * factor;
            if (context.Discarder is int payer)
            {
                share /= 2;
                payments[payer] += share;
            }
            payments[liable] += share;
        }

        int honba = context.Honba;
        if (context.Rules.m_league && yaku.FirstOrDefault(y => y.Responsible.HasValue)?.Responsible is int responsible)
        {
            payments[responsible] += 300 * honba;
            honba = 0;
        }
        if (context.Discarder is int discarder)
        {
            payments[discarder] += RoundUp(basic * factor) + 300 * honba;
        }
        else if (basic == 0)
        {
            // Full responsibility also covers the entire tsumo honba.
            int liable = Array.FindIndex(payments, amount => amount > 0);
            payments[liable] += 300 * honba;
        }
        else AddTsumoPayments(payments, basic, context.Winner, context.Dealer, honba);
        return payments;
    }

    static void AddTsumoPayments(int[] payments, int basic, int winner, int dealer, int honba)
    {
        for (int seat = 0; seat < 4; seat++)
        {
            if (seat == winner) continue;
            int multiplier = seat == dealer || winner == dealer ? 2 : 1;
            payments[seat] += RoundUp(basic * multiplier) + 100 * honba;
        }
    }

    static int RoundUp(int points) => (points + 99) / 100 * 100;
}
