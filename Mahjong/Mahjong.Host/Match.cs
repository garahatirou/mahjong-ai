public record Standing(int rank, int seat, int score, decimal points);
public record BustResult(int[] seats, int[] knockouts, decimal[] awards);
public record MatchResult(string type, string status, Standing[] results)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public BustResult? bust { get; init; }
}

// Live play and replay use the same progression, penalties and final settlement.
public sealed class Match(int seed, RuleOptions? options = null)
{
    public const string Ruleset = "riichi-options-v6";
    public const string Version5 = "riichi-options-v5";
    public const string Version4 = "riichi-options-v4";
    public const string Version3 = "riichi-options-v3";
    public const string Version2 = "riichi-options-v2";
    public const string PreviousRuleset = "riichi-options-v1";
    public const string FixedRuleset = "riichi-draws-v1";
    readonly RuleOptions rules = options ?? RuleOptions.Default;
    readonly Random rng = new(seed);
    readonly WaremeDraw draws = new(seed);
    readonly HashSet<int> broken = [];
    readonly Queue<int> pending = new();
    Round? game;

    public int[] Scores { get; } = [25000, 25000, 25000, 25000];
    public int RoundIndex { get; private set; }
    public int Honba { get; private set; }
    public int Pot => game?.Pot ?? 0;

    public bool Broken(int seat) => broken.Contains(seat);

    public void Disable(int seat)
    {
        if (seat is < 0 or > 3 || !broken.Add(seat)) throw new InvalidDataException("Invalid fault seat");
        pending.Enqueue(seat);
    }

    public static Choice Substitute(Request request) =>
        request.legal_actions.FirstOrDefault(a => a.action is "tsumo" or "ron")
        ?? request.legal_actions.FirstOrDefault(a => a.action == "pass" || a.action == "discard" && a.tsumogiri)
        ?? request.legal_actions.First(a => a.action == "discard");

    void Penalize(TableIO table)
    {
        while (pending.TryDequeue(out int seat))
        {
            for (int s = 0; s < 4; s++) Scores[s] += s == seat ? -9000 : 3000;
            table.Event("penalty", new { seat, scores = Scores });
        }
    }

    public MatchResult Play(TableIO table, Action<Round>? onRoundEnd = null)
    {
        rules.Validate();
        Penalize(table);
        while (true)
        {
            game = new Round(RoundIndex, Honba, Pot, Scores, Tiles.Wall(rng, rules.red_fives), table, rules,
                draws.Next(RoundIndex, rules));
            var repeat = game.Play();
            int[] settled = Scores.ToArray();
            Penalize(table);
            if (Scores.Sum() + Pot * 1000 != 100000) throw new InvalidDataException("Score imbalance");
            onRoundEnd?.Invoke(game);
            if (game.ImmediateBust || Scores.Any(rules.bust.Out))
                return FinishBust(Result(), rules.bust, game.BeforeSettlement, settled, game.Recipients, repeat.draw, game.ImmediateBust);
            if (rules.east_only)
            {
                if (RoundIndex == 3 && !repeat.dealer) break;
            }
            else if (rules.m_league)
            {
                if (RoundIndex == 7 && !repeat.dealer) break;
            }
            else if (RoundIndex == 11 || Scores.Max() >= 30000 &&
                (RoundIndex >= 8 || RoundIndex == 7 && (!repeat.dealer || repeat.canStop && Array.IndexOf(Scores, Scores.Max()) == 3)))
                break;
            if (!repeat.dealer) RoundIndex++;
            Honba = game.NextHonba(repeat.dealer, repeat.draw);
        }
        return Result();

        MatchResult Result() => rules.m_league ? LeagueResult(Scores, Pot) : FinalResult(Scores, Pot);
    }

    public MatchResult FinishBust(MatchResult result, BustRules rule, int[] before, int[] settled,
        List<int> winners, bool nagashi, bool immediate)
    {
        var seats = Enumerable.Range(0, 4).Where(s => rule.Out(Scores[s]) || immediate && rule.Out(settled[s])).ToArray();
        int[] knockouts = new int[4];
        decimal[] awards = new decimal[4];
        foreach (int seat in seats)
        {
            // A deposit or a subsequent penalty alone never earns a knockout.
            if (immediate || rule.Out(before[seat]) || !rule.Out(settled[seat])) continue;
            var recipients = winners.Where(s => s != seat).OrderBy(s => (s - seat + 4) % 4).ToArray();
            var split = winners.Count == 1 ? Split.First : nagashi ? rule.nagashi_split : rule.ron_split;
            for (int i = 0; i < recipients.Length; i++)
            {
                int recipient = recipients[i];
                knockouts[recipient]++;
                decimal bonus = Distribution.Share((int)(rule.award * 10), i, recipients.Length, split) / 10m;
                awards[recipient] += bonus;
                awards[seat] -= bonus;
            }
        }
        return result with
        {
            bust = new(seats, knockouts, awards),
            results = result.results.Select(row => row with { points = row.points + awards[row.seat] }).ToArray()
        };
    }

    public static MatchResult LeagueResult(int[] scores, int pot)
    {
        int[] bonuses = [50, 10, -10, -30];
        var results = new List<Standing>();
        foreach (var group in Enumerable.Range(0, 4).GroupBy(s => scores[s]).OrderByDescending(g => g.Key))
        {
            int first = results.Count;
            int count = group.Count();
            int tenths = bonuses.Skip(first).Take(count).Sum() * 10;
            int share = (int)Math.Floor((decimal)tenths / count);
            int extra = tenths - share * count;
            int index = 0;
            foreach (int seat in group)
            {
                int score = group.Key;
                if (first == 0)
                    score += pot * (count == 3 ? (index == 0 ? 400 : 300) : 1000 / count);
                decimal bonus = (share + (index < extra ? 1 : 0)) / 10m;
                results.Add(new Standing(first + 1, seat, score, (score - 30000) / 1000m + bonus));
                index++;
            }
        }
        return new MatchResult("match_end", "completed", results.ToArray());
    }

    public static MatchResult FinalResult(int[] scores, int pot)
    {
        var settled = scores.ToArray();
        settled[Array.IndexOf(settled, settled.Max())] += pot * 1000;
        int[] bonuses = [40, 10, -10, -20];
        var results = Enumerable.Range(0, 4).OrderByDescending(s => settled[s]).Select((seat, i) =>
            new Standing(i + 1, seat, settled[seat], (settled[seat] - 30000) / 1000m + bonuses[i])).ToArray();
        return new MatchResult("match_end", "completed", results);
    }
}
