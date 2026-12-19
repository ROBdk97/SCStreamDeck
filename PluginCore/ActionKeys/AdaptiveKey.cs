using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Common;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Adaptive Star Citizen Key.
///     Automatically adjusts behavior based on action activation modes.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.robdk97.scstreamdeck.adaptivekey")]
public sealed class AdaptiveKey : SCActionBase
{
    private readonly TelemetryOneShotExecutor _telemetryExecutor = new();
    private readonly TelemetryPressRouter _pressRouter = new();
    private readonly CancellationTokenSource _telemetryStop = new();
    private readonly CancellationToken _telemetryToken;
    private int _disposed;

    public AdaptiveKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        _telemetryToken = _telemetryStop.Token;
        TelemetryService.StatusChanged += SendTelemetryAvailability;
        StateService.TelemetryPreferenceChanged += SendTelemetryAvailability;
        Connection.OnPropertyInspectorDidAppear += OnTelemetryInspector;
        Connection.OnSendToPlugin += OnTelemetryMessage;
        SendTelemetryAvailability();
    }

    #region Public Methods

    public override async void KeyPressed(KeyPayload payload)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try
        {
            PlayClickSoundIfConfigured();
            await ProcessKeyEventAsync(true).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_telemetryToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Log.Err($"{GetType().Name}: {ex.Message}", ex);
        }
    }


    public override async void KeyReleased(KeyPayload payload)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try
        {
            await ProcessKeyEventAsync(false).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_telemetryToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Log.Err($"{GetType().Name}: {ex.Message}", ex);
        }
    }

    public override void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _telemetryStop.Cancel();
        TelemetryService.StatusChanged -= SendTelemetryAvailability;
        StateService.TelemetryPreferenceChanged -= SendTelemetryAvailability;
        Connection.OnPropertyInspectorDidAppear -= OnTelemetryInspector;
        Connection.OnSendToPlugin -= OnTelemetryMessage;
        _telemetryStop.Dispose();
        base.Dispose();
    }

    #endregion

    #region Private Methods

    private async Task ProcessKeyEventAsync(bool isKeyDown)
    {
        string? name = KeybindingService.TryGetAction(Settings.Function, out KeybindingAction? selected)
            ? selected?.ActionName : null;
        bool preferTelemetry = await StateService.GetPreferTelemetryAsync(_telemetryToken).ConfigureAwait(false);
        bool success = await _pressRouter.ExecuteAsync(isKeyDown, preferTelemetry,
            () => TelemetryPressRouter.SupportsOneShot(selected) ? TelemetryService.IsActionAvailable(name) : false,
            () => _telemetryExecutor.ExecuteAsync(true, name, TelemetryService.TriggerActionAsync, _telemetryToken),
            ExecuteBindingEventAsync).ConfigureAwait(false);
        if (!success && preferTelemetry && !_telemetryToken.IsCancellationRequested)
            await Connection.ShowAlert().ConfigureAwait(false);
    }

    private void OnTelemetryInspector(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> args) =>
        SendTelemetryAvailability();

    private void OnTelemetryMessage(object? sender, SDEventReceivedEventArgs<SendToPlugin> args) =>
        SendTelemetryAvailability();

    private void SendTelemetryAvailability() => _ = SendTelemetryAvailabilityAsync();

    private async Task SendTelemetryAvailabilityAsync()
    {
        if (_telemetryToken.IsCancellationRequested) return;
        try
        {
            bool preferTelemetry = await StateService.GetPreferTelemetryAsync(_telemetryToken).ConfigureAwait(false);
            if (_telemetryToken.IsCancellationRequested) return;
            JArray actions = new(TelemetryService.GetAvailableActionNames());
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["telemetryActions"] = actions,
                ["preferTelemetry"] = preferTelemetry
            })
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (!_telemetryToken.IsCancellationRequested)
                Log.Warn($"[Telemetry] Adaptive key availability update failed: {ex.Message}");
        }
    }

    private Task<bool> ExecuteBindingEventAsync(bool isKeyDown)
    {
        (KeybindingAction, string)? validationResult = ValidateAndResolve();
        if (validationResult == null)
        {
            return Task.FromResult(false);
        }

        (KeybindingAction action, string executableBinding) = validationResult.Value;

        KeybindingExecutionContext context = new()
        {
            ActionName = Settings.Function!,
            Binding = executableBinding,
            ActivationMode = action.ActivationMode,
            IsKeyDown = isKeyDown
        };

        return ExecuteKeybindingAsync(context);
    }

    /// <summary>
    ///     Validates and resolves keybinding action.
    ///     Marked as [ExcludeFromCodeCoverage] because:
    ///     - Depends on Stream Deck SDK runtime (SDConnection, InitialPayload, KeybindingService)
    ///     - SDK cannot be properly mocked without external dependencies
    ///     - Requires running Stream Deck host application
    ///     - Integration testing requires physical Stream Deck device
    ///     - Business logic tested through KeybindingService unit tests
    /// </summary>
    [ExcludeFromCodeCoverage]
    private (KeybindingAction, string)? ValidateAndResolve()
    {
        if (string.IsNullOrWhiteSpace(Settings.Function) || !CanExecuteBindings)
        {
            return null;
        }

        if (!KeybindingService.TryGetAction(Settings.Function, out KeybindingAction? action) || action == null)
        {
            return null;
        }

        string? executableBinding = GetExecutableBinding(action);

        if (executableBinding == null)
        {
            return null;
        }

        return (action, executableBinding);
    }

    /// <summary>
    ///     Gets executable binding from keybinding action.
    ///     Marked as [ExcludeFromCodeCoverage] because:
    ///     - Part of ValidateAndResolve call chain (SDK dependencies)
    ///     - Unit testing covered through KeybindingAction tests
    ///     - Integration testing requires Stream Deck runtime
    /// </summary>
    [ExcludeFromCodeCoverage]
    private static string? GetExecutableBinding(KeybindingAction action)
    {
        if (!string.IsNullOrWhiteSpace(action.KeyboardBinding))
        {
            return action.KeyboardBinding;
        }

        if (string.IsNullOrWhiteSpace(action.MouseBinding))
        {
            return null;
        }

        InputType bindingType = action.MouseBinding.GetInputType();
        return bindingType is InputType.MouseButton or InputType.MouseWheel ? action.MouseBinding : null;
    }

    private async Task<bool> ExecuteKeybindingAsync(KeybindingExecutionContext context)
    {
        try
        {
            bool success = await KeybindingService.ExecuteAsync(context).ConfigureAwait(false);
            if (success)
            {
                LogExec(context);
            }
            return success;
        }
        catch (Exception ex)
        {
            Log.Err($"{GetType().Name}: '{context.ActionName}': {ex.Message}", ex);
            return false;
        }
    }

    [Conditional("DEBUG")]
    private void LogExec(KeybindingExecutionContext context) =>
        Log.Debug(
            $"{GetType().Name}: {(context.IsKeyDown ? "pressed" : "released")} '{context.ActionName}' ({context.ActivationMode}) → '{context.Binding}'");

    #endregion
}
