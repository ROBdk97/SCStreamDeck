using SCStreamDeck.Models;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryPressRouter
{
    private int _route;

    public static bool SupportsOneShot(KeybindingAction? action) =>
        action?.ActivationMode is ActivationMode.press or ActivationMode.tap or ActivationMode.tap_quicker;

    public Task<bool> ExecuteAsync(bool pressed, bool preferTelemetry, Func<bool?> availability,
        Func<Task<bool>> sendTelemetry, Func<bool, Task<bool>> sendBinding)
    {
        if (!pressed)
            return Interlocked.Exchange(ref _route, 0) == 1 ? sendBinding(false) : Task.FromResult(true);

        if (Volatile.Read(ref _route) != 0) return Task.FromResult(true);
        int route = preferTelemetry && availability() == true ? 2 : 1;
        if (Interlocked.CompareExchange(ref _route, route, 0) != 0) return Task.FromResult(true);

        // Never replay an attempted telemetry request through a different transport.
        return route == 2 ? sendTelemetry() : sendBinding(true);
    }
}
