using System.Text.Json;
using Microsoft.Maui.Graphics;

namespace Mahjong.AndroidApp;

internal sealed class TableDrawing : IDrawable
{
    const float MinimumWidth = 1100;
    internal const float MinimumHeight = 480;
    internal const float TileWidth = 32, TileHeight = 42;
    const float TileGap = 2;
    static readonly Color Cream = Color.FromArgb("#FFF4D8");
    static readonly Color Gold = Color.FromArgb("#F3CC7A");
    static readonly Color Mint = Color.FromArgb("#A9D3C6");
    readonly List<(int Id, RectF Area)> hits = [];
    static readonly Color RiichiRed = Color.FromArgb("#B44B45");
    float scale = 1, width, height;
    public float DisplayTileWidth => TileWidth * scale;
    public float DisplayTileHeight => TileHeight * scale;
    public Func<int, string> PlayerName { get; set; } = seat => seat == 0 ? "あなた" : $"AI {seat}";
    public Dictionary<string, Microsoft.Maui.Graphics.IImage> Images { get; } = [];
    public State? State { get; set; }
    public string[][]? RevealedHands { get; set; }
    public string[]? Result { get; set; }
    public HashSet<int> SubstituteSeats { get; } = [];
    public HashSet<int> LegalTiles { get; set; } = [];
    public int? SelectedTile { get; set; }
    public bool ChoosingRiichi { get; set; }
    public string? LastEvent { get; set; }
    public string? Announcement { get; set; }

    public void Clear()
    {
        State = null;
        RevealedHands = null;
        Result = null;
        LegalTiles.Clear();
        SubstituteSeats.Clear();
        SelectedTile = null;
        ChoosingRiichi = false;
        LastEvent = Announcement = null;
    }

    public int? FindTile(PointF point)
    {
        var x = point.X / scale;
        var y = point.Y / scale;
        foreach (var hit in hits)
            if (hit.Area.Contains(x, y)) return hit.Id;
        return null;
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        hits.Clear();
        scale = Math.Min(dirtyRect.Width / MinimumWidth, dirtyRect.Height / MinimumHeight);
        if (scale <= 0) return;
        width = dirtyRect.Width / scale;
        height = dirtyRect.Height / scale;
        canvas.SaveState();
        canvas.Scale(scale, scale);
        canvas.FillColor = Color.FromArgb("#17634F");
        canvas.FillRectangle(0, 0, width, height);
        if (State != null) DrawState(canvas, State);
        else Text(canvas, "四人打ち麻雀", 0, height / 2 - 35, width, 70, 40, Cream);
        if (Result != null) DrawResult(canvas, Result);
        canvas.RestoreState();
    }

    void DrawState(ICanvas canvas, State state)
    {
        float cx = width / 2, cy = (76 + height - TileHeight - 5) / 2;
        var round = JsonSerializer.SerializeToElement(state.round);
        var dealer = round.GetProperty("dealer_seat").GetInt32();
        var wall = JsonSerializer.SerializeToElement(state.wall);
        var wind = round.GetProperty("wind").GetString() switch { "east" => "東", "south" => "南", _ => "西" };
        Box(canvas, cx - 180, cy - 29, 360, 58, Color.FromArgb("#0B3033"), 12);
        var wareme = state.wareme;
        string roundTitle = $"{wind}{round.GetProperty("number")}局　残り {wall.GetProperty("live_tiles_remaining")}枚";
        string counters = $"{round.GetProperty("honba")}本場　供託{round.GetProperty("riichi_sticks")}";
        if (wareme.enabled)
        {
            FittedText(canvas, roundTitle, cx - 178, cy - 27, 176, 19, 15, Cream);
            FittedText(canvas, counters, cx - 178, cy - 8, 176, 17, 13, Cream);
            FittedText(canvas, MatchDisplay.WaremeKind(wareme) + MatchDisplay.DiceLabel(wareme), cx - 178, cy + 9, 176, 18, 13, Gold);
        }
        else
        {
            Text(canvas, roundTitle, cx - 178, cy - 26, 176, 28, 17, Cream);
            Text(canvas, counters, cx - 178, cy + 2, 176, 22, 15, Gold);
        }
        var dora = JsonSerializer.SerializeToElement(state.dora).GetProperty("indicators").Deserialize<string[]>()!;
        for (int i = 0; i < dora.Length; i++) TileImage(canvas, dora[i], cx + 4 + i * (TileWidth + TileGap), cy - TileHeight / 2);

        foreach (var player in state.players)
        {
            var seat = player.seat;
            bool side = seat is 1 or 3;
            float riverCy = side ? height / 2 - 8 : cy;
            float distance = side ? 250 : 34;
            canvas.SaveState();
            canvas.Rotate(-90 * seat, cx, riverCy);
            River(canvas, player, cx, riverCy + distance, side ? 4 : 3, state.turn_seat == seat && (LastEvent == "discard" || state.target != null));
            canvas.RestoreState();
            string name = PlayerName(seat);
            int[] elements = System.Globalization.StringInfo.ParseCombiningCharacters(name);
            if (elements.Length > 9) name = name[..elements[8]] + "…";
            var title = $"{"東南西北"[(seat - dealer + 4) % 4]}  {name}  {player.score:N0}";
            if (SubstituteSeats.Contains(seat)) title += " 代行";
            WaremeInfo? marked = wareme.enabled && wareme.seat == seat ? wareme : null;
            bool ready = player.riichi || player.riichi_pending;
            switch (seat)
            {
                case 0:
                    PlayerLabel(canvas, title, 100, height - TileHeight + 2, 208, state.turn_seat == seat, ready, marked);
                    break;
                case 1:
                    PlayerLabel(canvas, title, width - 224, 4, 214, state.turn_seat == seat, ready, marked);
                    Opponent(canvas, player, width - 24, (height + 26) / 2, height - 36, -90);
                    break;
                case 2:
                    PlayerLabel(canvas, title, cx - 110, 4, 220, state.turn_seat == seat, ready, marked);
                    Opponent(canvas, player, cx, 54, width - 200, 180);
                    break;
                case 3:
                    PlayerLabel(canvas, title, 10, 4, 214, state.turn_seat == seat, ready, marked);
                    Opponent(canvas, player, 24, (height + 26) / 2, height - 36, 90);
                    break;
            }
        }
        OwnHand(canvas, state);
        if (MatchDisplay.FuritenLabel(state.self.furiten) is string furiten)
            FittedText(canvas, furiten, 100, height - TileHeight - 21, 208, 20, 15, Gold);
        if (Announcement != null)
        {
            Box(canvas, cx - 95, cy - 20, 190, 40, RiichiRed, 8);
            Text(canvas, Announcement, cx - 92, cy - 20, 184, 40, 20, Colors.White);
        }
    }

    static void PlayerLabel(ICanvas canvas, string title, float x, float y, float width, bool active, bool ready, WaremeInfo? wareme)
    {
        Box(canvas, x, y, width, 26, ready ? RiichiRed : active ? Color.FromArgb("#89723A") : Color.FromArgb("#123F3B"), 5);
        string label = ready ? title + " リーチ" : title;
        if (wareme != null)
        {
            var accent = Color.FromArgb(wareme.big || wareme.multiplier == 4 ? "#FF8274" : "#FFAF54");
            canvas.StrokeColor = accent;
            canvas.StrokeSize = 2.5f;
            canvas.DrawRoundedRectangle(x + 1, y + 1, width - 2, 24, 5);
            const float badgeWidth = 61;
            Box(canvas, x + width - badgeWidth - 3, y + 3, badgeWidth, 20, accent, 3);
            FittedText(canvas, MatchDisplay.WaremeKind(wareme), x + width - badgeWidth - 3, y + 3, badgeWidth, 20, 13, Color.FromArgb("#241D16"));
            width -= badgeWidth + 5;
        }
        FittedText(canvas, label, x, y, width, 26, ready ? 14 : 16, Colors.White);
    }

    static void FittedText(ICanvas canvas, string label, float x, float y, float width, float height, float size, Color color)
    {
        float measured = canvas.GetStringSize(label, Microsoft.Maui.Graphics.Font.Default, size).Width;
        if (measured > width - 6) size *= (width - 6) / measured;
        Text(canvas, label, x, y, width, height, size, color);
    }

    void River(ICanvas canvas, Player player, float cx, float y, int rowCapacity, bool latest)
    {
        // Keep the natural six-column river and use its wider space only for unusually long rivers.
        int columns = Math.Max(6, (player.river.Count + rowCapacity - 1) / rowCapacity);
        int rows = (player.river.Count + columns - 1) / columns;
        for (int row = 0; row < rows; row++)
        {
            float x = cx - (columns * (TileWidth + TileGap) + TileHeight - TileWidth) / 2;
            foreach (var (tile, index) in player.river.Skip(row * columns).Take(columns).Select((tile, i) => (tile, row * columns + i)))
            {
                float span = tile.riichi ? TileHeight : TileWidth;
                DrawTile(canvas, tile.code, x, y + TileHeight / 2, tile.riichi);
                if (tile.riichi || latest && index == player.river.Count - 1)
                {
                    float visibleHeight = tile.riichi ? TileWidth : TileHeight;
                    canvas.StrokeColor = tile.riichi ? RiichiRed : Gold;
                    canvas.StrokeSize = 2;
                    canvas.DrawRoundedRectangle(x + 1, y + (TileHeight - visibleHeight) / 2 + 1, span - 2, visibleHeight - 2, 3);
                }
                if (tile.called)
                {
                    canvas.StrokeColor = RiichiRed;
                    canvas.StrokeSize = 2;
                    canvas.DrawLine(x + 2, y + TileHeight - 2, x + span - 2, y + 2);
                }
                x += span + TileGap;
            }
            y += TileHeight + TileGap;
        }
    }

    void Opponent(ICanvas canvas, Player player, float cx, float cy, float space, float rotation)
    {
        // Pack complete melds and concealed tiles into rows without shrinking any tiles.
        var groups = new List<(TableMeld? Meld, string Code, float Span)>();
        var codes = RevealedHands == null ? Enumerable.Repeat("back", player.concealed_count) : RevealedHands[player.seat];
        foreach (string code in codes) groups.Add((null, code, TileWidth + TileGap));
        foreach (var meld in player.melds) groups.Add((meld, "", MeldWidth(meld) + 6));
        List<List<(TableMeld? Meld, string Code, float Span)>> rows = [[]];
        float used = 0;
        foreach (var group in groups)
        {
            if (used + group.Span > space && rows[^1].Count > 0)
            {
                rows.Add([]);
                used = 0;
            }
            rows[^1].Add(group);
            used += group.Span;
        }
        canvas.SaveState();
        canvas.Rotate(rotation, cx, cy);
        for (int row = 0; row < rows.Count; row++)
        {
            float x = cx - rows[row].Sum(group => group.Span) / 2;
            float y = cy - row * (TileHeight + 4);
            foreach (var group in rows[row])
            {
                if (group.Meld == null) DrawTile(canvas, group.Code, x, y, false);
                else DrawMeld(canvas, group.Meld, player.seat, x + 6, y);
                x += group.Span;
            }
        }
        canvas.RestoreState();
    }

    void OwnHand(ICanvas canvas, State state)
    {
        var hand = state.self.hand.OrderBy(t => Tiles.Index(t.code)).ThenBy(t => t.code).ToList();
        if (state.self.drawn_tile is Tile drawn) hand.Add(drawn);
        var melds = state.players[0].melds;
        // Reserve 18 positions (four kans and the drawn tile), plus gaps, once for the whole match.
        const float handSpace = 676;
        float x = 318 + Math.Max(0, (width - 100 - 318 - handSpace) / 2);
        foreach (var tile in hand)
        {
            if (tile.id == state.self.drawn_tile?.id) x += 10;
            float y = height - TileHeight - 5 - (SelectedTile == tile.id ? 9 : 0);
            TileImage(canvas, tile.code, x, y);
            if (LegalTiles.Contains(tile.id))
            {
                canvas.StrokeColor = ChoosingRiichi ? RiichiRed : Gold;
                canvas.StrokeSize = 2;
                canvas.DrawRoundedRectangle(x + 1, y + 1, TileWidth - 2, TileHeight - 2, 3);
                hits.Add((tile.id, new RectF(x, y, TileWidth, TileHeight)));
            }
            x += TileWidth + TileGap;
        }
        foreach (var meld in melds)
        {
            x += 8;
            DrawMeld(canvas, meld, 0, x, height - TileHeight / 2 - 5);
            x += MeldWidth(meld);
        }
    }

    static float MeldWidth(TableMeld meld) => meld.tiles.Length * TileWidth + (meld.from_seat.HasValue ? TileHeight - TileWidth : 0);

    void DrawMeld(ICanvas canvas, TableMeld meld, int seat, float x, float cy)
    {
        var tiles = meld.tiles.ToList();
        int sideways = -1;
        if (meld.from_seat is int from)
        {
            int claimed = meld.action == "kakan" ? 2 : tiles.Count - 1;
            string code = tiles[claimed];
            tiles.RemoveAt(claimed);
            sideways = ((from - seat + 4) % 4) switch { 3 => 0, 2 => 1, _ => tiles.Count };
            tiles.Insert(sideways, code);
        }
        for (int i = 0; i < tiles.Count; i++)
        {
            string code = meld.action == "ankan" && (i == 0 || i == tiles.Count - 1) ? "back" : tiles[i];
            DrawTile(canvas, code, x, cy, i == sideways);
            x += i == sideways ? TileHeight : TileWidth;
        }
    }

    void DrawTile(ICanvas canvas, string code, float x, float cy, bool sideways)
    {
        if (!sideways) { TileImage(canvas, code, x, cy - TileHeight / 2); return; }
        float cx = x + TileHeight / 2;
        canvas.SaveState();
        canvas.Rotate(90, cx, cy);
        TileImage(canvas, code, cx - TileWidth / 2, cy - TileHeight / 2);
        canvas.RestoreState();
    }

    void DrawResult(ICanvas canvas, string[] result)
    {
        hits.Clear();
        float left = width * .16f, panelWidth = width * .68f;
        Box(canvas, left, 8, panelWidth, height - 16, Color.FromArgb("#102F32"), 16);
        float line = Math.Min(40, (height - 36) / Math.Max(1, result.Length));
        for (int i = 0; i < result.Length; i++)
        {
            Text(canvas, result[i], left + 8, 18 + i * line, panelWidth - 16, line, i == 0 ? 27 : 19, i == 0 ? Gold : Cream);
        }
    }

    void TileImage(ICanvas canvas, string code, float x, float y)
    {
        if (Images.TryGetValue(code, out var image)) canvas.DrawImage(image, x, y, TileWidth, TileHeight);
        else Text(canvas, code, x, y, TileWidth, TileHeight, 14, Mint);
    }

    static void Box(ICanvas canvas, float x, float y, float w, float h, Color color, float radius)
    {
        canvas.FillColor = color;
        canvas.FillRoundedRectangle(x, y, w, h, radius);
    }

    static void Text(ICanvas canvas, string text, float x, float y, float w, float h, float size, Color color)
    {
        canvas.FontColor = color;
        canvas.FontSize = size;
        canvas.DrawString(text, x, y, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
    }
}
