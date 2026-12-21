using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck.ActionKeys;

public abstract class TelemetryKey : KeypadBase
{
    private readonly TelemetryService _telemetry;
    private readonly bool _toggle;
    private readonly PluginLocaleService _locale;
    private readonly StateService _stateService;
    private readonly ThemeService _themeService;
    private readonly TelemetryToggleExecutor _toggleExecutor = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;
    private readonly TelemetryUpdatePump<(string? Selection, bool? State, string? Value, double? Fraction, TelemetrySeverity Severity)> _updates;
    private TelemetryDisplaySettings _settings;
    private TelemetryKeyDisplay? _lastDisplay;
    private TelemetryKeyFace? _lastFace;
    private int _forceRender;
    private int _disposed;
    private TitleParameters? _titleParameters;

    protected TelemetryKey(SDConnection connection, InitialPayload payload, bool toggle) : base(connection, payload)
    {
        _toggle = toggle;
        _lifetimeToken = _lifetime.Token;
        _settings = TelemetryDisplaySettings.From(payload.Settings);
        SCActionBaseDependencies dependencies = ActionDependencies.ForSCActionBase();
        _telemetry = dependencies.TelemetryService;
        _locale = dependencies.PluginLocaleService;
        _stateService = dependencies.StateService;
        _themeService = dependencies.ThemeService;
        _locale.LocaleChanged += OnLocaleChanged;
        Connection.OnPropertyInspectorDidAppear += OnInspectorAppeared;
        Connection.OnSendToPlugin += OnInspectorMessage;
        Connection.OnTitleParametersDidChange += OnTitleParametersChanged;
        _updates = new(WatchDisplayState, RenderAsync);
        _telemetry.StatusChanged += OnLocaleChanged;
        _stateService.ThemeChanged += OnThemeChanged;
    }

    public override void KeyPressed(KeyPayload payload)
    {
        if (_toggle && Volatile.Read(ref _disposed) == 0)
        {
            _ = ExecuteAsync();
        }
    }

    private async Task ExecuteAsync()
    {
        try
        {
            string selection = Volatile.Read(ref _settings).Selection ?? "";
            bool success = await _toggleExecutor.ExecuteAsync(
                token => _telemetry.WatchToggleAsync(selection, token),
                async (target, token) =>
                {
                    ActionResult result = await _telemetry.SetToggleAsync(selection, target, token).ConfigureAwait(false);
                    if (!result.IsSuccess) Log.Warn($"[Telemetry] Toggle request: {result.Status}");
                    return result.IsSuccess;
                }, _lifetimeToken).ConfigureAwait(false);
            if (!success)
            {
                await ShowAlertAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[Telemetry] Action failed: {ex.Message}");
            if (Volatile.Read(ref _disposed) == 0)
            {
                await ShowAlertAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task ShowAlertAsync()
    {
        try
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                await Connection.ShowAlert().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[Telemetry] Alert failed: {ex.Message}");
        }
    }

    public override void KeyReleased(KeyPayload payload) { }
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }

    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        Volatile.Write(ref _settings, TelemetryDisplaySettings.From(payload.Settings));
        Interlocked.Exchange(ref _forceRender, 1);
        _updates.RequestUpdate();
    }

    public override void OnTick() { }

    private IAsyncEnumerable<(string? Selection, bool? State, string? Value, double? Fraction, TelemetrySeverity Severity)> WatchDisplayState(CancellationToken token) =>
        _telemetry.WatchStateAsync(snapshot =>
        {
            TelemetryDisplaySettings settings = Volatile.Read(ref _settings);
            string? selection = settings.Selection;
            return _toggle
                ? (selection, TelemetryCatalog.GetToggle(selection, snapshot), null, (double?)null, TelemetrySeverity.Normal)
                : (selection, (bool?)null, TelemetryCatalog.GetStat(selection, snapshot, settings.FieldDisplay,
                    settings.CompactDisplay ? TelemetryDisplaySurface.Compact : TelemetryDisplaySurface.Title),
                    TelemetryCatalog.GetStatFraction(selection, snapshot),
                    TelemetryCatalog.GetStatSeverity(selection, snapshot, settings.FieldDisplay));
        }, token);

    private async Task RenderAsync(CancellationToken token)
    {
        try
        {
            bool force = Interlocked.Exchange(ref _forceRender, 0) != 0;
            TelemetryDisplaySettings settings = Volatile.Read(ref _settings);
            string? selection = settings.Selection;
            TelemetrySnapshot snapshot = _telemetry.Snapshot;
            TelemetryOption? option = (_toggle ? TelemetryCatalog.Toggles : _telemetry.StatOptions)
                .FirstOrDefault(item => item.Value == selection);
            bool? state = _toggle ? TelemetryCatalog.GetToggle(selection, snapshot) : null;
            string value = _toggle ? TelemetryCatalog.GetToggleStateLabel(selection, state)
                : TelemetryCatalog.GetStat(selection, snapshot, settings.FieldDisplay,
                    settings.CompactDisplay ? TelemetryDisplaySurface.Compact : TelemetryDisplaySurface.Title);
            TelemetryKeyDisplay display = TelemetryKeyDisplay.Create(
                settings, option, _toggle, state, value, Volatile.Read(ref _titleParameters));
            TelemetryKeyFace? face = settings.InstrumentStyle
                ? TelemetryKeyFace.Create(_toggle, state, value, _toggle ? null : TelemetryCatalog.GetStatFraction(selection, snapshot),
                    _toggle ? TelemetrySeverity.Normal : TelemetryCatalog.GetStatSeverity(selection, snapshot, settings.FieldDisplay),
                    await _themeService.GetPaletteAsync(_stateService, token).ConfigureAwait(false))
                : null;
            if (force || display != _lastDisplay || face != _lastFace)
            {
                token.ThrowIfCancellationRequested();
                if (display.NeedsStateUpdate(force ? null : _lastDisplay))
                {
                    await Connection.SetStateAsync(display.State!.Value).ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                if (force || !_lastDisplay.HasValue || face != _lastFace)
                {
                    if (face is { } instrument)
                        await Connection.SetImageAsync(instrument.ToDataUrl()).ConfigureAwait(false);
                    else
                        await Connection.SetDefaultImageAsync().ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                if (force || !_lastDisplay.HasValue || _lastDisplay.Value.Title != display.Title)
                {
                    await Connection.SetTitleAsync(display.Title).ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested();
                _lastDisplay = display;
                _lastFace = face;
            }
        }
        catch
        {
            Interlocked.Exchange(ref _forceRender, 1);
            throw;
        }
    }

    private void OnInspectorAppeared(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e) =>
        _ = SendOptionsAsync();

    private void OnInspectorMessage(object? sender, SDEventReceivedEventArgs<SendToPlugin> e) =>
        _ = SendOptionsAsync();

    private void OnLocaleChanged()
    {
        Interlocked.Exchange(ref _forceRender, 1);
        _updates.RequestUpdate();
        _ = SendOptionsAsync();
    }

    private void OnThemeChanged() => _updates.RequestUpdate();

    private void OnTitleParametersChanged(object? sender, SDEventReceivedEventArgs<TitleParametersDidChange> e)
    {
        Volatile.Write(ref _titleParameters, e.Event?.Payload?.TitleParameters);
        Interlocked.Exchange(ref _forceRender, 1);
        _updates.RequestUpdate();
    }

    private async Task SendOptionsAsync()
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try
        {
            JArray options = new((_toggle ? TelemetryCatalog.Toggles : _telemetry.StatOptions).Select(item =>
                new JObject
                {
                    ["value"] = item.Value,
                    ["text"] = item.Text,
                    ["group"] = item.Group,
                    ["available"] = _toggle ? _telemetry.IsToggleAvailable(item.Value) : true,
                    ["field"] = item.Field == null ? null : new JObject
                    {
                        ["kind"] = item.Field.Kind.ToString(),
                        ["unit"] = TelemetryCatalog.DisplayRules(item.Field, null).Unit,
                        ["multiplier"] = TelemetryCatalog.DisplayRules(item.Field, null).Multiplier,
                        ["precision"] = TelemetryCatalog.DisplayRules(item.Field, null).Precision
                    }
                }));
            string selectedTheme = await ThemePayloadBuilder.GetSelectedThemeAsync(_stateService, _themeService)
                .ConfigureAwait(false);
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["options"] = options,
                ["selectedTheme"] = selectedTheme,
                ["pluginLocale"] = PropertyInspectorPayloadBuilder.BuildPluginLocalePayload(
                    await _locale.GetCurrentAsync().ConfigureAwait(false))
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Warn($"[Telemetry] Property inspector update failed: {ex.Message}");
        }
    }

    public override void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }
        _updates.Dispose();
        _lifetime.Cancel();
        _lifetime.Dispose();
        Connection.OnPropertyInspectorDidAppear -= OnInspectorAppeared;
        Connection.OnSendToPlugin -= OnInspectorMessage;
        Connection.OnTitleParametersDidChange -= OnTitleParametersChanged;
        _locale.LocaleChanged -= OnLocaleChanged;
        _stateService.ThemeChanged -= OnThemeChanged;
        _telemetry.StatusChanged -= OnLocaleChanged;
        GC.SuppressFinalize(this);
    }
}

[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.robdk97.scstreamdeck.telemetrytoggle")]
public sealed class TelemetryToggleKey(SDConnection connection, InitialPayload payload)
    : TelemetryKey(connection, payload, true);

[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.robdk97.scstreamdeck.telemetrystat")]
public sealed class TelemetryStatKey(SDConnection connection, InitialPayload payload)
    : TelemetryKey(connection, payload, false);
