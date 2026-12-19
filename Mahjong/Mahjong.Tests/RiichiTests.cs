using static Scenario;

static class RiichiTests
{
    // Waits on 2s and 5s. The first concealed tile is discarded in the wait-change test.
    const string Ready = "4s 3s 1m 2m 3m 4p 5p 6p 7z 7z 7z 1z 1z";
    const string Pinfu = "1m 2m 3m 7p 8p 2s 3s 4s 6s 7s 8s";

    static Request Draw(Scenario game, int index) => game.Requests.Single(r => r.state.self.drawn_tile?.id == index);

    static void OwnDiscards()
    {
        var called = new Scenario().Hand(0, Ready).Hand(1, "5s 5s 2s")
            .At(52, "0s").At(53, "8p").At(54, "7p").At(55, "2s");
        called.Play(r => r.state.self.seat == 1 && Offers(r, "pon") ? "pon" :
            r.state.self.seat == 0 && Offers(r, "tsumo") && r.request_id > 1 ? "tsumo" : null);
        var draw = Draw(called, 55);
        Check(draw.state.players[0].river.Single().called && draw.state.self.furiten.discard, "called red five still counts");
        Check(!called.Requests.Any(r => r.state.self.seat == 0 && Offers(r, "ron")) &&
            called.Reason == "tsumo", "discard furiten blocks all ron but allows tsumo");

        var change = new Scenario().Hand(0, Ready).At(52, "0s").At(53, "2s")
            .At(54, "8p").At(55, "7p").At(56, "3s").At(57, "1z");
        change.Play(r => r.state.self.drawn_tile?.id == 56 ? "discard" :
            r.state.self.seat == 0 && Offers(r, "ron") ? "ron" : null);
        Check(Draw(change, 56).state.self.furiten.discard, "red and regular five are equivalent");
        Check(change.Reason == "ron" && change.Requests.Last().state.target == "1z" &&
            !change.Requests.Last().state.self.furiten.active, "wait change clears discard furiten");

        var locked = new Scenario().Hand(0, Ready).At(52, "0s").At(53, "2s").At(54, "8p").At(55, "7p").At(56, "5s");
        locked.Play(r => r.request_id == 1 ? "riichi" : r.state.self.seat == 0 && Offers(r, "tsumo") ? "tsumo" : null);
        Check(locked.HasYaku("両立直") && Draw(locked, 56).state.self.furiten.discard &&
            !locked.Requests.Any(r => r.state.self.seat == 0 && Offers(r, "ron")), "furiten riichi and self draw");
    }

    static Scenario PassSetup() => new Scenario().Hand(0, Ready).At(52, "9p").At(53, "2s")
        .At(54, "5s").At(55, "1z").At(56, "8p").At(57, "5s").At(58, "3p").At(59, "4p").At(60, "2s");

    static void MissedWins()
    {
        var temporary = PassSetup();
        temporary.Play(r => r.state.self.seat == 0 && r.state.target == "5s" && Offers(r, "ron") ? "ron" : null);
        var seat = temporary.Requests.Where(r => r.state.self.seat == 0).ToArray();
        Check(seat.Single(r => r.state.target == "1z").state.self.furiten.temporary, "temporary furiten after pass");
        Check(!Draw(temporary, 56).state.self.furiten.active && temporary.Reason == "ron" &&
            seat.Count(r => Offers(r, "ron")) == 2, "temporary furiten ends on next draw");

        var permanent = PassSetup();
        permanent.Play(r => r.request_id == 1 ? "riichi" :
            r.state.self.seat == 0 && Offers(r, "tsumo") ? "tsumo" : null);
        Check(permanent.Requests.Count(r => r.state.self.seat == 0 && Offers(r, "ron")) == 1,
            "passing a riichi win blocks subsequent ron");
        var locked = Draw(permanent, 56);
        Check(locked.state.self.furiten.riichi && !locked.state.self.furiten.temporary &&
            locked.legal_actions.Single() is { action: "discard", tsumogiri: true }, "riichi lock and private flag");
        Check(Draw(permanent, 60).state.self.furiten.riichi && permanent.Reason == "tsumo" &&
            !permanent.HasYaku("一発"), "riichi pass still allows later tsumo");

        // Discard with no yaku on one side of a mixed wait is not a legal ron opportunity.
        var noYaku = new Scenario().Hand(0, "1m 2m 3m 1p 2p 3p 2s 3s 7m 8m 9m 5z 5z")
            .At(52, "9p").At(53, "4s").At(54, "1s");
        noYaku.Play(r => r.state.self.seat == 0 && Offers(r, "ron") ? "ron" : null);
        Check(noYaku.Reason == "ron" && noYaku.Requests.Last().state.target == "1s" &&
            noYaku.HasYaku("三色同順"), "no yaku does not trigger pass furiten");

        var call = new Scenario().Hand(0, Ready).At(52, "9p").At(53, "2s").At(54, "1z");
        call.Play(r => r.state.self.seat == 0 && Offers(r, "pon") && r.state.target == "1z" ? "pon" : null);
        Check(call.Requests.Single(r => r.phase == "after_call").state.self.furiten.temporary,
            "pon does not clear temporary furiten");

        var kan = new Scenario().Hand(1, "3m 3m").Hand(2, "4m 5m 4p 5p 6p 7s 8s 9s 6z 6z 6z 1z 1z")
            .At(52, "3m").At(53, "9p").At(54, "9p").At(55, "8p").At(56, "3m")
            .At(132, "6m").At(57, "8p").At(58, "6m");
        kan.Play(r => r.state.self.seat == 1 && Offers(r, "pon") && r.state.target == "3m" ? "pon" :
            Offers(r, "kakan") ? "kakan" : r.state.self.seat == 2 && r.state.target == "6m" && Offers(r, "ron") ? "ron" : null);
        Check(kan.Requests.Any(r => r.phase == "chankan" && r.state.self.seat == 2) &&
            kan.Reason == "ron" && Draw(kan, 57).request_id < kan.Requests.Last().request_id,
            "passed chankan blocks the immediate discard until the next draw");
    }

    static void Boundaries()
    {
        var league = new Scenario { Rules = RuleOptions.Default, Scores = [1000, -1000, 50000, 50000] }
            .Hand(1, Pinfu + " 4m 4m").Hand(0, Pinfu + " 6m 6m").At(120, "7z").At(121, "6z");
        league.Play(_ => null);
        Check(Offers(Draw(league, 53), "riichi") && Offers(Draw(league, 120), "riichi") &&
            !Offers(Draw(league, 121), "riichi"), "league riichi below zero and before last tile");
        var points = new Scenario { Scores = [1000, 999, 49001, 49000] }
            .Hand(0, Pinfu + " 4m 4m").Hand(1, Pinfu + " 6m 6m").At(52, "7z").At(53, "6z");
        points.Play(r => r.request_id == 1 ? "riichi" : null);
        Check(!Offers(Draw(points, 53), "riichi") && Draw(points, 53).state.players[0].score == 0,
            "1000 pays exactly one stick, 999 cannot declare");
        Check(points.Events("riichi").Count() == 1 && points.End.GetProperty("pot").GetInt32() == 1, "one deposit");
        var late = new Scenario().Hand(1, Pinfu + " 4m 4m").Hand(2, Pinfu + " 6m 6m")
            .At(117, "7z").At(118, "6z");
        late.Play(_ => null);
        Check(Offers(Draw(late, 117), "riichi") && !Offers(Draw(late, 118), "riichi"), "four vs three tiles left");

        var first = new Scenario().Hand(0, Ready).At(52, "9p").At(53, "2s");
        first.Play(r => r.request_id == 1 ? "riichi" : r.state.self.seat == 0 && Offers(r, "ron") ? "ron" : null);
        Check(first.HasYaku("両立直") && first.HasYaku("一発") &&
            first.Requests.Last().state.players[0] is { riichi_level: 2, ippatsu: true }, "uninterrupted first cycle");
        var disabled = new Scenario { Rules = new RuleOptions { ippatsu = false } }
            .Hand(0, Ready).At(52, "9p").At(53, "2s");
        disabled.Play(r => r.request_id == 1 ? "riichi" : r.state.self.seat == 0 && Offers(r, "ron") ? "ron" : null);
        Check(disabled.HasYaku("両立直") && !disabled.HasYaku("一発") &&
            disabled.Requests.All(r => !r.state.players[0].ippatsu), "no ippatsu in score or snapshot");
        var normal = new Scenario().Hand(0, Ready).At(52, "8p").At(53, "9p").At(54, "1p").At(55, "1s")
            .At(56, "9m").At(57, "5s");
        normal.Play(r => r.state.self.drawn_tile?.id == 56 ? "riichi" :
            r.state.self.seat == 0 && Offers(r, "ron") ? "ron" : null);
        Check(normal.HasYaku("立直") && normal.HasYaku("一発") && !normal.HasYaku("両立直"), "ordinary riichi");

        var interrupted = new Scenario().Hand(0, "6z 6z 6z").Hand(1, Pinfu + " 4m 4m")
            .At(52, "6z").At(132, "5z").At(53, "9m").At(54, "9p");
        interrupted.Play(r => r.request_id == 1 ? "ankan" : r.state.self.drawn_tile?.id == 53 ? "riichi" :
            r.state.self.seat == 1 && Offers(r, "ron") ? "ron" : null);
        Check(interrupted.HasYaku("立直") && !interrupted.HasYaku("両立直"), "first discard after kan is ordinary riichi");
    }

    static Scenario FourHands(RuleOptions? rules = null) => new Scenario { Rules = rules ?? RuleOptions.Legacy }
        .Hand(0, Pinfu + " 4m 4m").Hand(1, Pinfu + " 6m 6m")
        .Hand(2, Pinfu + " 7m 7m").Hand(3, Pinfu + " 8m 8m");

    static void DeclarationClaims()
    {
        var all = FourHands().At(52, "5z").At(53, "5z").At(54, "6z").At(55, "6z");
        all.Play(r => r.phase == "draw" ? "riichi" : null);
        Check(all.Reason == "four_riichi" && all.Outcome == (true, true, false) &&
            all.End.GetProperty("pot").GetInt32() == 4 && all.Scores.All(s => s == 24000), "four declarations carry over");

        var blocked = FourHands().At(52, "5z").At(53, "5z").At(54, "6z").At(55, "9p");
        blocked.Play(r => r.phase == "draw" ? "riichi" :
            r.state.self.seat == 0 && Offers(r, "ron") ? "ron" : null);
        var fourth = blocked.Requests.Last().state.players[3];
        Check(fourth is { riichi_pending: true, riichi: false, score: 25000 } && blocked.Events("riichi").Count() == 3,
            "ron on fourth declaration prevents deposit");
        Check(blocked.Reason == "ron" && blocked.End.GetProperty("details")[0].GetProperty("riichi_sticks").GetInt32() == 3,
            "ron precedes four riichi");

        var head = FourHands(RuleOptions.Default).At(52, "9p");
        head.Play(r => r.request_id == 1 ? "riichi" : "ron");
        var details = head.End.GetProperty("details");
        Check(head.Reason == "ron" && details.GetArrayLength() == 1 && details[0].GetProperty("winner").GetInt32() == 1,
            "league head bump");
        var continuePlay = FourHands(RuleOptions.Default).At(52, "5z").At(53, "5z").At(54, "6z").At(55, "6z");
        continuePlay.Play(r => Offers(r, "riichi") ? "riichi" : null);
        Check(continuePlay.Reason == "exhaustive" && continuePlay.Events("riichi").Count() == 4, "four riichi continue");
        var triple = FourHands().At(52, "9p");
        triple.Play(r => r.request_id == 1 ? "riichi" : "ron");
        Check(triple.Reason == "triple_ron" && triple.Outcome == (true, true, false) &&
            triple.Scores.All(s => s == 25000) && !triple.Events("riichi").Any(), "triple ron on declaration");

        var two = FourHands().At(52, "9p");
        two.Play(r => r.request_id == 1 ? "riichi" : r.state.self.seat == 2 ? "pass" : "ron");
        Check(two.Reason == "ron" && two.End.GetProperty("details").GetArrayLength() == 2 &&
            !two.Events("riichi").Any(), "double ron on declaration");
    }

    public static void Run()
    {
        OwnDiscards();
        MissedWins();
        Boundaries();
        DeclarationClaims();
        Console.WriteLine("Furiten and riichi scenarios passed");
    }
}
