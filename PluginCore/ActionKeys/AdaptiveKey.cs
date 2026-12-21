using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.Common;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Audio;
using SCStreamDeck.Services.Keybinding;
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
    private readonly TelemetryRuleSequenceExecutor _sequence = new();
    private readonly CancellationTokenSource _telemetryStop = new();
    private readonly CancellationToken _telemetryToken;
    private readonly TelemetryRuleSoundTracker _ruleSounds;
    private readonly TelemetryRuleBlink _ruleBlink;
    private readonly TelemetryRuleImageSource _ruleImages = new();
    private readonly TelemetryUpdatePump<(string?, string, double?, TelemetrySeverity, TelemetryRuleResult?)> _displayUpdates;
    private TelemetryDisplaySettings _displaySettings;
    private TelemetryDisplayRule[] _smartRules;
    private bool _displayEnabled;
    private bool _smartEnabled;
    private bool _displayWasRendered;
    private bool _displayImageSet;
    private TelemetryKeyDisplay? _lastDisplay;
    private TelemetryKeyFace? _lastFace;
    private string? _lastRuleImage;
    private TitleParameters? _titleParameters;
    private int _disposed;

    public AdaptiveKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        _telemetryToken = _telemetryStop.Token;
        _displaySettings = ReadDisplaySettings(payload.Settings);
        _displayEnabled = DisplayEnabled(payload.Settings);
        _smartRules = TelemetrySmartRules.Read(payload.Settings?["telemetryRules"]);
        _smartEnabled = SmartEnabled(payload.Settings);
        _ruleSounds = new TelemetryRuleSoundTracker(PlayRuleSound);
        _ruleSounds.Configure(_smartEnabled, _smartRules, () => TelemetryService.Snapshot);
        _ruleBlink = new(() => _displayUpdates?.RequestUpdate());
        TelemetryService.StatusChanged += SendTelemetryAvailability;
        StateService.TelemetryPreferenceChanged += SendTelemetryAvailability;
        StateService.ThemeChanged += OnThemeChanged;
        Connection.OnPropertyInspectorDidAppear += OnTelemetryInspector;
        Connection.OnSendToPlugin += OnTelemetryMessage;
        Connection.OnTitleParametersDidChange += OnTitleParametersChanged;
        _displayUpdates = new(WatchDisplayAsync, RenderDisplayAsync);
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
        _ruleSounds.Dispose();
        _ruleBlink.Dispose();
        _displayUpdates.Dispose();
        TelemetryService.StatusChanged -= SendTelemetryAvailability;
        StateService.TelemetryPreferenceChanged -= SendTelemetryAvailability;
        StateService.ThemeChanged -= OnThemeChanged;
        Connection.OnPropertyInspectorDidAppear -= OnTelemetryInspector;
        Connection.OnSendToPlugin -= OnTelemetryMessage;
        Connection.OnTitleParametersDidChange -= OnTitleParametersChanged;
        _telemetryStop.Dispose();
        base.Dispose();
    }

    #endregion

    #region Private Methods

    internal static bool DisplayEnabled(JObject? settings) =>
        settings?["telemetryDisplayEnabled"] is { Type: JTokenType.Boolean } enabled && enabled.Value<bool>();

    private void OnThemeChanged() => _displayUpdates.RequestUpdate();

    internal static bool SmartEnabled(JObject? settings) =>
        settings?["telemetryRulesEnabled"] is { Type: JTokenType.Boolean } enabled && enabled.Value<bool>();

    internal static TelemetryDisplaySettings ReadDisplaySettings(JObject? settings) =>
        TelemetryDisplaySettings.From(settings) with
        {
            InstrumentStyle = settings?["instrumentStyle"] is { Type: JTokenType.Boolean } style && style.Value<bool>()
        };

    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        base.ReceivedSettings(payload);
        Volatile.Write(ref _displaySettings, ReadDisplaySettings(payload.Settings));
        Volatile.Write(ref _displayEnabled, DisplayEnabled(payload.Settings));
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(payload.Settings?["telemetryRules"]);
        bool smartEnabled = SmartEnabled(payload.Settings);
        _ruleSounds.Configure(smartEnabled, rules, () => TelemetryService.Snapshot);
        Volatile.Write(ref _smartRules, rules);
        Volatile.Write(ref _smartEnabled, smartEnabled);
        _displayUpdates.RequestUpdate();
    }

    private IAsyncEnumerable<(string?, string, double?, TelemetrySeverity, TelemetryRuleResult?)> WatchDisplayAsync(CancellationToken token) =>
        TelemetryService.WatchStateAsync(snapshot =>
        {
            _ruleSounds.Observe(() => TelemetryService.Snapshot, _telemetryToken);
            TelemetryDisplaySettings settings = Volatile.Read(ref _displaySettings);
            string? selection = settings.Selection;
            return (selection, TelemetryCatalog.GetStat(selection, snapshot, settings.FieldDisplay,
                    settings.CompactDisplay ? TelemetryDisplaySurface.Compact : TelemetryDisplaySurface.Title),
                TelemetryCatalog.GetStatFraction(selection, snapshot),
                TelemetryCatalog.GetStatSeverity(selection, snapshot, settings.FieldDisplay),
                Volatile.Read(ref _smartEnabled) ? TelemetrySmartRules.Evaluate(Volatile.Read(ref _smartRules), snapshot) : null);
        }, token);

    private async Task RenderDisplayAsync(CancellationToken token)
    {
        bool displayEnabled = Volatile.Read(ref _displayEnabled);
        string? directAction = Settings.DirectTelemetryAction;
        TelemetrySnapshot snapshot = TelemetryService.Snapshot;
        TelemetryRuleResult? smartResult = Volatile.Read(ref _smartEnabled)
            ? TelemetrySmartRules.Evaluate(Volatile.Read(ref _smartRules), snapshot) : null;
        _ruleBlink.Configure(smartResult is { Blink: true } ? smartResult.Index : null);
        TelemetryDisplaySettings settings = Volatile.Read(ref _displaySettings);
        if (!displayEnabled && string.IsNullOrWhiteSpace(directAction) && smartResult == null)
        {
            if (_displayWasRendered)
            {
                token.ThrowIfCancellationRequested();
                await Connection.SetTitleAsync(null).ConfigureAwait(false);
            }
            TelemetryKeyFace? localFace = settings.InstrumentStyle
                ? TelemetryKeyFace.Local(null, await ThemeService.GetPaletteAsync(StateService, token).ConfigureAwait(false),
                    settings.InstrumentDesign) : null;
            if (localFace is { } instrument && (!_displayImageSet || localFace != _lastFace || _lastRuleImage != null))
                await Connection.SetImageAsync(instrument.ToDataUrl()).ConfigureAwait(false);
            else if (localFace == null && _displayImageSet)
                await Connection.SetDefaultImageAsync().ConfigureAwait(false);
            _displayWasRendered = false;
            _displayImageSet = localFace != null;
            _lastDisplay = null;
            _lastFace = localFace;
            _lastRuleImage = null;
            return;
        }

        TelemetryOption? option = TelemetryService.StatOptions.FirstOrDefault(item => item.Value == settings.Selection);
        string value = TelemetryCatalog.GetStat(settings.Selection, snapshot, settings.FieldDisplay,
            settings.CompactDisplay ? TelemetryDisplaySurface.Compact : TelemetryDisplaySurface.Title);
        TelemetryKeyDisplay display = displayEnabled
            ? TelemetryKeyDisplay.Create(settings, option, false, null, value, Volatile.Read(ref _titleParameters))
            : new TelemetryKeyDisplay(!string.IsNullOrWhiteSpace(directAction) && Settings.DirectTelemetryShowLabel != false
                ? TelemetryActionCatalog.Label(directAction) : "", null);
        if (smartResult != null)
            display = new TelemetryKeyDisplay(_ruleBlink.Visible
                ? TelemetryTitleFormatter.Format("", smartResult.Text, Volatile.Read(ref _titleParameters)) : "", null);
        var palette = await ThemeService.GetPaletteAsync(StateService, token).ConfigureAwait(false);
        TelemetryKeyFace? face = displayEnabled && settings.InstrumentStyle
            ? TelemetryKeyFace.Create(false, null, value, TelemetryCatalog.GetStatFraction(settings.Selection, snapshot),
                RuleAccent(smartResult, TelemetryCatalog.GetStatSeverity(settings.Selection, snapshot, settings.FieldDisplay)), palette)
                with
            { Design = settings.InstrumentDesign }
            : settings.InstrumentStyle
                ? TelemetryKeyFace.Local(null, palette, settings.InstrumentDesign, smartResult?.Accent ?? TelemetrySeverity.Normal)
                : null;
        string? ruleImage = await _ruleImages.ReadAsync(smartResult?.ImagePath, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!_displayWasRendered || ruleImage != _lastRuleImage || (ruleImage == null && face != _lastFace))
        {
            if (ruleImage != null)
            {
                await Connection.SetImageAsync(ruleImage).ConfigureAwait(false);
                _displayImageSet = true;
            }
            else if (face is { } instrument)
            {
                await Connection.SetImageAsync(instrument.ToDataUrl()).ConfigureAwait(false);
                _displayImageSet = true;
            }
            else if (_displayImageSet)
            {
                await Connection.SetDefaultImageAsync().ConfigureAwait(false);
                _displayImageSet = false;
            }
        }
        token.ThrowIfCancellationRequested();
        if (!_displayWasRendered || _lastDisplay?.Title != display.Title)
            await Connection.SetTitleAsync(display.Title).ConfigureAwait(false);
        _lastDisplay = display;
        _lastFace = face;
        _lastRuleImage = ruleImage;
        _displayWasRendered = true;
    }

    internal static TelemetrySeverity RuleAccent(TelemetryRuleResult? rule, TelemetrySeverity severity) =>
        severity == TelemetrySeverity.Unavailable ? severity : rule?.Accent ?? severity;

    private void PlayRuleSound(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            ServiceLocator.GetService<AudioPlayerService>().Play(path);
        }
        catch (Exception ex)
        {
            Log.Warn($"[Telemetry] Rule sound playback failed: {ex.Message}");
        }
    }

    private void OnTitleParametersChanged(object? sender, SDEventReceivedEventArgs<TitleParametersDidChange> args)
    {
        Volatile.Write(ref _titleParameters, args.Event?.Payload?.TitleParameters);
        _displayUpdates.RequestUpdate();
    }

    private async Task ProcessKeyEventAsync(bool isKeyDown)
    {
        if (!isKeyDown)
        {
            await _pressRouter.ReleaseAsync().ConfigureAwait(false);
            return;
        }

        TelemetryRuleResult? matched = Volatile.Read(ref _smartEnabled)
            ? TelemetrySmartRules.Evaluate(Volatile.Read(ref _smartRules), TelemetryService.Snapshot) : null;
        if (matched?.Sequence is { } sequence)
        {
            Dictionary<string, string> bindings = new(StringComparer.Ordinal);
            bool valid = sequence.Valid;
            foreach (TelemetryRuleActionStep step in sequence.Steps.Where(step => step.Type == "function"))
            {
                (KeybindingAction, string)? resolved = ValidateAndResolve(step.Value);
                if (resolved == null) valid = false;
                else bindings[step.Value] = resolved.Value.Item2;
            }
            sequence = sequence with { Valid = valid };
            bool sequenceSuccess = await _pressRouter.PressAsync(new TelemetryPressSelection(null, "sequence", false),
                () => Task.FromResult(false), () => false,
                () => _sequence.ExecuteAsync(sequence, (step, token) => step.Type == "function"
                    ? KeybindingService.ExecutePressNoRepeatAsync(step.Value, bindings[step.Value], token)
                    : _telemetryExecutor.ExecuteAsync(true, step.Value, TelemetryService.TriggerActionAsync, token),
                    _telemetryToken),
                _ => Task.FromResult(false), () => !_sequence.IsRunning).ConfigureAwait(false);
            if (!sequenceSuccess && !_telemetryToken.IsCancellationRequested)
                await Connection.ShowAlert().ConfigureAwait(false);
            return;
        }
        TelemetryRulePressAction? ruleAction = matched?.PressAction;
        TelemetryPressSelection selection = TelemetryPressRouter.Select(ruleAction, Settings.Function,
            Settings.DirectTelemetryAction);
        string? functionName = selection.Function;
        string? directAction = selection.DirectAction;
        bool directTelemetry = !string.IsNullOrWhiteSpace(directAction);
        bool displayOnly = !directTelemetry && Volatile.Read(ref _displayEnabled) && string.IsNullOrWhiteSpace(functionName);
        if (displayOnly) selection = selection with { ForceBinding = true };
        string? name = KeybindingService.TryGetAction(functionName, out KeybindingAction? selected)
            ? selected?.ActionName : null;
        (KeybindingAction, string)? binding = directTelemetry || displayOnly ? null : ValidateAndResolve(functionName);
        bool preferredTelemetry = false;
        bool sequenceBusy = false;
        bool success = await _pressRouter.PressAsync(selection,
            async () => preferredTelemetry = await StateService.GetPreferTelemetryAsync(_telemetryToken).ConfigureAwait(false),
            () => TelemetryPressRouter.SupportsOneShot(selected) ? TelemetryService.IsActionAvailable(name) : false,
            () => _telemetryExecutor.ExecuteAsync(true, directTelemetry ? directAction : name,
                TelemetryService.TriggerActionAsync, _telemetryToken),
            pressed => displayOnly ? Task.FromResult(true) : ExecuteBindingEventAsync(pressed, functionName, binding),
            () => !(sequenceBusy = _sequence.IsRunning))
            .ConfigureAwait(false);
        if (!success && (directTelemetry || preferredTelemetry || sequenceBusy) && !_telemetryToken.IsCancellationRequested)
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
                ["preferTelemetry"] = preferTelemetry,
                ["directTelemetryActions"] = new JArray(TelemetryService.GetActionOptions(
                        Settings.DirectTelemetryAction, KeybindingService.GetAllActions())
                    .Select(option => new JObject
                    {
                        ["value"] = option.Value,
                        ["text"] = option.Text,
                        ["group"] = option.Group,
                        ["available"] = TelemetryService.IsActionAvailable(option.Value) is { } available
                            ? new JValue(available) : JValue.CreateNull()
                    })),
                ["ruleFunctions"] = BuildRuleFunctions(KeybindingService.GetAllActions()),
                ["options"] = new JArray(TelemetryService.StatOptions.Select(option => new JObject
                {
                    ["value"] = option.Value,
                    ["text"] = option.Text,
                    ["group"] = option.Group,
                    ["field"] = option.Field == null ? null : new JObject
                    {
                        ["kind"] = option.Field.Kind.ToString(),
                        ["unit"] = TelemetryCatalog.DisplayRules(option.Field, null).Unit,
                        ["precision"] = TelemetryCatalog.DisplayRules(option.Field, null).Precision,
                        ["multiplier"] = TelemetryCatalog.DisplayRules(option.Field, null).Multiplier
                    }
                }))
            })
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (!_telemetryToken.IsCancellationRequested)
                Log.Warn($"[Telemetry] Adaptive key availability update failed: {ex.Message}");
        }
    }

    internal static JArray BuildRuleFunctions(IReadOnlyList<KeybindingAction> actions)
    {
        var counts = actions.GroupBy(action => action.ActionName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        return new JArray(actions.Where(action => GetExecutableBinding(action) != null)
            .Select(action => new JObject
            {
                ["value"] = FunctionsPayloadBuilder.BuildV2Id(action.ActionName, action.MapName),
                ["legacyValue"] = counts[action.ActionName] == 1 ? action.ActionName : null,
                ["text"] = string.IsNullOrWhiteSpace(action.UiLabel) ? action.ActionName : action.UiLabel,
                ["group"] = string.IsNullOrWhiteSpace(action.MapLabel) ? action.MapName : action.MapLabel
            }));
    }

    private Task<bool> ExecuteBindingEventAsync(bool isKeyDown, string? functionName,
        (KeybindingAction, string)? validationResult)
    {
        if (validationResult == null)
        {
            return Task.FromResult(false);
        }

        (KeybindingAction action, string executableBinding) = validationResult.Value;

        KeybindingExecutionContext context = new()
        {
            ActionName = functionName!,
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
    private (KeybindingAction, string)? ValidateAndResolve(string? functionName)
    {
        if (string.IsNullOrWhiteSpace(functionName) || !CanExecuteBindings)
        {
            return null;
        }

        if (!KeybindingService.TryGetAction(functionName, out KeybindingAction? action) || action == null)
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
