using ROBdk97.ScLocalTelemetry.Setup;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryProfileCredentialSource(StateService state)
{
    public async Task<string?> ReadAsync(SCChannel channel)
    {
        PluginState? settings = await state.LoadStateAsync().ConfigureAwait(false);
        string? path = settings?.GetInstallation(channel)?.ChannelPath;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return null;

        return TelemetryProfilePassphrase.Read(new GameChannel(channel.GetFolderName(), path, null))?.Passphrase.Value;
    }
}
