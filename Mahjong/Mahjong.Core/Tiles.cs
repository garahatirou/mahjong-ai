public static class Tiles
{
    public static readonly string[] Codes = Enumerable.Range(0, 34).Select(i => $"{i % 9 + 1}{"mpsz"[i / 9]}").ToArray();
    public static int Index(string code) => "mpsz".IndexOf(code[1]) * 9 + (code[0] == '0' ? 4 : code[0] - '1');
    public static bool IsOutside(int tile) => tile >= 27 || tile % 9 is 0 or 8;
    public static string Dora(string code)
    {
        int i = Index(code);
        return Codes[i switch { 30 => 27, 33 => 31, < 27 when i % 9 == 8 => i - 8, _ => i + 1 }];
    }

    public static string[] Wall(Random rng, bool redFives = true)
    {
        var wall = Codes.SelectMany(code => Enumerable.Range(0, 4).Select(copy =>
            redFives && code[0] == '5' && code[1] != 'z' && copy == 0 ? "0" + code[1] : code)).ToArray();
        rng.Shuffle(wall);
        return wall;
    }

    public static int[] Counts(IEnumerable<string> tiles)
    {
        var counts = new int[34];
        foreach (var tile in tiles) counts[Index(tile)]++;
        return counts;
    }

    public static int Shanten(int[] counts, int fixedSets = 0)
    {
        int pairs = counts.Count(n => n >= 2);
        int best = 6 - pairs + Math.Max(0, 7 - counts.Count(n => n > 0));
        int orphans = 13;
        bool duplicate = false;
        for (int i = 0; i < 34; i++)
        {
            if (!IsOutside(i)) continue;
            if (counts[i] > 0) orphans--;
            if (counts[i] > 1) duplicate = true;
        }
        best = Math.Min(best, orphans - (duplicate ? 1 : 0));
        if (fixedSets > 0) best = 8;
        Visit(0, fixedSets, 0, 0);
        return best;

        void Visit(int i, int sets, int partials, int head)
        {
            while (i < 34 && counts[i] == 0) i++;
            if (i == 34)
            {
                best = Math.Min(best, 8 - 2 * sets - Math.Min(partials, 4 - sets) - head);
                return;
            }
            counts[i]--;
            if (counts[i] >= 2)
            {
                counts[i] -= 2;
                Visit(i, sets + 1, partials, head);
                counts[i] += 2;
            }
            if (counts[i] > 0)
            {
                counts[i]--;
                if (head == 0) Visit(i, sets, partials, 1);
                Visit(i, sets, partials + 1, head);
                counts[i]++;
            }
            if (i < 27)
            {
                for (int offset = 1; offset <= 2 && i % 9 + offset < 9; offset++)
                {
                    if (counts[i + offset] == 0) continue;
                    counts[i + offset]--;
                    if (offset == 2 && counts[i + 1] > 0)
                    {
                        counts[i + 1]--;
                        Visit(i, sets + 1, partials, head);
                        counts[i + 1]++;
                    }
                    Visit(i, sets, partials + 1, head);
                    counts[i + offset]++;
                }
            }
            Visit(i + 1, sets, partials, head);
            counts[i]++;
        }
    }

    // A nominal tenpai can require a fifth copy of a tile already held.
    public static int[] WinningTiles(int[] counts, params Meld[] melds)
    {
        if (counts.Sum() != 13 - 3 * melds.Length || Shanten(counts, melds.Length) != 0) return [];
        var used = Counts(melds.SelectMany(m => m.Tiles));
        return Improvements(counts, 0, melds.Length).Where(i => counts[i] + used[i] < 4).ToArray();
    }

    public static bool CanKanAfterRiichi(int[] beforeDraw, int drawn, Meld[] melds)
    {
        if (beforeDraw[drawn] != 3 || melds.Any(m => m.FromSeat.HasValue)) return false;
        var waits = WinningTiles(beforeDraw, melds);
        if (waits.Length == 0 || waits.Contains(drawn)) return false;
        var after = beforeDraw.ToArray();
        after[drawn] -= 3;
        var kan = new Meld(Enumerable.Repeat(Codes[drawn], 4).ToArray());
        if (!waits.SequenceEqual(WinningTiles(after, [.. melds, kan]))) return false;

        // Every pre-kan decomposition must already use those three tiles as a triplet.
        var blocks = melds.Select(Block.Parse).ToArray();
        foreach (var win in waits)
        {
            var complete = beforeDraw.ToArray();
            complete[win]++;
            if (HandShape.Enumerate(complete, blocks, win, true).Any(shape =>
                !shape.Blocks.Any(block => !block.Sequence && block.Tile == drawn))) return false;
        }
        return true;
    }

    public static IEnumerable<int> Improvements(int[] counts, int current, int fixedSets = 0)
    {
        for (int i = 0; i < 34; i++)
        {
            if (counts[i] >= 4) continue;
            counts[i]++;
            int next = Shanten(counts, fixedSets);
            counts[i]--;
            if (next < current) yield return i;
        }
    }
}
