public record WinningHand(int Seat, int Points, string[] Hand, TableMeld[] Melds, string Last, string[] Yaku, int Received = 0,
    string[]? UraIndicators = null);
public record RoundSummary(int Index, int Honba, int? Discarder, int[] Calls, WinningHand[] Wins, bool Aborted = false,
    int? WaremeSeat = null, int[]? WaremeDelta = null, string[]? DoraIndicators = null);
