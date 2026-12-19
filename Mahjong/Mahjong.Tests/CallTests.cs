using System.Text.Json;
using static Scenario;

static class CallTests
{
    static void CandidateRules()
    {
        var hand = new List<Tile> { new(1, "4p"), new(2, "0p"), new(3, "5p"), new(4, "7s") };
        var options = new List<Choice>();
        CallRules.AddReactions(options, hand, "3p", 4, true, true);
        Check(options.Count == 2 && options.All(c => c.forbidden!.SequenceEqual(new[] { "3p", "6p" })),
            "red chi and kuikae");
        options.Clear();
        CallRules.AddReactions(options, hand, "3p", 4, false, true);
        Check(options.Count == 0, "chi only from previous seat");
        hand.Add(new(5, "5p"));
        CallRules.AddReactions(options, hand, "5p", 4, false, true);
        Check(options.Count(c => c.action == "pon") == 2 && options.Single(c => c.action == "daiminkan").tile_ids!.Length == 3,
            "red pon and daiminkan");
        options.Clear();
        CallRules.AddReactions(options, [new(1,"4m"), new(2,"5m"), new(3,"6m"), new(4,"3m")], "3m", 0, true, false);
        Check(options.Count == 0, "no legal post-chi discard");
        Check(Tiles.CanKanAfterRiichi(Tiles.Counts("1z 1z 1z 1m 2m 3m 4p 5p 6p 7s 8s 4z 4z".Split()), 27, []),
            "riichi kan preserves waits");
        Check(!Tiles.CanKanAfterRiichi(Tiles.Counts("1m 1m 1m 2m 2m 2m 3m 3m 3m 7s 8s 4z 4z".Split()), 0, []),
            "riichi kan changes alternate decomposition");
        Check(Tiles.WinningTiles(Tiles.Counts(["2p"]), new Meld(["2p","2p","2p"], 2),
            new Meld(["3s","4s","5s"], 2), new Meld(["1s","2s","3s"], 2),
            new Meld(["1z","1z","1z"], 3)).Length == 0, "no fifth copy after pon");
    }

    static Scenario Competition() => new Scenario().At(52, "3m").Hand(1, "1m 2m").Hand(2, "3m 3m")
        .Hand(3, "1m 2m 4p 5p 6p 7s 8s 9s 6z 6z 6z 1z 1z");

    static void Priority()
    {
        var win = Competition();
        win.Play(r => r.phase == "reaction" && r.state.target == "3m" ? r.state.self.seat switch
        {
            1 => "chi", 2 => "pon", 3 => "ron", _ => null
        } : null);
        Check(!win.Events("meld").Any() && win.HasYaku("發"), "ron overrides chi and pon");
        var pon = Competition();
        pon.Play(r => r.phase == "reaction" && r.state.target == "3m" && r.state.players[0].river.Count == 1
            ? r.state.self.seat switch { 1 => "chi", 2 => "pon", _ => null } : null);
        var post = pon.Requests.First(r => r.phase == "after_call");
        Check(post.state.self.seat == 2 && post.state.self.drawn_tile == null &&
            post.legal_actions.All(a => a.action == "discard"), "pon priority and no draw");
        Check(post.state.players[0].river[0].called && post.state.unseen_tile_counts["3m"] == 1, "called tile counted once");
        var chi = Competition();
        chi.Play(r => r.request_id == 2 ? "chi" : null);
        var after = chi.Requests.First(r => r.phase == "after_call");
        Check(after.state.self.seat == 1 && after.state.players[1].melds[0].from_seat == 0, "chi source");
        Check(chi.Requests.Where(r => r.state.self.seat == 1).All(r => !Offers(r, "riichi")), "open hand cannot riichi");
    }

    static Scenario AddedKan() => new Scenario().Hand(1, "3m 3m").At(52, "3m").At(56, "3m")
        .Hand(2, "1m 2m 4p 5p 6p 7s 8s 9s 2z 2z 2z 1z 1z");

    static string? DeclareAddedKan(Request r)
    {
        if (r.state.self.seat == 1 && r.state.target == "3m" && Offers(r, "pon")) return "pon";
        return Offers(r, "kakan") ? "kakan" : null;
    }

    static void Robbing()
    {
        var robbed = AddedKan();
        robbed.Play(r => r.phase == "chankan" && r.state.self.seat == 2 ? "ron" : DeclareAddedKan(r));
        Check(robbed.Requests.Any(r => r.state.pending_kan == "kakan") &&
            robbed.HasYaku("槍槓") && !robbed.Events("dora").Any() && robbed.Events("meld").Count() == 1,
            "chankan cancels upgrade");
        var added = AddedKan();
        added.Play(DeclareAddedKan);
        var state = added.Requests.First(r => r.state.self.drawn_tile?.id == 132).state;
        var upgraded = state.players[1].melds.Single();
        Check(upgraded.action == "kakan" && upgraded.from_seat == 0 && upgraded.discard_index == 0 &&
            upgraded.tiles.Length == 4 && state.unseen_tile_counts["3m"] == 0, "pon upgraded in place");
        var orphan = new Scenario().Hand(0, "1m 1m 1m").At(52, "1m")
            .Hand(1, "9m 1p 9p 1s 9s 1z 2z 3z 4z 5z 6z 7z 7z");
        orphan.Play(r => r.request_id == 1 ? "ankan" : r.phase == "chankan" ? "ron" : null);
        Check(orphan.HasYaku("国士無双") && !orphan.Events("meld").Any(), "kokushi robs ankan");
        var closed = new Scenario().Hand(0, "3m 3m 3m").At(52, "3m")
            .Hand(1, "1m 2m 4p 5p 6p 7s 8s 9s 6z 6z 6z 1z 1z");
        closed.Play(r => r.request_id == 1 ? "ankan" : null);
        Check(!closed.Requests.Any(r => r.phase == "chankan"), "ordinary hand cannot rob ankan");
    }

    static void WallAndKans()
    {
        var open = new Scenario().At(52, "5z").Hand(1, "5z 5z 5z 1m 2m 3m 4p 5p 6p 7s 8s 2z 2z")
            .At(132, "9s").At(128, "4z");
        open.Play(r => Offers(r, "daiminkan") ? "daiminkan" : Offers(r, "tsumo") ? "tsumo" : null);
        var replacement = open.Requests.Last();
        var wall = JsonSerializer.SerializeToElement(replacement.state.wall);
        Check(replacement.state.rinshan && wall.GetProperty("live_tiles_remaining").GetInt32() == 68 &&
            wall.GetProperty("rinshan_draws_remaining").GetInt32() == 3, "replacement wall");
        Check(open.HasYaku("嶺上開花") && open.HasYaku("白") &&
            open.Events("dora").Single().GetProperty("indicator").GetString() == "4z", "rinshan and instant dora");
        var single = new Scenario().Hand(0, "1m 1m 1m 2m 2m 2m 3m 3m 3m 4m 4m 4m 1p")
            .At(52, "1m").At(132, "2m").At(133, "3m").At(134, "4m").At(135, "1p");
        single.Play(r => Offers(r, "ankan") ? "ankan" : Offers(r, "tsumo") ? "tsumo" : null);
        Check(single.HasYaku("四槓子") && single.Events("dora").Count() == 4, "single player four kans");
        var split = new Scenario().Hand(0, "1m 1m 1m 2m 2m 2m 3m 3m 3m 1p 2p 3p 4p")
            .At(52, "1m").At(132, "2m").At(133, "3m").Hand(1, "4s 4s 4s").At(53, "4s");
        split.Play(r => Offers(r, "ankan") ? "ankan" : null);
        Check(split.End.GetProperty("reason").GetString() == "four_kans" && split.Events("dora").Count() == 3,
            "fourth kan aborts with multiple callers");
    }

    static void RiichiAndVisibility()
    {
        const string ready = "1z 1z 1z 1m 2m 3m 4p 5p 6p 7s 8s 4z 4z";
        var kan = new Scenario().Hand(0, ready).At(52, "9p").At(53, "7z").At(54, "7z")
            .At(55, "7z").At(56, "1z").At(132, "9s").At(129, "4z");
        kan.Play(r => r.request_id == 1 ? "riichi" : Offers(r, "ankan") ? "ankan" :
            r.state.rinshan ? "tsumo" : null);
        Check(kan.HasYaku("両立直") && !kan.HasYaku("一発") && kan.HasYaku("嶺上開花") &&
            kan.HasYaku("裏ドラ") && kan.End.GetProperty("details")[0].GetProperty("ura_indicators").GetArrayLength() == 2,
            "riichi kan cancels ippatsu and adds ura");

        var pon = new Scenario().Hand(0, ready).At(52, "9p").Hand(1, "9p 9p 9s");
        pon.Play(r => r.request_id == 1 ? "riichi" : Offers(r, "pon") && r.state.self.seat == 1 ? "pon" :
            Offers(r, "ron") && r.state.self.seat == 0 ? "ron" : null);
        Check(pon.HasYaku("両立直") && !pon.HasYaku("一発") && pon.End.GetProperty("pot").GetInt32() == 0,
            "pon on riichi discard cancels ippatsu but preserves riichi");

        var red = new Scenario().Hand(0, "0p 5p 5p").At(52, "5p");
        red.Play(r => r.request_id == 1 ? "ankan" : null);
        var owner = red.Requests.First(r => r.state.rinshan).state;
        var viewer = red.Requests.First(r => r.state.self.seat == 1).state;
        Check(owner.players[0].melds.Single().tiles.Contains("0p") &&
            viewer.players[0].melds.Single().tiles.All(t => t == "5p") &&
            viewer.unseen_tile_counts["5p"] == 0, "other seats see the type of ankan only");

        var last = new Scenario().Hand(1, "6p 6p 6p").At(121, "6p");
        last.Play(_ => null);
        var final = last.Requests.First(r => r.state.self.drawn_tile?.id == 121);
        Check(!Offers(final, "ankan") && last.Requests.Where(r => r.request_id > final.request_id)
            .All(r => r.legal_actions.All(a => a.action is "ron" or "pass")), "last tile restrictions");
    }

    public static void Run()
    {
        CandidateRules();
        Priority();
        Robbing();
        WallAndKans();
        RiichiAndVisibility();
        Console.WriteLine("Call and kan scenarios passed");
    }
}
