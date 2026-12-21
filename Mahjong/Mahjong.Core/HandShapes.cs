public enum WaitKind { Ryanmen, Kanchan, Penchan, Shanpon, Tanki, Kokushi, KokushiThirteen }
public enum HandKind { Standard, SevenPairs, Orphans }

// Fixed melds are in declaration order. For an added kan, retain the original pon's position and source.
public record Meld(string[] Tiles, int? FromSeat = null, bool AddedKan = false);

internal readonly record struct Block(int Tile, bool Sequence, bool Open = false, bool Kan = false)
{
    public bool Contains(int tile) => Sequence ? tile >= Tile && tile <= Tile + 2 : Tile == tile;

    public WaitKind WaitFor(int tile)
    {
        if (!Sequence) return WaitKind.Shanpon;
        if (tile == Tile + 1) return WaitKind.Kanchan;
        if (Tile % 9 == 0 && tile == Tile + 2 || Tile % 9 == 6 && tile == Tile)
            return WaitKind.Penchan;
        return WaitKind.Ryanmen;
    }

    public static Block Parse(Meld meld)
    {
        var tiles = meld.Tiles.Select(Tiles.Index).OrderBy(x => x).ToArray();
        bool open = meld.FromSeat.HasValue;
        if (tiles.Length == 3 && open && tiles[0] < 27 && tiles[0] % 9 <= 6 &&
            tiles[1] == tiles[0] + 1 && tiles[2] == tiles[0] + 2)
            return new Block(tiles[0], true, true);
        if ((tiles.Length == 4 || tiles.Length == 3 && open) && tiles[0] == tiles[tiles.Length - 1])
            return new Block(tiles[0], false, open, tiles.Length == 4);
        throw new ArgumentException("Invalid fixed meld");
    }
}

internal record HandShape(HandKind Kind, WaitKind Wait, int Pair, Block[] Blocks)
{
    // A ron-completed triplet is open for fu and concealed-triplet yaku only.
    public static IEnumerable<HandShape> Enumerate(int[] counts, Block[] fixedBlocks, int win, bool tsumo)
    {
        if (fixedBlocks.Length == 0)
        {
            if (counts.Count(n => n == 2) == 7)
                yield return new(HandKind.SevenPairs, WaitKind.Tanki, -1, []);
            if (Enumerable.Range(0, 34).Where(Tiles.IsOutside).All(i => counts[i] > 0) && counts.Contains(2))
            {
                var wait = counts[win] == 2 ? WaitKind.KokushiThirteen : WaitKind.Kokushi;
                yield return new(HandKind.Orphans, wait, -1, []);
                yield break;
            }
        }

        var blocks = new List<Block>(fixedBlocks);
        for (int pair = 0; pair < counts.Length; pair++)
        {
            if (counts[pair] < 2) continue;
            counts[pair] -= 2;
            foreach (var sets in Split(counts, blocks))
            {
                if (win == pair) yield return new(HandKind.Standard, WaitKind.Tanki, pair, sets);
                for (int i = fixedBlocks.Length; i < sets.Length; i++)
                {
                    var block = sets[i];
                    if (!block.Contains(win)) continue;
                    if (i > fixedBlocks.Length && sets[i - 1] == block) continue;
                    var assigned = sets.ToArray();
                    if (!tsumo && !block.Sequence) assigned[i] = block with { Open = true };
                    yield return new(HandKind.Standard, block.WaitFor(win), pair, assigned);
                }
            }
            counts[pair] += 2;
        }
    }

    static IEnumerable<Block[]> Split(int[] counts, List<Block> blocks)
    {
        int first = Array.FindIndex(counts, n => n > 0);
        if (first < 0)
        {
            if (blocks.Count == 4) yield return blocks.ToArray();
            yield break;
        }

        if (counts[first] >= 3)
        {
            counts[first] -= 3;
            blocks.Add(new Block(first, false));
            foreach (var result in Split(counts, blocks)) yield return result;
            blocks.RemoveAt(blocks.Count - 1);
            counts[first] += 3;
        }
        if (first < 27 && first % 9 <= 6 && counts[first + 1] > 0 && counts[first + 2] > 0)
        {
            for (int i = first; i <= first + 2; i++) counts[i]--;
            blocks.Add(new Block(first, true));
            foreach (var result in Split(counts, blocks)) yield return result;
            blocks.RemoveAt(blocks.Count - 1);
            for (int i = first; i <= first + 2; i++) counts[i]++;
        }
    }
}
