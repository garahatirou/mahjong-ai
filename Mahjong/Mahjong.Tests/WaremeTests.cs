using System.Text.Json;
using static Scenario;

static class WaremeTests
{
    static WaremeInfo Mark(int seat, int multiplier = 2, bool honba = false) =>
        new(true, seat, multiplier, "fixed", apply_honba: honba, apply_nagashi: true, apply_noten: true);

    public static void Run()
    {
        var options = new RuleOptions { wareme = new(WaremeMode.Big, keep: true) };
        var draws = new WaremeDraw(100);
        var seen = new HashSet<(int, int)>();
        for (int round = 0; round < 500; round++)
        {
            var w = draws.Next(round, options);
            Check(w.dice is [>= 1 and <= 6, >= 1 and <= 6] && w.seat == (round + w.dice.Sum() - 1) % 4 &&
                w.multiplier == (w.dice[0] == w.dice[1] ? 4 : 2), "dice selection");
            seen.Add((w.dice![0], w.dice[1]));
            Check(ReferenceEquals(w, draws.Next(round, options)), "keep through dealer repeats");
        }
        Check(seen.Count == 36, "all dice combinations");
        foreach (var method in ((WaremeMethod[])Enum.GetValues(typeof(WaremeMethod))))
        {
            var random = new WaremeDraw(12);
            var config = options with { wareme = new(WaremeMode.Big, method, 2) };
            var marks = Enumerable.Range(0, 120).Select(_ => random.Next(0, config)).ToArray();
            Check(marks.All(w => w.enabled && (w.dice != null) == (method == WaremeMethod.Dice)) &&
                marks.Select(w => w.seat).Distinct().Count() == (method == WaremeMethod.Fixed ? 1 : 4) &&
                marks.Any(w => w.multiplier == 2) && marks.Any(w => w.multiplier == 4), "repeat reroll and selection");
        }
        Check(!new WaremeDraw(1).Next(0, RuleOptions.Default).enabled, "default off");
        foreach (int seat in Enumerable.Range(0, 4))
        {
            var ledger = new WaremeSettlement(Mark(seat));
            int[] payments = [4000,0,2000,2000];
            Check(ledger.Apply(1, payments, payments).Sum() == new[] {12000,16000,10000,10000}[seat], "tsumo");
            int[] split = [16000,0,16000,0];
            Check(ledger.Apply(1, split, split).Sum() == new[] {48000,64000,48000,32000}[seat], "pao");
            int[] a = [8000,0,0,0], b = [5200,0,0,0];
            Check(ledger.Apply(1, a, a).Sum() + ledger.Apply(2, b, b).Sum() == new[] {26400,21200,18400,13200}[seat],
                "two winners");
            Check(ledger.Delta.Sum() == 0, "zero-sum extra");
            foreach (int n in new[] {1,2,3})
            {
                var draw = new WaremeSettlement(Mark(seat, 4));
                int[] scores = [25000,25000,25000,25000];
                draw.Noten(scores, Enumerable.Range(0,n).ToArray());
                Check(scores[seat] == 25000 + (seat < n ? 12000/n : -12000/(4-n)) && scores.Sum() == 100000 &&
                    scores.All(p => p % 100 == 0) && draw.Delta.Sum() == 0, "noten balance");
            }
        }
        var remainder = new WaremeSettlement(Mark(1));
        remainder.Noten(new int[4], [0,1]);
        Check(remainder.Delta.SequenceEqual(new[] {0,1500,-800,-700}), "noten remainder in turn order");

        foreach (bool apply in new[] {false,true})
        {
            var game = new Scenario
            {
                Rules = new() { wareme = new(WaremeMode.Normal, WaremeMethod.Fixed, 1, apply_honba: apply),
                    local = new(Renhou.Mangan) },
                Scores = [24000,25000,25000,25000], InitialPot = 1, Honba = 2
            }.Hand(1,"1m 2m 3m 4p 5p 6p 7s 8s 9s 1z 1z 3m 4m").At(52,"5m");
            game.Play(r => r.state.self.seat == 1 && Offers(r,"ron") ? "ron" : null);
            int total = apply ? 17200 : 16600;
            var summary = game.Game.Summary();
            Check(game.Scores[1] == 26000 + total && game.Scores[0] == 24000 - total &&
                game.Game.Pot == 0 && summary.Wins.Single() is { Points: 8000, Received: 16000 } &&
                summary.WaremeSeat == 1 && summary.WaremeDelta![1] == total - 8600, "ron, pool and honba");
            Check(game.Requests.All(r => r.state.wareme == game.Game.Wareme), "public marker");
        }
        Console.WriteLine("Wareme dice, scoring, honba, noten and summary passed");
    }
}
