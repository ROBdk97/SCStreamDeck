using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryToggleWatcher(
    Func<string, CancellationToken, IAsyncEnumerable<bool?>> watch,
    Func<bool, CancellationToken, Task> apply) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _applyLock = new(1, 1);
    private CancellationTokenSource? _subscription;
    private string? _selection;
    private bool _disposed;

    public void SetSelection(string? selection)
    {
        selection = string.IsNullOrWhiteSpace(selection) ? null : selection;
        lock (_gate)
        {
            if (_disposed || string.Equals(_selection, selection, StringComparison.Ordinal))
            {
                return;
            }

            _selection = selection;
            _subscription?.Cancel();
            _subscription = null;
            if (selection != null)
            {
                CancellationTokenSource subscription = new();
                _subscription = subscription;
                _ = RunAsync(selection, subscription);
            }
        }
    }

    private async Task RunAsync(string selection, CancellationTokenSource subscription)
    {
        CancellationToken token = subscription.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await foreach (bool? state in watch(selection, token).WithCancellation(token).ConfigureAwait(false))
                    {
                        if (!state.HasValue)
                        {
                            continue;
                        }

                        await _applyLock.WaitAsync(token).ConfigureAwait(false);
                        try
                        {
                            token.ThrowIfCancellationRequested();
                            await apply(state.Value, token).ConfigureAwait(false);
                        }
                        finally
                        {
                            _applyLock.Release();
                        }
                    }

                    if (!token.IsCancellationRequested)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warn($"[Telemetry] Toggle state watcher failed: {ex.Message}");
                    await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_subscription, subscription))
                {
                    _subscription = null;
                }
            }
            subscription.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _selection = null;
            _subscription?.Cancel();
            _subscription = null;
        }
    }
}
