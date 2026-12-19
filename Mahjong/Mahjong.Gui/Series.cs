namespace Mahjong.Gui;

sealed record BestHand(int MatchNumber, RoundSummary Round, WinningHand Hand);

sealed class SeatTotals
{
    public decimal Points;
    public int[] Placements { get; } = new int[4];
    public int Wins, DealIns, Calls, Busts, Knockouts, WaremeRounds, HighestReceived;
    public long WaremeDelta;
    public decimal Awards;
    public BestHand? Best;
}

sealed class Series(int length)
{
    public int Aborts { get; private set; }
    public int Length { get; } = length;
    public int Completed { get; private set; }
    public bool Finished => Completed >= Length;
    public SeatTotals[] Seats { get; } = Enumerable.Range(0, 4).Select(_ => new SeatTotals()).ToArray();

    public void Complete(MatchResult match, IEnumerable<RoundSummary> rounds)
    {
        if (Finished) throw new InvalidOperationException("指定の対局数に達しています。");
        Completed++;
        foreach (var row in match.results)
        {
            if (match.bust is { } bust)
            {
                var seat = Seats[row.seat];
                if (bust.seats.Contains(row.seat)) seat.Busts++;
                seat.Knockouts += bust.knockouts[row.seat];
                seat.Awards += bust.awards[row.seat];
            }
            Seats[row.seat].Points += row.points;
            Seats[row.seat].Placements[row.rank - 1]++;
        }
        foreach (var round in rounds)
        {
            if (round.WaremeSeat is int target) Seats[target].WaremeRounds++;
            if (round.WaremeDelta != null)
                for (int i = 0; i < 4; i++) Seats[i].WaremeDelta += round.WaremeDelta[i];
            if (round.Aborted) Aborts++;
            if (round.Discarder is int seat) Seats[seat].DealIns++;
            for (int s = 0; s < 4; s++) Seats[s].Calls += round.Calls[s];
            foreach (var hand in round.Wins)
            {
                var totals = Seats[hand.Seat];
                totals.Wins++;
                totals.HighestReceived = Math.Max(totals.HighestReceived, hand.Received);
                if (totals.Best == null || hand.Points > totals.Best.Hand.Points)
                    totals.Best = new BestHand(Completed, round, hand);
            }
        }
    }
}
