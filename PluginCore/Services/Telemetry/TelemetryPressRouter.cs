using SCStreamDeck.Models;

namespace SCStreamDeck.Services.Telemetry;

internal readonly record struct TelemetryPressSelection(string? Function, string? DirectAction, bool ForceBinding);

internal sealed class TelemetryPressRouter
{
    private readonly object _gate = new();
    private Press? _active;
    private Task _previousRelease = Task.CompletedTask;

    private sealed class Press
    {
        internal TaskCompletionSource<Func<Task<bool>>?> ReleaseReady { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public static bool SupportsOneShot(KeybindingAction? action) =>
        action?.ActivationMode is ActivationMode.press or ActivationMode.tap or ActivationMode.tap_quicker;

    public static TelemetryPressSelection Select(TelemetryRulePressAction? rule, string? defaultFunction,
        string? defaultDirectAction) => rule?.Type switch
        {
            "function" => new(rule.Value, null, true),
            "telemetry" => new(null, rule.Value, false),
            _ => new(defaultFunction, defaultDirectAction, false)
        };

    public Task<bool> PressAsync(TelemetryPressSelection selection, Func<Task<bool>> preferTelemetry,
        Func<bool?> availability, Func<Task<bool>> sendTelemetry, Func<bool, Task<bool>> sendBinding,
        Func<bool>? canStart = null)
    {
        Press press;
        Task previousRelease;
        lock (_gate)
        {
            if (_active != null) return Task.FromResult(true);
            press = new Press();
            _active = press;
            previousRelease = _previousRelease;
        }
        return DispatchAsync(press, previousRelease, selection, preferTelemetry,
            availability, sendTelemetry, sendBinding, canStart);
    }

    private static async Task<bool> DispatchAsync(Press press, Task previousRelease, TelemetryPressSelection selection,
        Func<Task<bool>> preferTelemetry, Func<bool?> availability,
        Func<Task<bool>> sendTelemetry, Func<bool, Task<bool>> sendBinding, Func<bool>? canStart)
    {
        try
        {
            await previousRelease.ConfigureAwait(false);
            if (canStart?.Invoke() == false)
            {
                press.ReleaseReady.TrySetResult(null);
                return false;
            }
            bool telemetry = !string.IsNullOrWhiteSpace(selection.DirectAction) ||
                (!selection.ForceBinding && await preferTelemetry().ConfigureAwait(false) && availability() == true);
            if (telemetry)
            {
                Task<bool> result = sendTelemetry();
                press.ReleaseReady.TrySetResult(null);
                return await result.ConfigureAwait(false);
            }

            try
            {
                return await sendBinding(true).ConfigureAwait(false);
            }
            finally
            {
                press.ReleaseReady.TrySetResult(() => sendBinding(false));
            }
        }
        catch
        {
            press.ReleaseReady.TrySetResult(null);
            throw;
        }
    }

    public Task<bool> ReleaseAsync()
    {
        Press press;
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_active == null) return Task.FromResult(true);
            press = _active;
            _active = null;
            _previousRelease = completion.Task;
        }
        return ReleaseCoreAsync(press, completion);
    }

    private static async Task<bool> ReleaseCoreAsync(Press press, TaskCompletionSource completion)
    {
        try
        {
            Func<Task<bool>>? release = await press.ReleaseReady.Task.ConfigureAwait(false);
            return release == null || await release().ConfigureAwait(false);
        }
        finally
        {
            completion.TrySetResult();
        }
    }
}
