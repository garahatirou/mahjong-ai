using static Scenario;

static class CombinedRuleTests
{
    public static void Run()
    {
        int cases = 0;
        foreach (var (suit, name) in new[] { ('m', "大数隣"), ('p', "大車輪"), ('s', "大竹林") })
        foreach (bool renhouStack in new[] { false, true })
        foreach (bool wheelStack in new[] { false, true })
        foreach (bool multiplyHonba in new[] { false, true })
        foreach (var split in ((Split[])Enum.GetValues(typeof(Split))))
        {
            var rules = new RuleOptions
            {
                local = new(Renhou.Yakuman, renhouStack, true, true, true,
                    WheelRange.Middle, WheelValue.Double, wheelStack),
                wareme = new(WaremeMode.Quadruple, WaremeMethod.Fixed, 0, apply_honba: multiplyHonba),
                ron = new(RonMode.Double, Split.Equal, share_sticks: true),
                bust = new(BustLimit.NonPositive, Minimum.Thousand, award: 8.5m, ron_split: split)
            };
            rules.Validate();
            // The dealer discards an eight. Both children win before their first draw.
            var game = new Scenario
            {
                Rules = rules, Scores = [22000, 25000, 25000, 25000], InitialPot = 3, Honba = 1
            }.Hand(1, string.Join(" ", "2233440566778".Select(n => $"{n}{suit}")))
             .Hand(2, $"1m 2m 3m 1p 2p 3p 1s 2s 3s 6{suit} 7{suit} 1z 1z")
             .At(52, $"8{suit}");
            game.Play(r => r.state.self.seat is 1 or 2 && Offers(r, "ron") ? "ron" : null);
            string label = $"{name} renhou={renhouStack} wheel={wheelStack} honba={multiplyHonba} award={split}";
            int first = renhouStack && wheelStack ? 96000 : 64000;
            int extra = multiplyHonba ? 4 : 1;
            int a = first * 4 + 200 * extra;
            int b = 32000 * 4 + 100 * extra;
            var wins = game.Game.Summary().Wins;
            Check(game.HasYaku(name) && game.HasYaku("人和") && wins.Length == 2 &&
                wins[0].Points == first && wins[0].Received == first * 4 &&
                wins[1].Points == 32000 && wins[1].Received == 128000, label + " hand values");
            Check(game.Game.Pot == 0 && game.Scores.SequenceEqual(new[] {22000-a-b, 27000+a, 26000+b, 25000}),
                label + " payments");

            var match = new Match(0, rules);
            game.Scores.CopyTo(match.Scores, 0);
            var end = match.FinishBust(Match.LeagueResult(game.Scores, 0), rules.bust,
                game.Game.BeforeSettlement, game.Scores, game.Game.Recipients, false, false);
            decimal[] awards = split switch
            {
                Split.First => [-8.5m, 8.5m, 0, 0],
                Split.Equal => [-8.5m, 4.3m, 4.2m, 0],
                Split.Each => [-17, 8.5m, 8.5m, 0],
                Split.None => [0, 0, 0, 0],
                _ => throw new ArgumentOutOfRangeException()
            };
            Check(end.bust is { seats: [0], knockouts: [0, 1, 1, 0] } &&
                end.bust.awards.SequenceEqual(awards) && end.results.Sum(row => row.points) == 0,
                label + " bankruptcy");
            cases++;
        }
        Console.WriteLine($"{cases} combined local rule scenarios passed");
    }
}
