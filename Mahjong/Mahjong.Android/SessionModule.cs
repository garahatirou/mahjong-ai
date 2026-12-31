namespace Mahjong.AndroidApp;

// Journal module failures at the same call boundary as decisions so restart preserves penalties.
internal sealed class SessionModule(IPlayerModule inner, MatchCheckpoint? journal, Action<CancellationToken> wait, CancellationToken token,
    bool recordChoices = true, bool continueOnFault = false) : IPlayerModule
{
    int seat, call;
    ModuleFailure? deferred;
    bool disposed;

    public void Start(SeatConfig config, bool captureErrors = false)
    {
        wait(token);
        seat = config.seat;
        call++;
        if (journal?.ReplayFault(seat, call, config) is ModuleFailure recorded) throw recorded;
        ModuleFailure? failure = null;
        try { inner.Start(config, captureErrors); }
        catch (Exception ex) when (ex is not OperationCanceledException) { failure = new ModuleFailure("startup", ex.Message); }
        token.ThrowIfCancellationRequested();
        if (failure != null) HandleFailure(config, failure);
    }

    public Choice? Exchange(object message, CancellationToken cancellation = default)
    {
        wait(token);
        cancellation.ThrowIfCancellationRequested();
        call++;
        if (journal?.ReplayFault(seat, call, message) is ModuleFailure recorded) throw recorded;
        bool replaying = journal?.IsReplaying == true;
        Choice? choice = null;
        ModuleFailure? failure = deferred;
        if (failure == null)
        {
            try { choice = inner.Exchange(message, token); }
            catch (ModuleFailure ex) { failure = ex; }
            catch (Exception ex) when (ex is not OperationCanceledException) { failure = new ModuleFailure("exception", ex.Message); }
        }
        token.ThrowIfCancellationRequested();
        cancellation.ThrowIfCancellationRequested();
        if (failure != null)
        {
            if (replaying && continueOnFault)
            {
                deferred = failure;
                if (message is Request request && recordChoices) return journal!.ReplayChoice(request);
                if (message is not Request) return null;
            }
            HandleFailure(message, failure);
        }
        if (journal == null || !recordChoices || message is not Request current || choice == null) return choice;
        if (journal.ReplayChoice(current) is Choice previous) return previous;
        journal.RecordChoice(current, choice);
        return choice;
    }

    void HandleFailure(object message, ModuleFailure failure)
    {
        if (continueOnFault && journal?.IsReplaying == true)
        {
            deferred = failure;
            return;
        }
        if (continueOnFault) journal?.RecordFault(seat, call, message, failure);
        throw failure;
    }

    public void Finish(object end)
    {
        if (deferred != null) return;
        try { inner.Finish(end); }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { inner.Dispose(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
    }
}
