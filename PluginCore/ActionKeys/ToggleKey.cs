using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.Common;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     ToggleKey: short press executes binding on KeyUp; long hold flips state at threshold and suppresses execution.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.robdk97.scstreamdeck.togglekey")]
public sealed class ToggleKey : SCActionBase
{
    private const double DefaultResetHoldSeconds = 1.0;
    private const double MinResetHoldSeconds = 0.2;
    private const double MaxResetHoldSeconds = 10.0;

    private readonly ToggleKeyCore _core;
    private readonly TelemetryToggleWatcher _telemetryWatcher;
    private readonly TelemetryToggleExecutor _telemetryExecutor = new();
    private readonly TelemetryUpdatePump<(string?, bool?)> _telemetryDisplayUpdates;
    private readonly Task _initialRender;
    private TelemetryDisplaySettings _telemetryDisplay;
    private bool _directTelemetry;
    private readonly TogglePressRoute _pressRoute = new();
    private bool _telemetryDisplayRendered;
    private bool _telemetryImageSet;
    private TelemetryKeyDisplay? _lastTelemetryDisplay;
    private TelemetryKeyFace? _lastTelemetryFace;
    private TitleParameters? _titleParameters;

    // Persist visual state across action recreation (e.g., Stream Deck page switches).
    // Reset on plugin/app restart by design.
    private static readonly ConcurrentDictionary<string, uint> s_visualStatesByKey = new(StringComparer.OrdinalIgnoreCase);

    private int _activePressId;
    private CancellationTokenSource? _holdCts;
    private double _holdThresholdSeconds;
    private CancellationTokenSource? _lifetimeCts = new();
    private readonly CancellationToken _lifetimeToken;
    private int _resetAlertPressId;
    private string _stateKey = string.Empty;

    [ExcludeFromCodeCoverage]
    public ToggleKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        _lifetimeToken = _lifetimeCts!.Token;
        double thresholdSeconds = Settings.ResetHoldSeconds ?? DefaultResetHoldSeconds;
        if (!double.IsFinite(thresholdSeconds))
        {
            thresholdSeconds = DefaultResetHoldSeconds;
        }

        thresholdSeconds = Math.Clamp(thresholdSeconds, MinResetHoldSeconds, MaxResetHoldSeconds);
        Volatile.Write(ref _holdThresholdSeconds, thresholdSeconds);
        _core = new ToggleKeyCore(TimeSpan.FromSeconds(thresholdSeconds));

        InitializeStateKey();

        uint restoredState = RestoreVisualState();
        _core.SetVisualState(restoredState);

        _initialRender = RunSafeAsync(async () =>
        {
            await Connection.SetStateAsync(restoredState).ConfigureAwait(false);
            await Connection.SetDefaultImageAsync().ConfigureAwait(false);
        });
        _telemetryDisplay = ReadTelemetryDisplay(payload.Settings);
        _directTelemetry = Settings.DirectTelemetryToggle;
        Connection.OnTitleParametersDidChange += OnTitleParametersChanged;
        _telemetryDisplayUpdates = new(
            token => TelemetryService.WatchStateAsync(snapshot =>
            {
                TelemetryDisplaySettings display = Volatile.Read(ref _telemetryDisplay);
                return Volatile.Read(ref _directTelemetry)
                    ? (display.Selection, TelemetryCatalog.GetToggle(display.Selection, snapshot))
                    : ((string?)null, (bool?)null);
            }, token),
            RenderTelemetryDisplayAsync);
        _telemetryWatcher = new TelemetryToggleWatcher(TelemetryService.WatchToggleAsync, ApplyTelemetryStateAsync);
        _telemetryWatcher.SetSelection(_directTelemetry ? null : Settings.TelemetrySelection);
        StateService.ThemeChanged += OnThemeChanged;
    }

    public override void KeyPressed(KeyPayload payload)
    {
        try
        {
            bool direct = Settings.DirectTelemetryToggle;
            if (!_pressRoute.TryBegin(direct)) return;
            if (direct)
            {
                string? selection = Settings.TelemetrySelection;
                _ = RunSafeAsync(() => ExecuteTelemetryToggleAsync(selection));
                return;
            }
            DateTime now = DateTime.UtcNow;
            int pressId = _core.OnKeyDown(now);
            _activePressId = pressId;

            if (!string.IsNullOrWhiteSpace(Settings.TelemetrySelection))
            {
                _holdCts?.Cancel();
                _holdCts?.Dispose();
                _holdCts = null;
                return;
            }

            CancellationTokenSource? previous = Interlocked.Exchange(ref _holdCts, new CancellationTokenSource());
            previous?.Cancel();
            previous?.Dispose();

            CancellationToken token = _holdCts!.Token;
            TimeSpan holdThreshold = TimeSpan.FromSeconds(Volatile.Read(ref _holdThresholdSeconds));
            _ = RunSafeAsync(async () =>
            {
                await Task.Delay(holdThreshold, token).ConfigureAwait(false);
                ToggleKeyDecision decision = _core.OnHoldThresholdElapsed(pressId);

                if (decision.ImmediateEffects.Count > 0)
                {
                    Log.Debug($"[{nameof(ToggleKey)}] HoldThreshold pressId={pressId} -> reset state={_core.GetVisualState()}");
                }

                await ApplyEffectsAsync(decision.ImmediateEffects).ConfigureAwait(false);

                if (decision.ImmediateEffects.Count > 0)
                {
                    try
                    {
                        await Connection.ShowAlert().ConfigureAwait(false);
                        Volatile.Write(ref _resetAlertPressId, pressId);
                    }
                    catch (Exception ex)
                    {
                        Log.Err($"[{nameof(ToggleKey)}] Failed to show alert: {ex.Message}", ex);
                    }
                }
            });
        }
        catch (Exception ex)
        {
            _pressRoute.End();
            Log.Err($"{GetType().Name}: {ex.Message}", ex);
        }
    }

    [ExcludeFromCodeCoverage]
    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        base.ReceivedSettings(payload);
        Volatile.Write(ref _telemetryDisplay, ReadTelemetryDisplay(payload.Settings));
        Volatile.Write(ref _directTelemetry, Settings.DirectTelemetryToggle);

        double thresholdSeconds = Settings.ResetHoldSeconds ?? DefaultResetHoldSeconds;
        if (!double.IsFinite(thresholdSeconds))
        {
            thresholdSeconds = DefaultResetHoldSeconds;
        }

        thresholdSeconds = Math.Clamp(thresholdSeconds, MinResetHoldSeconds, MaxResetHoldSeconds);
        Volatile.Write(ref _holdThresholdSeconds, thresholdSeconds);
        _core.SetHoldThreshold(TimeSpan.FromSeconds(thresholdSeconds));
        if (!string.IsNullOrWhiteSpace(Settings.TelemetrySelection))
        {
            _ = CancelHoldAsync();
        }
        _telemetryWatcher.SetSelection(Settings.DirectTelemetryToggle ? null : Settings.TelemetrySelection);
        _telemetryDisplayUpdates.RequestUpdate();
    }

    public override void KeyReleased(KeyPayload payload)
    {
        if (_pressRoute.End() != TogglePressKind.Binding) return;
        _ = RunSafeAsync(() => HandleKeyReleasedAsync(payload));
    }

    public override void Dispose()
    {
        _telemetryWatcher.Dispose();
        _telemetryDisplayUpdates.Dispose();
        Connection.OnTitleParametersDidChange -= OnTitleParametersChanged;
        StateService.ThemeChanged -= OnThemeChanged;
        _holdCts?.Cancel();
        _holdCts?.Dispose();
        _holdCts = null;

        CancellationTokenSource? lifetimeCts = Interlocked.Exchange(ref _lifetimeCts, null);
        if (lifetimeCts != null)
        {
            lifetimeCts.Cancel();
            lifetimeCts.Dispose();
        }

        base.Dispose();
    }

    internal static TelemetryDisplaySettings ReadTelemetryDisplay(JObject? settings) =>
        TelemetryDisplaySettings.From(settings) with
        {
            Selection = settings?["telemetrySelection"] is { Type: JTokenType.String } value
                ? value.Value<string>() : null,
            InstrumentStyle = settings?["instrumentStyle"] is { Type: JTokenType.Boolean } style && style.Value<bool>()
        };

    private async Task ExecuteTelemetryToggleAsync(string? selection)
    {
        CancellationToken token = _lifetimeToken;
        if (token.IsCancellationRequested) return;
        bool success = !string.IsNullOrWhiteSpace(selection) && await _telemetryExecutor.ExecuteAsync(
            ct => TelemetryService.WatchToggleAsync(selection, ct),
            async (target, ct) => (await TelemetryService.SetToggleAsync(selection, target, ct).ConfigureAwait(false)).IsSuccess,
            token).ConfigureAwait(false);
        if (success && !token.IsCancellationRequested)
            PlayClickSoundIfConfigured();
        else if (!token.IsCancellationRequested)
            await Connection.ShowAlert().ConfigureAwait(false);
    }

    private void OnTitleParametersChanged(object? sender, SDEventReceivedEventArgs<TitleParametersDidChange> args)
    {
        Volatile.Write(ref _titleParameters, args.Event?.Payload?.TitleParameters);
        _telemetryDisplayUpdates.RequestUpdate();
    }

    private void OnThemeChanged() => _telemetryDisplayUpdates.RequestUpdate();

    private async Task RenderTelemetryDisplayAsync(CancellationToken token)
    {
        await _initialRender.WaitAsync(token).ConfigureAwait(false);
        TelemetryDisplaySettings settings = Volatile.Read(ref _telemetryDisplay);
        if (!Volatile.Read(ref _directTelemetry))
        {
            bool wasRendered = _telemetryDisplayRendered;
            if (_telemetryDisplayRendered) await Connection.SetTitleAsync(null).ConfigureAwait(false);
            TelemetryKeyFace? localFace = settings.InstrumentStyle
                ? TelemetryKeyFace.Local(_core.GetVisualState() != 0,
                    await ThemeService.GetPaletteAsync(StateService, token).ConfigureAwait(false), settings.InstrumentDesign)
                : null;
            if (localFace is { } instrument && (!_telemetryImageSet || localFace != _lastTelemetryFace))
                await Connection.SetImageAsync(instrument.ToDataUrl()).ConfigureAwait(false);
            else if (localFace == null && _telemetryImageSet)
                await Connection.SetDefaultImageAsync().ConfigureAwait(false);
            _telemetryImageSet = localFace != null;
            _telemetryDisplayRendered = false;
            _lastTelemetryDisplay = null;
            _lastTelemetryFace = localFace;
            if (wasRendered && TelemetryCatalog.GetToggle(Settings.TelemetrySelection, TelemetryService.Snapshot) is { } restoredState)
                await ApplyTelemetryStateAsync(restoredState, token).ConfigureAwait(false);
            return;
        }

        bool? state = TelemetryCatalog.GetToggle(settings.Selection, TelemetryService.Snapshot);
        TelemetryOption? option = TelemetryCatalog.Toggles.FirstOrDefault(item => item.Value == settings.Selection);
        string value = TelemetryCatalog.GetToggleStateLabel(settings.Selection, state);
        TelemetryKeyDisplay display = TelemetryKeyDisplay.Create(settings, option, true, state, value,
            Volatile.Read(ref _titleParameters));
        TelemetryKeyFace? face = settings.InstrumentStyle
            ? TelemetryKeyFace.Create(true, state, value, null, TelemetrySeverity.Normal,
                await ThemeService.GetPaletteAsync(StateService, token).ConfigureAwait(false))
                with { Design = settings.InstrumentDesign } : null;
        token.ThrowIfCancellationRequested();
        if (display.NeedsStateUpdate(_lastTelemetryDisplay))
            await Connection.SetStateAsync(display.State!.Value).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!_telemetryDisplayRendered || face != _lastTelemetryFace)
        {
            if (face is { } instrument)
            {
                await Connection.SetImageAsync(instrument.ToDataUrl()).ConfigureAwait(false);
                _telemetryImageSet = true;
            }
            else if (_telemetryImageSet)
            {
                await Connection.SetDefaultImageAsync().ConfigureAwait(false);
                _telemetryImageSet = false;
            }
        }
        token.ThrowIfCancellationRequested();
        if (!_telemetryDisplayRendered || _lastTelemetryDisplay?.Title != display.Title)
            await Connection.SetTitleAsync(display.Title).ConfigureAwait(false);
        _telemetryDisplayRendered = true;
        _lastTelemetryDisplay = display;
        _lastTelemetryFace = face;
    }

    private async Task ApplyEffectsAsync(IReadOnlyList<ToggleKeyEffect> effects)
    {
        if (effects.Count == 0)
        {
            return;
        }

        foreach (ToggleKeyEffect effect in effects)
        {
            switch (effect.Kind)
            {
                case ToggleKeyEffectKind.SetVisualState:
                    if (effect.State is { } state)
                    {
                        uint normalized = state == 0 ? 0u : 1u;
                        PersistVisualState(normalized);
                        await Connection.SetStateAsync(normalized).ConfigureAwait(false);
                        _telemetryDisplayUpdates.RequestUpdate();
                    }

                    continue;
                case ToggleKeyEffectKind.PlayClickSound:
                    PlayClickSoundIfConfigured();
                    continue;
                default:
                    continue;
            }
        }
    }

    private async Task HandleKeyReleasedAsync(KeyPayload payload)
    {
        _ = payload;
        CancellationToken lifetimeToken = _lifetimeCts?.Token ?? CancellationToken.None;

        await CancelHoldAsync().ConfigureAwait(false);

        DateTime now = DateTime.UtcNow;
        int pressId = _activePressId;

        bool telemetryMode = !string.IsNullOrWhiteSpace(Settings.TelemetrySelection);
        ToggleKeyDecision decision = telemetryMode
            ? _core.OnKeyUpExternalState(now, pressId)
            : _core.OnKeyUp(now, pressId);
        await ApplyEffectsAsync(decision.ImmediateEffects).ConfigureAwait(false);

        if (decision.ExecuteId == null)
        {
            await HandleSuppressedKeyUpAsync(pressId, decision, lifetimeToken).ConfigureAwait(false);
            return;
        }

        (KeybindingAction, string)? validationResult = ValidateAndResolve();
        if (validationResult == null)
        {
            _ = _core.OnExecutionCompleted(decision.ExecuteId.Value, false);
            Log.Debug($"[{nameof(ToggleKey)}] KeyUp pressId={pressId} invalid/unavailable");
            return;
        }

        string executableBinding = validationResult.Value.Item2;
#if DEBUG
        KeybindingAction action = validationResult.Value.Item1;
        Log.Debug($"[{nameof(ToggleKey)}] Execute pressId={pressId} sdkState={payload.State} action={action.ActionName}");
#endif

        bool success = await KeybindingService.ExecutePressNoRepeatAsync(
                Settings.Function!,
                executableBinding,
                lifetimeToken)
            .ConfigureAwait(false);

        Log.Debug($"[{nameof(ToggleKey)}] Execute completed pressId={pressId} success={success}");

        IReadOnlyList<ToggleKeyEffect> effects = _core.OnExecutionCompleted(
            decision.ExecuteId.Value,
            success,
            !string.IsNullOrWhiteSpace(Settings.TelemetrySelection));
        await ApplyEffectsAsync(effects).ConfigureAwait(false);
    }

    private async Task ApplyTelemetryStateAsync(bool state, CancellationToken token)
    {
        await _initialRender.WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        uint visualState = state ? 1u : 0u;
        await Connection.SetStateAsync(visualState).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        _core.SetVisualState(visualState);
        PersistVisualState(visualState);
        _telemetryDisplayUpdates.RequestUpdate();
    }

    private async Task CancelHoldAsync()
    {
        CancellationTokenSource? holdCts = _holdCts;
        if (holdCts == null)
        {
            return;
        }

        try
        {
            await holdCts.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // CTS can be disposed concurrently (e.g., replaced in KeyPressed).
        }
    }

    private async Task HandleSuppressedKeyUpAsync(int pressId, ToggleKeyDecision decision, CancellationToken lifetimeToken)
    {
        // If the threshold timer did the reset, we may need to force a refresh to clear the alert image.
        if (Volatile.Read(ref _resetAlertPressId) == pressId)
        {
            try
            {
                await Connection.SetStateAsync(_core.GetVisualState()).ConfigureAwait(false);
                Volatile.Write(ref _resetAlertPressId, 0);
            }
            catch (Exception ex)
            {
                Log.Err($"[{nameof(ToggleKey)}] Failed to refresh state after reset: {ex.Message}", ex);
            }
        }

        // If KeyUp handled the reset (timer was delayed/canceled), show the alert briefly.
        if (decision.ImmediateEffects.Count > 0)
        {
            try
            {
                await Connection.ShowAlert().ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromMilliseconds(250), lifetimeToken).ConfigureAwait(false);
                await Connection.SetStateAsync(_core.GetVisualState()).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected if the action is disposed while waiting.
            }
            catch (Exception ex)
            {
                Log.Err($"[{nameof(ToggleKey)}] Failed to show alert: {ex.Message}", ex);
            }
        }
    }

    private static Task RunSafeAsync(Func<Task> work) =>
        Task.Run(async () =>
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected when the action is disposed or hold timer is canceled.
            }
            catch (Exception ex)
            {
                Log.Err($"[{nameof(ToggleKey)}] Background task failed: {ex.Message}", ex);
            }
        });

    private void InitializeStateKey()
    {
        // ContextId is the Stream Deck action instance identity.
        // This stays stable across action recreation during page switches, but resets on app restart.
        _stateKey = Connection.ContextId ?? string.Empty;
    }

    private uint RestoreVisualState()
    {
        if (!string.IsNullOrWhiteSpace(_stateKey) && s_visualStatesByKey.TryGetValue(_stateKey, out uint state))
        {
            return state == 0 ? 0u : 1u;
        }

        return 0;
    }

    private void PersistVisualState(uint state)
    {
        if (string.IsNullOrWhiteSpace(_stateKey))
        {
            return;
        }

        s_visualStatesByKey[_stateKey] = state == 0 ? 0u : 1u;
    }

    /// <summary>
    ///     Validates and resolves keybinding action.
    ///     Marked as [ExcludeFromCodeCoverage] because:
    ///     - Depends on Stream Deck SDK runtime (SDConnection, InitialPayload, KeybindingService)
    ///     - SDK cannot be properly mocked without external dependencies
    ///     - Requires running Stream Deck host application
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
}

internal enum TogglePressKind { None, Binding, DirectTelemetry }

internal sealed class TogglePressRoute
{
    private int _active;

    internal bool TryBegin(bool direct) =>
        Interlocked.CompareExchange(ref _active, (int)(direct ? TogglePressKind.DirectTelemetry : TogglePressKind.Binding), 0) == 0;

    internal TogglePressKind End() => (TogglePressKind)Interlocked.Exchange(ref _active, 0);
}

internal enum ToggleKeyEffectKind
{
    SetVisualState,
    PlayClickSound
}

internal readonly record struct ToggleKeyEffect(ToggleKeyEffectKind Kind, uint? State = null);

internal readonly record struct ToggleKeyDecision(int? ExecuteId, IReadOnlyList<ToggleKeyEffect> ImmediateEffects);

/// <summary>
///     SDK-independent core state machine for ToggleKey.
/// </summary>
internal sealed class ToggleKeyCore(TimeSpan holdThreshold)
{
    private readonly Lock _gate = new();

    private TimeSpan _holdThreshold = holdThreshold;

    private bool _isHeld;
    private DateTime _keyDownAt;
    private int _nextExecuteId;
    private int? _pendingExecuteId;

    private int _pressId;
    private bool _resetTriggeredForPress;
    private uint _visualState;

    public void SetHoldThreshold(TimeSpan holdThreshold)
    {
        lock (_gate)
        {
            _holdThreshold = holdThreshold;
        }
    }

    public uint GetVisualState()
    {
        lock (_gate)
        {
            return _visualState;
        }
    }

    public void SetVisualState(uint state)
    {
        lock (_gate)
        {
            _visualState = state == 0 ? 0u : 1u;
        }
    }

    public int OnKeyDown(DateTime utcNow)
    {
        lock (_gate)
        {
            _pressId++;
            _isHeld = true;
            _resetTriggeredForPress = false;
            _pendingExecuteId = null;
            _keyDownAt = utcNow;
            return _pressId;
        }
    }

    public ToggleKeyDecision OnHoldThresholdElapsed(int pressId)
    {
        lock (_gate)
        {
            if (pressId != _pressId || !_isHeld || _resetTriggeredForPress)
            {
                return new ToggleKeyDecision(null, []);
            }

            _resetTriggeredForPress = true;
            uint newState = ToggleState(_visualState);
            _visualState = newState;

            return new ToggleKeyDecision(null,
            [
                new ToggleKeyEffect(ToggleKeyEffectKind.SetVisualState, newState),
                new ToggleKeyEffect(ToggleKeyEffectKind.PlayClickSound)
            ]);
        }
    }

    public ToggleKeyDecision OnKeyUp(DateTime utcNow, int pressId)
    {
        lock (_gate)
        {
            if (pressId != _pressId)
            {
                return new ToggleKeyDecision(null, []);
            }

            _isHeld = false;

            if (_resetTriggeredForPress)
            {
                return new ToggleKeyDecision(null, []);
            }

            TimeSpan held = utcNow - _keyDownAt;
            if (held >= _holdThreshold)
            {
                // Defensive: if the timer was delayed, treat as long hold and suppress execution.
                _resetTriggeredForPress = true;
                uint newState = ToggleState(_visualState);
                _visualState = newState;

                return new ToggleKeyDecision(null,
                [
                    new ToggleKeyEffect(ToggleKeyEffectKind.SetVisualState, newState),
                    new ToggleKeyEffect(ToggleKeyEffectKind.PlayClickSound)
                ]);
            }

            int executeId = ++_nextExecuteId;
            _pendingExecuteId = executeId;
            return new ToggleKeyDecision(executeId, []);
        }
    }

    public ToggleKeyDecision OnKeyUpExternalState(DateTime utcNow, int pressId)
    {
        lock (_gate)
        {
            if (pressId != _pressId)
            {
                return new ToggleKeyDecision(null, []);
            }

            _isHeld = false;

            TimeSpan held = utcNow - _keyDownAt;
            if (held >= _holdThreshold)
            {
                return new ToggleKeyDecision(null, []);
            }

            int executeId = ++_nextExecuteId;
            _pendingExecuteId = executeId;
            return new ToggleKeyDecision(executeId, []);
        }
    }

    public IReadOnlyList<ToggleKeyEffect> OnExecutionCompleted(int executeId, bool success, bool externalState = false)
    {
        lock (_gate)
        {
            if (_pendingExecuteId != executeId)
            {
                return [];
            }

            _pendingExecuteId = null;

            if (!success)
            {
                return [];
            }

            if (externalState)
            {
                return [new ToggleKeyEffect(ToggleKeyEffectKind.PlayClickSound)];
            }

            uint newState = ToggleState(_visualState);
            _visualState = newState;
            return
            [
                new ToggleKeyEffect(ToggleKeyEffectKind.SetVisualState, newState),
                new ToggleKeyEffect(ToggleKeyEffectKind.PlayClickSound)
            ];
        }
    }

    private static uint ToggleState(uint current) => current == 0 ? 1u : 0u;
}
