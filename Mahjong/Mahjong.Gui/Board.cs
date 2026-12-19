using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace Mahjong.Gui;

sealed partial class TableSurface
{
    const double Cx = 680, Cy = 390;
    string roundTitle = "";

    void DrawTable(State s)
    {
        var round = JsonSerializer.SerializeToElement(s.round);
        int dealer = round.GetProperty("dealer_seat").GetInt32();
        string wind = round.GetProperty("wind").GetString() switch { "east" => "東", "south" => "南", _ => "西" };
        roundTitle = $"{wind}{"一二三四"[round.GetProperty("number").GetInt32() - 1]}局";
        int remaining = JsonSerializer.SerializeToElement(s.wall).GetProperty("live_tiles_remaining").GetInt32();
        var dora = JsonSerializer.SerializeToElement(s.dora);
        var indicators = dora.GetProperty("indicators").Deserialize<string[]>()!;
        Text("ドラ表示牌", 143, 104, 16, Mint, true);
        for (int i = 0; i < 5; i++) TileImage(i < indicators.Length ? indicators[i] : "back", 164 + i * 44, 151, 45);
        Text("ドラ   " + string.Join("  ", indicators.Select(t => TileName(Tiles.Dora(t)))), 144, 200, 16, Cream, true);

        // The next player sits to the viewer's right.
        for (int side = 0; side < 4; side++)
        {
            int id = (s.self.seat + side) % 4;
            Player p = s.players[id];
            string direction = "東南西北"[(id - dealer + 4) % 4].ToString();
            bool active = s.turn_seat == id;
            switch (side)
            {
                case 0: Score(p, direction, 26, 751, active); break;
                case 1: Score(p, direction, 1018, 350, active); break;
                case 2: Score(p, direction, 1018, 85, active); break;
                case 3: Score(p, direction, 142, 350, active); break;
            }

            dc.PushTransform(new RotateTransform(-90 * side, Cx, Cy));
            if (side != 0)
            {
                double y = Cy + (side == 2 ? 278 : 611);
                int slots = p.concealed_count + p.melds.Sum(m => m.tiles.Length);
                double w = Math.Min(side == 2 ? 34 : 29, ((side == 2 ? 550 : 470) - p.melds.Length * 10.0) / slots);
                double total = w * slots + p.melds.Length * 10;
                double left = Cx - total / 2;
                for (int i = 0; i < p.concealed_count; i++)
                {
                    TileImage(visibleHands?[id][i] ?? "back", left + w / 2, y, w * 1.04);
                    left += w;
                }
                foreach (var meld in p.melds)
                {
                    left += 10;
                    DrawMeld(meld, left, y, w, side);
                    left += w * meld.tiles.Length;
                }
            }
            DrawRiver(p, active && (eventName is "discard" or "reaction" or "riichi"));
            dc.Pop();
        }

        Box(Cx - 111, Cy - 95, 222, 201, "#46001116", 23);
        Box(Cx - 112, Cy - 99, 224, 198, "#0B292E", 22, "#609681", 2);
        Box(Cx - 104, Cy - 91, 208, 182, "#112F32", 17, "#9D905D", 1);
        if (s.wareme.dice is [int first, int second])
        {
            Text(roundTitle, Cx - 36, Cy - 54, 27, Cream, true, true, true);
            Die(Cx + 37, Cy - 54, first);
            Die(Cx + 70, Cy - 54, second);
        }
        else Text(roundTitle, Cx, Cy - 54, 33, Cream, true, true, true);
        Line(Cx - 72, Cy - 23, Cx + 72, Cy - 23, "#45645B");
        Text("残り", Cx - 60, Cy + 7, 15, Mint, true, true);
        Text(remaining.ToString(), Cx, Cy + 4, 36, Gold, true, true);
        Text("枚", Cx + 57, Cy + 7, 15, Mint, true, true);
        Line(Cx - 72, Cy + 31, Cx + 72, Cy + 31, "#45645B");
        Stick(Cx - 73, Cy + 57, false);
        Stick(Cx + 10, Cy + 57, true);
        Text(round.GetProperty("honba").ToString(), Cx - 24, Cy + 56, 18, Cream, true);
        Text(round.GetProperty("riichi_sticks").ToString(), Cx + 59, Cy + 56, 18, Cream, true);
        dc.PushTransform(new RotateTransform(-90 * ((s.turn_seat - s.self.seat + 4) % 4), Cx, Cy));
        Box(Cx - 36, Cy + 94, 72, 6, Gold, 3);
        dc.Pop();
    }

    void Die(double x, double y, int face)
    {
        Box(x - 14, y - 14, 28, 28, Cream, 5);
        if (face % 2 == 1) Dot(x, y, face == 1 ? 5 : 2.6, face == 1 ? "#C23730" : Ink);
        foreach (int side in new[] { -1, 1 })
        {
            if (face >= 2) Dot(x + side * 7, y - side * 7, 2.6, Ink);
            if (face >= 4) Dot(x + side * 7, y + side * 7, 2.6, Ink);
            if (face == 6) Dot(x + side * 7, y, 2.6, Ink);
        }
    }

    void Stick(double x, double y, bool red)
    {
        Box(x, y - 4, 38, 8, Cream, 3);
        if (red) Dot(x + 19, y, 3, "#C23730");
        else for (int i = 0; i < 4; i++) Dot(x + 10 + i * 6, y, 1.6, Ink);
    }

    void Score(Player p, string direction, double x, double y, bool active)
    {
        var w = state!.wareme;
        bool marked = w.enabled && w.seat == p.seat;
        string accent = w.big || w.multiplier == 4 ? "#FF8274" : "#FFAF54";
        bool ready = p.riichi || p.riichi_pending;
        Box(x, y + 4, 198, 78, "#43001618", 13);
        Box(x, y, 198, 78, active ? "#163C3B" : "#102F32", 13, marked ? accent : active ? Gold : "#437169", marked ? 3 : active ? 2 : 1);
        if (marked)
        {
            Box(x + 7, y - 13, 100, 23, accent, 6);
            Text($"{(w.big ? "大割れ目" : "割れ目")} ×{w.multiplier}", x + 57, y - 2, 14, Ink, true, true);
        }
        bool east = direction == "東";
        Box(x + 16, y + 17, 43, 44, east ? Gold : "#244A48", 10, east ? Gold : "#467067");
        Text(direction, x + 37.5, y + 38, 24, east ? Ink : Cream, true, true, true);
        Text(PlayerName(p.seat), x + 74, y + 21, 15, Mint, true, max: ready ? 55 : 116);
        Text(p.score.ToString("N0"), x + 73, y + 49, 26, Cream, true);
        if (ready)
        {
            Box(x + 133, y + 9, 55, 25, "#AC453F", 5);
            Text(p.riichi_pending ? "宣言中" : p.riichi_level == 2 ? "両立直" : "立直", x + 160, y + 21, 14, Cream, true, true);
        }
    }

    void DrawRiver(Player p, bool latest)
    {
        int rows = Math.Max(3, (p.river.Count + 5) / 6);
        double w = Math.Min(32, 97.0 / rows);
        for (int row = 0; row < rows; row++)
        {
            var tiles = p.river.Skip(row * 6).Take(6);
            double left = Cx - 3 * w;
            double y = Cy + 117 + (row + .5) * w * 1.36;
            int index = row * 6;
            foreach (var d in tiles)
            {
                double span = d.riichi ? 1.39 * w : w;
                if (latest && index == p.river.Count - 1)
                    Box(left - 1, y - .71 * w, span + 2, w * 1.42, "#FFF08D", 4, Gold, 2);
                TileImage(d.code, left + span / 2, y, w * 1.04, d.riichi ? 90 : 0, d.called ? .38 : 1);
                if (d.called) Line(left + 4, y + 10, left + span - 4, y - 10, "#FFD396", 2);
                left += span;
                index++;
            }
        }
    }

    void DrawMeld(TableMeld meld, double left, double y, double w, int side = 0)
    {
        var tiles = meld.tiles.ToList();
        int sideways = -1;
        double width = w;
        if (meld.from_seat is int from)
        {
            // The claimed discard is stored last, except for the tile added to a pon.
            int claimed = meld.action == "kakan" ? 2 : tiles.Count - 1;
            string code = tiles[claimed];
            tiles.RemoveAt(claimed);
            sideways = ((from - state!.self.seat - side + 8) % 4) switch { 3 => 0, 2 => 1, _ => tiles.Count };
            tiles.Insert(sideways, code);
            width = w * tiles.Count / (tiles.Count + .39);
        }
        double pos = left;
        for (int i = 0; i < tiles.Count; i++)
        {
            double span = i == sideways ? width * 1.39 : width;
            TileImage(tiles[i], pos + span / 2, y, width * 1.03, i == sideways ? 90 : 0);
            pos += span;
        }
        double cx = (left + pos) / 2, cy = y + w * .69 + 10;
        dc.PushTransform(new RotateTransform(90 * side, cx, cy));
        Text(ActionName(meld.action), cx, cy, 13, Cream, true, true);
        dc.Pop();
    }
}
