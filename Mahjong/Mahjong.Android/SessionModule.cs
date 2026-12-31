namespace Mahjong.AndroidApp;

// Keep AI execution on the match worker while the application is in the foreground.
// In observation mode the embedded decisions also form part of the restart journal.
internal sealed class SessionModule(IPlayerModule inner, MatchCheckpoint? journal, Action<CancellationToken> wait, CancellationToken token) : IPlayerModule
{
    public void Start(SeatConfig config, bool captureErrors = false)
    {
        wait(token);
        inner.Start(config, captureErrors);
    }

    public Choice? Exchange(object message, CancellationToken cancellation = default)
    {
        wait(token);
        cancellation.ThrowIfCancellationRequested();
        var choice = inner.Exchange(message, token);
        token.ThrowIfCancellationRequested();
        if (journal == null || message is not Request request || choice == null) return choice;
        if (journal.ReplayChoice(request) is Choice recorded) return recorded;
        journal.RecordChoice(request, choice);
        return choice;
    }

    public void Finish(object end) => inner.Finish(end);
    public void Dispose() => inner.Dispose();
}
