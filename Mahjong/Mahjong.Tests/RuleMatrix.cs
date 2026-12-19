// Each column starts with a value that enables its dependent options.
// Only pairs of simultaneously selectable values count toward coverage.
static class RuleMatrix
{
    sealed record Column(string Name, int Size, Func<int[], bool> Enabled);
    readonly record struct Pair(int A, int X, int B, int Y);
    static readonly decimal[] Awards = [5, 0, 10, 0.1m, 8.5m, 999.9m];

    public static RuleOptions[] Create()
    {
        var columns = new List<Column>();
        int Add(string name, int size = 2, Func<int[], bool>? enabled = null)
        {
            columns.Add(new(name, size, enabled ?? (_ => true)));
            return columns.Count - 1;
        }
        int league = Add("m_league"), red = Add("red"), open = Add("open"), ippatsu = Add("ippatsu"),
            nagashi = Add("nagashi"), kiriage = Add("kiriage"), counted = Add("counted", 4), wind = Add("wind");
        int ron = Add("ron", 3), honba = Add("honba", 3, x => x[ron] != 2),
            share = Add("share", 2, x => x[ron] != 2), dealer = Add("dealer", 2, x => x[ron] != 2),
            rotate = Add("rotate", 2, x => x[ron] == 0), triple = Add("triple", 3, x => x[ron] == 0);
        int limit = Add("limit", 3), minimum = Add("minimum", 3),
            immediate = Add("immediate", 2, x => x[limit] != 2), award = Add("award", Awards.Length, x => x[limit] != 2),
            ronSplit = Add("ronSplit", 4, x => x[limit] != 2 && x[award] != 1 && x[ron] != 2),
            nagashiSplit = Add("nagashiSplit", 4, x => x[limit] != 2 && x[award] != 1 && x[nagashi] == 0);
        int nine = Add("nine", 3), threshold = Add("threshold", 3, x => x[nine] != 2),
            first = Add("first", 4), riichi = Add("riichi"), kans = Add("kans", 3),
            timing = Add("timing", 3, x => x[kans] != 2);
        int Policy(int trigger)
        {
            bool Enabled(int[] x) => x[trigger] != columns[trigger].Size - 1;
            int d = Add(columns[trigger].Name + ".dealer", 3, Enabled);
            Add(columns[trigger].Name + ".honba", 3, Enabled);
            return d;
        }
        int terminals = Policy(nine), discards = Policy(first), sticks = Policy(riichi), kan = Policy(kans);
        int renhou = Add("renhou", 5), stack = Add("stack", 2, x => x[renhou] == 0),
            pin = Add("pin"), man = Add("man"), sou = Add("sou");
        bool Wheel(int[] x) => x[pin] * x[man] * x[sou] == 0;
        int range = Add("range", 3, Wheel), value = Add("value", 3, Wheel),
            wheelStack = Add("wheelStack", 2, x => Wheel(x) && x[value] != 2);
        int mode = Add("wareme", 4), method = Add("method", 3, x => x[mode] != 3),
            seat = Add("seat", 4, x => x[mode] != 3 && x[method] == 0),
            keep = Add("keep", 2, x => x[mode] != 3 && (x[mode] == 0 || x[method] != 0)),
            applyHonba = Add("applyHonba", 2, x => x[mode] != 3),
            applyNagashi = Add("applyNagashi", 2, x => x[mode] != 3 && x[nagashi] == 0),
            applyNoten = Add("applyNoten", 2, x => x[mode] != 3);

        RuleOptions Decode(int[] x)
        {
            bool On(int i) => x[i] == 0;
            AbortPolicy Abort(int i) => new((DealerChange)x[i], (HonbaChange)x[i + 1]);
            var rules = new RuleOptions
            {
                m_league = On(league), red_fives = On(red), open_tanyao = On(open), ippatsu = On(ippatsu),
                nagashi_mangan = On(nagashi), kiriage_mangan = On(kiriage),
                counted_yakuman = (CountedYakuman)(3 - x[counted]), double_wind_pair_fu = On(wind) ? 4 : 2,
                ron = new((RonMode)((x[ron]+1)%3), (Split)x[honba], On(share), On(dealer), On(rotate), (HonbaChange)x[triple]),
                bust = new((BustLimit)(2-x[limit]), (Minimum)((x[minimum]+1)%3), On(immediate),
                    Awards[x[award]], (Split)x[ronSplit], (Split)x[nagashiSplit]),
                draws = new()
                {
                    nine = (NineMode)(2-x[nine]), threshold = 9+x[threshold], first = (FirstDiscards)(3-x[first]),
                    four_riichi = On(riichi), kans = (KanDraw)(2-x[kans]), timing = (KanTiming)x[timing],
                    terminals = Abort(terminals), discards = Abort(discards), riichi = Abort(sticks), kan = Abort(kan)
                },
                local = new((Renhou)(4-x[renhou]), On(stack), On(pin), On(man), On(sou),
                    (WheelRange)x[range], (WheelValue)(2-x[value]), On(wheelStack)),
                wareme = new(new[] { WaremeMode.Big, WaremeMode.Normal, WaremeMode.Quadruple, WaremeMode.Off }[x[mode]],
                    (WaremeMethod)(2-x[method]), x[seat], On(keep), On(applyHonba), On(applyNagashi), On(applyNoten))
            };
            rules.Validate();
            return rules;
        }

        IEnumerable<Pair> Pairs(int[] x)
        {
            var active = Enumerable.Range(0, columns.Count).Where(i => columns[i].Enabled(x)).ToArray();
            foreach (int b in active)
                foreach (int a in active)
                    if (a < b) yield return new(a, x[a], b, x[b]);
        }

        // A free riichi minimum requires bust off. For keep + non-big wareme use dice.
        var missing = new Dictionary<Pair, int[]>();
        for (int b = 1; b < columns.Count; b++)
        for (int a = 0; a < b; a++)
        for (int i = 0; i < columns[a].Size; i++)
        for (int j = 0; j < columns[b].Size; j++)
        {
            var x = new int[columns.Count];
            x[a] = i;
            x[b] = j;
            if (x[minimum] == 2) x[limit] = 2;
            if (b == keep && a == mode && i != 0) x[method] = 2;
            if (x[a] == i && columns[a].Enabled(x) && columns[b].Enabled(x))
                missing.Add(new(a, i, b, j), x);
        }
        int total = missing.Count;
        // Pin the reviewed v6 coverage. A change to dependencies must be audited.
        if (columns.Count != 49 || total != 9042)
            throw new InvalidDataException($"Unexpected rule domains: {columns.Count} fields, {total} pairs");
        var rows = new List<RuleOptions> { RuleOptions.Default };
        void Take(int[] x)
        {
            rows.Add(Decode(x));
            foreach (var p in Pairs(x)) missing.Remove(p);
        }
        Take(new int[columns.Count]);
        var random = new Random(20261215);
        while (missing.Count > 0)
        {
            var best = missing.First().Value;
            int score = Pairs(best).Count(missing.ContainsKey);
            for (int n = 0; n < 96; n++)
            {
                var x = columns.Select(c => random.Next(c.Size)).ToArray();
                if (x[minimum] == 2) x[limit] = 2;
                int hits = Pairs(x).Count(missing.ContainsKey);
                if (hits > score) (best, score) = (x, hits);
            }
            if (score == 0) throw new InvalidDataException($"Unreachable pair {missing.First().Key}");
            Take(best);
        }
        Console.WriteLine($"Rules: {columns.Count} fields, {total} active value pairs, {rows.Count} profiles including default");
        return rows.ToArray();
    }
}
