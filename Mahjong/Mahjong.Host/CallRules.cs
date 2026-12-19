public static class CallRules
{
    public static void AddReactions(List<Choice> options, List<Tile> hand, string target,
        int discardIndex, bool nextSeat, bool canKan)
    {
        int called = Tiles.Index(target);
        var matches = hand.Where(t => Tiles.Index(t.code) == called).ToArray();
        if (canKan && matches.Length == 3)
            options.Add(new(options.Count + 1, "daiminkan", tile_ids: matches.Select(t => t.id).ToArray(),
                discard_index: discardIndex));

        // Equivalent copies share a candidate. A red five and an ordinary five are distinct.
        var seen = new HashSet<(string, string)>();
        var sorted = hand.OrderBy(t => t.code, StringComparer.Ordinal).ToArray();
        for (int i = 0; i < sorted.Length; i++)
        for (int j = i + 1; j < sorted.Length; j++)
        {
            var left = sorted[i];
            var right = sorted[j];
            int a = Tiles.Index(left.code), b = Tiles.Index(right.code);
            string action;
            List<string> forbidden = [Tiles.Codes[called]];
            if (a == called && b == called) action = "pon";
            else
            {
                if (!nextSeat || called >= 27 || a / 9 != called / 9 || b / 9 != called / 9 ||
                    a == b || a == called || b == called) continue;
                int low = Math.Min(a, b), high = Math.Max(a, b);
                if (Math.Max(high, called) - Math.Min(low, called) != 2) continue;
                action = "chi";
                if (called < low && high % 9 < 8) forbidden.Add(Tiles.Codes[high + 1]);
                if (called > high && low % 9 > 0) forbidden.Add(Tiles.Codes[low - 1]);
            }
            if (!seen.Add((left.code, right.code))) continue;
            if (!hand.Any(t => t != left && t != right && !forbidden.Contains(Tiles.Codes[Tiles.Index(t.code)]))) continue;
            options.Add(new(options.Count + 1, action, tile_ids: [left.id, right.id],
                discard_index: discardIndex, forbidden: forbidden.ToArray()));
        }
    }

    public static void AddOwnKans(List<Choice> options, List<Tile> hand, Tile drawn,
        List<TableMeld> melds, bool ready)
    {
        var all = hand.Append(drawn).ToArray();
        foreach (var group in all.GroupBy(t => Tiles.Index(t.code)).Where(g => g.Count() == 4))
        {
            if (ready && (Tiles.Index(drawn.code) != group.Key ||
                !Tiles.CanKanAfterRiichi(Tiles.Counts(hand.Select(t => t.code)), group.Key, ForScoring(melds)))) continue;
            options.Add(new(options.Count + 1, "ankan", tile_ids: group.Select(t => t.id).ToArray()));
        }
        if (ready) return;
        for (int i = 0; i < melds.Count; i++)
        {
            if (melds[i].action != "pon") continue;
            int index = Tiles.Index(melds[i].tiles[0]);
            var fourth = all.FirstOrDefault(t => Tiles.Index(t.code) == index);
            if (fourth != null)
                options.Add(new(options.Count + 1, "kakan", tile_ids: [fourth.id], meld_index: i));
        }
    }

    public static Meld[] ForScoring(IEnumerable<TableMeld> melds) =>
        melds.Select(m => new Meld(m.tiles, m.from_seat, m.action == "kakan")).ToArray();

    public static TableMeld PublicMeld(TableMeld meld) => meld.action == "ankan"
        ? meld with { tiles = meld.tiles.Select(c => Tiles.Codes[Tiles.Index(c)]).ToArray() } : meld;

    public static bool IsKan(string action) => action is "ankan" or "kakan" or "daiminkan";
}
