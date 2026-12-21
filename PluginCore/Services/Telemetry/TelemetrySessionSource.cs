using System.Runtime.CompilerServices;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Dynamic;
using ROBdk97.ScLocalTelemetry.Streaming;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetrySourceUpdate(
    ROBdk97.ScLocalTelemetry.Streaming.TelemetrySnapshot Snapshot,
    IReadOnlyDictionary<string, object?>? DynamicFrame = null);

internal interface ITelemetrySessionSource : IAsyncDisposable
{
    ITelemetryClient Client { get; }
    void SetSchema(DynamicTelemetrySchema schema) { }
    Task StartAsync(CancellationToken token);
    void ReconnectNow();
    IAsyncEnumerable<TelemetrySourceUpdate> WatchAsync(CancellationToken token);
}

internal sealed class TelemetrySessionSource(TelemetrySession session) : ITelemetrySessionSource
{
    public ITelemetryClient Client => session.Client;
    public void SetSchema(DynamicTelemetrySchema schema) => session.DynamicSchema = schema;
    public Task StartAsync(CancellationToken token) => session.StartAsync(token);
    public void ReconnectNow() => session.ReconnectNow();
    public ValueTask DisposeAsync() => session.DisposeAsync();

    public async IAsyncEnumerable<TelemetrySourceUpdate> WatchAsync(
        [EnumeratorCancellation] CancellationToken token)
    {
        try
        {
            await foreach (TelemetrySessionUpdate update in session.WatchAsync(token).ConfigureAwait(false))
            {
                yield return new TelemetrySourceUpdate(update.Snapshot, update.DynamicFrame);
            }
        }
        finally
        {
            if (token.IsCancellationRequested)
            {
                try { await session.StopAsync(CancellationToken.None).ConfigureAwait(false); }
                catch (ObjectDisposedException) { }
            }
        }
    }
}
