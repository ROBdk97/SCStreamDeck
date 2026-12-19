using System.Threading.Channels;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryUpdatePump<T> : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private int _disposed;
    private readonly Channel<bool> _requests = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        AllowSynchronousContinuations = false
    });

    public TelemetryUpdatePump(
        Func<CancellationToken, IAsyncEnumerable<T>> watch,
        Func<CancellationToken, Task> render)
    {
        Task watcher = WatchAsync(watch, _stop.Token);
        Task renderer = RenderAsync(render, _stop.Token);
        _ = FinishAsync(watcher, renderer);
    }

    public void RequestUpdate() => _requests.Writer.TryWrite(true);

    private async Task WatchAsync(Func<CancellationToken, IAsyncEnumerable<T>> watch, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await foreach (T _ in watch(token).WithCancellation(token).ConfigureAwait(false))
                    {
                        RequestUpdate();
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warn($"[Telemetry] State watcher failed: {ex.Message}");
                    RequestUpdate();
                }

                await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private async Task RenderAsync(Func<CancellationToken, Task> render, CancellationToken token)
    {
        try
        {
            await foreach (bool _ in _requests.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                try
                {
                    await render(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warn($"[Telemetry] Display update failed: {ex.Message}");
                    await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
                    RequestUpdate();
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private async Task FinishAsync(Task watcher, Task renderer)
    {
        try
        {
            await Task.WhenAll(watcher, renderer).ConfigureAwait(false);
        }
        finally
        {
            _stop.Dispose();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _stop.Cancel();
            _requests.Writer.TryComplete();
        }
    }
}
