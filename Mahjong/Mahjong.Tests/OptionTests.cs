using static Scenario;

static class OptionTests
{
    const string Hand = "1m 2m 3m 7p 8p 2s 3s 4s 6s 7s 8s";
    static Scenario Ready(Scenario game) => game.Hand(0, Hand + " 4m 4m").Hand(1, Hand + " 6m 6m")
        .Hand(2, Hand + " 7m 7m").Hand(3, Hand + " 8m 8m");

    static void FirstDiscardWins()
    {
        const string waiting = "1m 2m 3m 4p 5p 6p 7s 8s 9s 1z 1z 3m 4m";
        var rules = new RuleOptions { local = new(Renhou.Baiman) };
        string? Claim(Request r) => r.state.self.seat == 3 && Offers(r, "ron") ? "ron" : null;
        var first = new Scenario { Rules = rules }.Hand(3, waiting).At(52, "5m");
        first.Play(Claim);
        Check(first.HasYaku("人和") && first.Scores[3] == 41000 &&
            ScoreText.Value(first.End.GetProperty("details")[0], CountedYakuman.Off) == "倍満", "first discard renhou");
        var passed = new Scenario { Rules = rules }.Hand(3, waiting).At(52, "5m").At(53, "5m");
        passed.Play(_ => null);
        Check(passed.Requests.Count(r => r.state.self.seat == 3 && Offers(r, "ron")) == 1,
            "passing first renhou triggers temporary furiten");
        var after = new Scenario { Rules = rules }.Hand(3, waiting).At(52, "7z").At(53, "7z").At(54, "7z")
            .At(55, "6z").At(56, "5m");
        after.Play(Claim);
        Check(after.Reason == "exhaustive", "no renhou after own draw");
        var kan = new Scenario { Rules = rules }.Hand(3, waiting).Hand(0, "9m 9m 9m").At(52, "9m").At(132, "5m");
        kan.Play(r => r.request_id == 1 ? "ankan" : Claim(r));
        Check(kan.Reason == "exhaustive", "concealed kan cancels renhou");
        var riichi = new Scenario { Rules = rules }.Hand(0, Hand + " 4z 4z").Hand(3, waiting)
            .At(52, "7z").At(53, "6z").At(54, "5m");
        riichi.Play(r => r.request_id == 1 ? "riichi" : Claim(r));
        Check(riichi.HasYaku("人和") && riichi.Scores[3] == 42000, "renhou after double riichi");
        var two = new Scenario { Rules = rules with { ron = new(RonMode.Double) } }
            .Hand(2, waiting).Hand(3, waiting).At(52, "5m");
        two.Play(r => r.state.self.seat >= 2 && Offers(r, "ron") ? "ron" : null);
        Check(two.Game.Summary().Wins.Length == 2 && two.Scores[0] == -7000, "two independent renhou claims");
    }

    public static void Run()
    {
        FirstDiscardWins();
        foreach (var mode in new[] { RonMode.Double, RonMode.Triple })
        {
            var game = Ready(new Scenario { Rules = new() { ron = new(mode, Split.Equal, true) },
                Honba = 1, InitialPot = 4, Scores = [21000,25000,25000,25000] }).At(52, "9p");
            game.Play(r => r.phase == "draw" ? "riichi" : mode == RonMode.Double && r.state.self.seat == 3 ? "pass" : "ron");
            var details = game.End.GetProperty("details");
            var summary = game.Game.Summary();
            int count = mode == RonMode.Double ? 2 : 3;
            Check(summary.Wins.Length == count && summary.Discarder == 0 && !summary.Aborted, "multi ron stats");
            for (int i = 0; i < count; i++)
            {
                int bonus = i == 0 && count == 2 ? 200 : 100;
                Check(details[i].GetProperty("payments")[0].GetInt32() == summary.Wins[i].Points + bonus, "split honba");
                Check(details[i].GetProperty("riichi_sticks").GetInt32() == (i == 0 || count == 2 ? 2 : 1), "split sticks");
            }
        }
        foreach (bool first in new[] { false, true })
        {
            var game = Ready(new Scenario { Rules = new() { ron = new(RonMode.Double, first_dealer: first) } })
                .At(52, "5z").At(53, "9p");
            game.Play(r => Offers(r, "ron") && r.state.self.seat != 3 ? "ron" : null);
            Check(game.Outcome.dealer != first && game.Game.Summary().Wins.Length == 2, "dealer in second position");
        }
        var abort = Ready(new Scenario { Rules = new() { ron = new(RonMode.Double, triple_rotate: true,
            triple_honba: HonbaChange.Clear) }, Honba = 3 }).At(52, "9p");
        abort.Play(r => r.phase == "draw" ? "riichi" : "ron");
        Check(abort.Game.Summary().Aborted && !abort.Outcome.dealer && abort.Game.NextHonba(false, true) == 0, "triple abort");
        var rule = new BustRules(BustLimit.NonPositive, Minimum.Thousand, true, 10, Split.Equal, Split.Each);
        var instant = Ready(new Scenario { Rules = new() { bust = rule, draws = new() { four_riichi = true } },
            Scores = [49000,25000,25000,1000] }).At(52, "5z").At(53, "5z").At(54, "6z").At(55, "6z");
        instant.Play(r => Offers(r, "riichi") ? "riichi" : null);
        Check(instant.Game.ImmediateBust && !instant.Game.Summary().Aborted && instant.Game.Pot == 4, "deposit priority");
        Check(!new BustRules(BustLimit.Negative, Minimum.Above).CanDeclare(1000) && rule.CanDeclare(1000) &&
            !new BustRules(BustLimit.Negative, Minimum.Thousand).Out(0), "thresholds");
        var match = new Match(1);
        int[] after = [-1000, 34000, 34000, 33000];
        after.CopyTo(match.Scores, 0);
        int[] before = [25000,25000,25000,25000];
        var result = Match.LeagueResult(after, 0);
        var end = match.FinishBust(result, rule, before, after, [3,1,2], false, false);
        Check(end.bust!.awards.SequenceEqual(new decimal[] { -10,3.4m,3.3m,3.3m }) &&
            end.results.Sum(x => x.points) == 0 && end.results.Select(x => x.score).SequenceEqual(result.results.Select(x => x.score)),
            "bust fractions, rank and zero sum");
        Check(match.FinishBust(result, rule, before, before, [1], false, false).bust!.awards.All(x => x == 0), "penalty alone");
        Check(match.FinishBust(result, rule, before, after, [1,2], true, false).bust!.awards[0] == -20, "nagashi split");
        var doubleBust = new Match(2);
        int[] lost = [-1000, 0, 50000, 51000];
        lost.CopyTo(doubleBust.Scores, 0);
        var simultaneous = doubleBust.FinishBust(Match.LeagueResult(lost, 0), rule, before, lost, [2,3], true, false);
        Check(simultaneous.bust!.knockouts.SequenceEqual(new[] {0,0,2,2}) &&
            simultaneous.bust.awards.SequenceEqual(new decimal[] {-20,-20,20,20}), "two simultaneous busts");
        var win = new Scenario { Rules = new() { draws = new() { nine = NineMode.Forced } } }
            .Hand(0, "1m 9m 1p 9p 1s 9s 1z 2z 3z 4z 5z 6z 7z").At(52, "7z");
        win.Play(_ => "tsumo");
        Check(win.HasYaku("国士無双") && !Offers(win.Requests.Single(), "discard"), "forced nine gives win priority");
        var forced = new Scenario { Rules = new() { draws = new() { nine = NineMode.Forced, threshold = 10,
            terminals = new(DealerChange.Tenpai, HonbaChange.Keep) } }, Honba = 2 }
            .Hand(0, "1m 9m 1p 9p 1s 9s 1z 2z 3z 2m 3m 4m 5m").At(52, "4z");
        forced.Play(_ => null);
        Check(forced.Reason == "kyuushu_kyuuhai" && !forced.Outcome.dealer && forced.Game.NextHonba(false,true) == 2, "forced nine");
        foreach (var first in new[] { FirstDiscards.All, FirstDiscards.Honors })
        {
            string code = first == FirstDiscards.All ? "5s" : "5z";
            var same = new Scenario { Rules = new() { draws = new() { first = first } } }
                .At(52, first == FirstDiscards.All ? "0s" : code).At(53, code).At(54, code).At(55, code);
            same.Play(_ => null);
            Check(same.Game.Summary().Aborted && same.Events("discard").Count() == 4, "first discards");
        }
        foreach (var timing in ((KanTiming[])Enum.GetValues(typeof(KanTiming))))
        {
            var kans = new Scenario { Rules = new() { draws = new() { kans = KanDraw.Always, timing = timing } } }
                .Hand(0, "1m 1m 1m 2m 2m 2m 3m 3m 3m 4m 4m 4m 1p")
                .At(52, "1m").At(132, "2m").At(133, "3m").At(134, "4m").At(135, timing == KanTiming.Discard ? "6z" : "1p");
            kans.Play(r => Offers(r, "ankan") ? "ankan" : Offers(r, "tsumo") ? "tsumo" : null);
            Check(kans.Events("dora").Count() == (timing == KanTiming.Immediate ? 3 : 4) &&
                (timing == KanTiming.Rinshan ? kans.HasYaku("四槓子") : kans.Reason == "four_kans") &&
                kans.Events("discard").Count() == (timing == KanTiming.Discard ? 1 : 0), "four kan timing");
        }
        Console.WriteLine("Multi-ron, bankruptcy and abort policy scenarios passed");
    }
}
