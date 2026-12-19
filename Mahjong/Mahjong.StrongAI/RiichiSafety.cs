using System.Text.Json;

// A riichi hand cannot change its waits. A discard it passed remains safe against that seat.
sealed class RiichiSafety
{
    readonly bool[] ready = new bool[4];
    readonly bool[,] passed = new bool[4, 34];
    public bool Safe(int seat, int tile) => passed[seat, tile];

    public void Observe(JsonElement message)
    {
        var payload = message.GetProperty("payload");
        switch (message.GetProperty("event_type").GetString())
        {
            case "riichi":
                ready[payload.GetProperty("seat").GetInt32()] = true;
                break;
            case "discard":
                int tile = Tiles.Index(payload.GetProperty("discard").GetProperty("code").GetString()!);
                for (int seat = 0; seat < 4; seat++)
                    if (ready[seat]) passed[seat, tile] = true;
                break;
        }
    }
}
