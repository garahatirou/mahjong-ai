using static Scenario;

static class DrawTests
{
    const string Eight = "1m 9m 1p 9p 1s 9s 1z 2z 2m 3m 4m 5m 6m";
    const string Noten = "2m 4m 6m 8m 2s 4s 6s 8s 2p 4p 6p 8p 7z";
    const string Ready = "1m 2m 3m 7p 8p 2s 3s 4s 6s 7s 8s";

    static void NineTerminals()
    {
        var nine = new Scenario().Hand(0, Eight).At(52, "3z");
        nine.Play(_ => "kyuushu_kyuuhai");
        var reveal = nine.End.GetProperty("revealed");
        Check(nine.Reason == "kyuushu_kyuuhai" && nine.Outcome == (true, true, false) &&
            nine.Scores.All(s => s == 25000) && !nine.Events("discard").Any(), "dealer aborts before discard");
        Check(reveal.GetArrayLength() == 1 && reveal[0].GetProperty("seat").GetInt32() == 0 &&
            reveal[0].GetProperty("tiles").GetArrayLength() == 14, "reveal only declarer's hand");

        var lateSeat = new Scenario().Hand(3, Eight).At(55, "3z");
        lateSeat.Play(r => r.state.self.seat == 3 && r.phase == "draw" ? "kyuushu_kyuuhai" : null);
        Check(lateSeat.Reason == "kyuushu_kyuuhai" && lateSeat.Events("discard").Count() == 3,
            "fourth player's first draw");
        var duplicate = new Scenario().Hand(0, Eight).At(52, "1z").At(56, "3z");
        duplicate.Play(_ => null);
        Check(!duplicate.Requests.Any(r => r.state.self.seat == 0 && Offers(r, "kyuushu_kyuuhai")),
            "nine distinct types required, second draw too late");

        var interrupted = new Scenario().Hand(0, "4p 4p 4p").Hand(1, Eight).At(52, "4p").At(53, "3z");
        interrupted.Play(r => r.request_id == 1 ? "ankan" : null);
        Check(!Offers(interrupted.Requests.First(r => r.state.self.drawn_tile?.id == 53), "kyuushu_kyuuhai"),
            "concealed kan ends first cycle");

        var win = new Scenario().Hand(0, "1m 9m 1p 9p 1s 9s 1z 2z 3z 4z 5z 6z 7z").At(52, "7z");
        win.Play(_ => "tsumo");
        Check(Offers(win.Requests.Single(), "kyuushu_kyuuhai") && win.HasYaku("国士無双"),
            "optional abort never overrides win");
    }

    static void FourWinds()
    {
        var same = new Scenario().Hand(0, Ready + " 2z 2z").At(52, "1z").At(53, "1z").At(54, "1z").At(55, "1z");
        same.Play(r => r.request_id == 1 ? "riichi" : null);
        Check(same.Reason == "four_winds" && same.Outcome == (true, true, false) &&
            same.Scores.SequenceEqual(new[] { 24000, 25000, 25000, 25000 }) &&
            same.End.GetProperty("pot").GetInt32() == 1, "four identical winds with riichi stick");
        var different = new Scenario().At(52, "1z").At(53, "1z").At(54, "1z").At(55, "2z");
        different.Play(_ => null);
        Check(different.Reason == "exhaustive", "different winds");
        var dragon = new Scenario().At(52, "5z").At(53, "5z").At(54, "5z").At(55, "5z");
        dragon.Play(_ => null);
        Check(dragon.Reason == "exhaustive", "dragons are not winds");
        var broken = new Scenario().Hand(0, "3m 3m 3m").At(52, "3m").At(132, "2z")
            .At(53, "2z").At(54, "2z").At(55, "2z");
        broken.Play(r => r.request_id == 1 ? "ankan" : null);
        Check(broken.Reason == "exhaustive", "interrupted first cycle");
    }

    static void Exhaustive()
    {
        for (int count = 0; count <= 4; count++)
        {
            var game = new Scenario();
            for (int seat = 0; seat < 4; seat++)
            {
                string pair = $"{seat + 2}z";
                game.Hand(seat, seat < count ? $"{Ready} {pair} {pair}" : Noten);
                game.At(52 + seat, seat == 0 ? "0s" : "5s");
            }
            game.Play(_ => null);
            Check(game.Reason == "exhaustive" && game.Outcome == (count > 0, true, count > 0),
                "tenpai dealer repeats");
            Check(game.End.GetProperty("revealed").GetArrayLength() == count &&
                game.End.GetProperty("tenpai").GetArrayLength() == count, "tenpai hands only");
            for (int seat = 0; seat < 4; seat++)
            {
                int delta = count is 0 or 4 ? 0 : seat < count ? 3000 / count : -3000 / (4 - count);
                Check(game.Scores[seat] == 25000 + delta, $"noten transfer with {count} ready");
            }
        }
    }

    static void Nagashi()
    {
        var outside = Tiles.Codes.Where(code => Tiles.IsOutside(Tiles.Index(code)))
            .SelectMany(code => Enumerable.Repeat(code, 4)).ToArray();

        Scenario Run(bool dealer, bool child, bool ready, bool enabled = true, WaremeRules? wareme = null)
        {
            var game = new Scenario { Honba = 2, InitialPot = 1, Scores = [24000, 25000, 25000, 25000],
                Rules = new RuleOptions { nagashi_mangan = enabled, wareme = wareme ?? new() } }
                .Hand(0, ready ? "2m 3m 4m 2p 3p 4p 2s 3s 4s 6s 7s 8p 8p" : Noten)
                .At(54, "0s").At(55, "5s");
            int i = 0;
            if (!dealer) game.At(52, "5s");
            if (!child) game.At(53, "5s");
            for (int index = 52; index < 122; index += 4)
            {
                if (dealer) game.At(index, outside[i++]);
                if (child) game.At(index + 1, outside[i++]);
            }
            game.Play(_ => null);
            Check(game.Reason == (enabled ? "nagashi_mangan" : "exhaustive") && game.Outcome == (ready, true, ready) &&
                game.End.GetProperty("pot").GetInt32() == 1, "nagashi is a draw, tenpai determines repeat");
            return game;
        }

        Check(Run(true, false, false).Scores.SequenceEqual(new[] { 36000, 21000, 21000, 21000 }),
            "dealer nagashi without honba");
        Check(Run(false, true, true).Scores.SequenceEqual(new[] { 20000, 33000, 23000, 23000 }),
            "child nagashi without noten transfer");
        var disabled = Run(true, false, true, false);
        Check(disabled.End.GetProperty("nagashi").GetArrayLength() == 0 && disabled.Scores[0] == 27000,
            "nagashi off uses normal tenpai payments");
        var marked = new WaremeRules(WaremeMode.Quadruple, WaremeMethod.Fixed, 0);
        Check(Run(true, false, false, wareme: marked).Scores[0] == 36000, "nagashi default exclusion");
        Check(Run(true, false, false, wareme: marked with { apply_nagashi = true }).Scores[0] == 72000,
            "nagashi quadruple");
        var both = Run(true, true, false);
        Check(both.Scores.SequenceEqual(new[] { 32000, 29000, 19000, 19000 }) &&
            both.End.GetProperty("nagashi").GetArrayLength() == 2, "simultaneous nagashi");

        var called = new Scenario().Hand(1, "2m 3m 6m").At(52, "1m").At(53, "5s").At(54, "5s");
        for (int i = 0; i < 17; i++) called.At(55 + i * 4, outside[i + 1]);
        called.Play(r => r.request_id == 2 ? "chi" : null);
        Check(called.Reason == "exhaustive" && called.Events("meld").Count() == 1,
            "one called discard disqualifies nagashi");
    }

    public static void Run()
    {
        NineTerminals();
        FourWinds();
        Exhaustive();
        Nagashi();
        Console.WriteLine("Abortive, exhaustive and nagashi draw scenarios passed");
    }
}
