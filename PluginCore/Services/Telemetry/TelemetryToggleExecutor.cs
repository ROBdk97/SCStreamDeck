namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryToggleExecutor
{
    private readonly TimeSpan _timeout;
    private int _executing;

    public TelemetryToggleExecutor() : this(TimeSpan.FromSeconds(5)) { }

    internal TelemetryToggleExecutor(TimeSpan timeout) => _timeout = timeout;

    public async Task<bool> ExecuteAsync(
        Func<CancellationToken, IAsyncEnumerable<bool?>> watchState,
        Func<bool, CancellationToken, Task<bool>> send,
        CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _executing, 1, 0) != 0)
        {
            return false;
        }

        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_timeout);
            await using IAsyncEnumerator<bool?> states = watchState(timeout.Token).GetAsyncEnumerator(timeout.Token);
            if (!await states.MoveNextAsync().ConfigureAwait(false) || states.Current is not { } state)
            {
                return false;
            }

            bool target = !state;
            if (!await send(target, timeout.Token).ConfigureAwait(false))
            {
                return false;
            }

            while (await states.MoveNextAsync().ConfigureAwait(false))
            {
                if (states.Current == target)
                {
                    return true;
                }
            }

            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref _executing, 0);
        }
    }
}
