using ROBdk97.ScLocalTelemetry.Dynamic;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetrySchemaSource(StateService state)
{
    public async Task<DynamicTelemetrySchema> LoadAsync(SCChannel channel, CancellationToken token)
    {
        PluginState? settings = await state.LoadStateAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        string? path = settings?.GetInstallation(channel)?.ChannelPath;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return DynamicTelemetrySchema.Bundled;

        try
        {
            DynamicTelemetrySchema schema = await Task.Run(
                () => DynamicTelemetrySchema.FromChannelAsync(channel.GetFolderName(), path, token), token)
                .WaitAsync(token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (schema.IsFallback)
                Log.Warn($"[Telemetry] Using bundled schema for {channel}: {schema.FallbackReason}");
            return schema;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn($"[Telemetry] Unable to load schema for {channel}: {ex.Message}");
            return DynamicTelemetrySchema.Bundled;
        }
    }
}
