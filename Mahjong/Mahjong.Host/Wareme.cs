// One stream per match, independent of tile shuffling and module decisions.
public sealed class WaremeDraw(int seed)
{
    readonly Random random = new(seed ^ 0x57415245);
    int lastRound = -1;
    WaremeInfo current = new();

    public WaremeInfo Next(int round, RuleOptions rules)
    {
        var option = rules.wareme;
        if (option.mode == WaremeMode.Off) return new();
        if (option.keep && round == lastRound) return current;
        lastRound = round;
        int[]? dice = option.method == WaremeMethod.Dice ? [random.Next(1, 7), random.Next(1, 7)] : null;
        int seat = option.method switch
        {
            WaremeMethod.Dice => (round + dice![0] + dice[1] - 1) % 4,
            WaremeMethod.Fixed => option.seat,
            _ => random.Next(4)
        };
        bool big = option.mode == WaremeMode.Big;
        bool four = option.mode == WaremeMode.Quadruple ||
            big && (dice == null ? random.Next(6) == 0 : dice[0] == dice[1]);
        return current = new(true, seat, four ? 4 : 2, option.method.ToString().ToLowerInvariant(), dice,
            option.apply_honba, rules.nagashi_mangan && option.apply_nagashi, option.apply_noten, big);
    }
}

public record PaymentDetail(int winner, int[] normal, int[] factors, int[] honba, int received);

public sealed class WaremeSettlement(WaremeInfo info)
{
    public int[] Delta { get; } = new int[4];
    public List<PaymentDetail> Details { get; } = [];

    void Extra(int payer, int winner, int amount)
    {
        Delta[payer] -= amount;
        Delta[winner] += amount;
    }

    // Both arrays are in seat order. Resolve responsibility and honba allocation before multiplying.
    public int[] Apply(int winner, int[] normal, int[] withHonba, bool nagashi = false)
    {
        int[] actual = new int[4], factors = new int[4], counters = new int[4];
        for (int payer = 0; payer < 4; payer++)
        {
            int factor = nagashi && !info.apply_nagashi ? 1 : info.Factor(payer, winner);
            factors[payer] = factor;
            counters[payer] = (withHonba[payer] - normal[payer]) * (info.apply_honba ? factor : 1);
            actual[payer] = normal[payer] * factor + counters[payer];
            Extra(payer, winner, actual[payer] - withHonba[payer]);
        }
        Details.Add(new(winner, normal, factors, counters, actual.Sum() - counters.Sum()));
        return actual;
    }

    public void Noten(int[] scores, int[] tenpai)
    {
        int ready = tenpai.Length;
        if (ready is 0 or 4) return;
        for (int s = 0; s < 4; s++)
            scores[s] += tenpai.Contains(s) ? 3000 / ready : -3000 / (4 - ready);
        if (!info.apply_noten || info.seat is not int seat) return;
        bool receives = tenpai.Contains(seat);
        int extra = (info.multiplier - 1) * 3000 / (receives ? ready : 4 - ready);
        var others = Enumerable.Range(1, 3).Select(i => (seat + i) % 4)
            .Where(s => tenpai.Contains(s) != receives).ToArray();
        for (int i = 0; i < others.Length; i++)
        {
            int amount = 100 * Distribution.Share(extra / 100, i, others.Length, Split.Equal);
            int payer = receives ? others[i] : seat;
            int winner = receives ? seat : others[i];
            scores[payer] -= amount;
            scores[winner] += amount;
            Extra(payer, winner, amount);
        }
    }
}
