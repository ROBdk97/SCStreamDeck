using ROBdk97.ScLocalTelemetry.Actions;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryOneShotExecutor
{
    private int _executing;

    public async Task<bool> ExecuteAsync(bool pressed, string? action,
        Func<string?, CancellationToken, Task<ActionResult>> send, CancellationToken token)
    {
        if (!pressed || Interlocked.CompareExchange(ref _executing, 1, 0) != 0) return true;
        try
        {
            return (await send(action, token).ConfigureAwait(false)).IsSuccess;
        }
        finally
        {
            Interlocked.Exchange(ref _executing, 0);
        }
    }
}
