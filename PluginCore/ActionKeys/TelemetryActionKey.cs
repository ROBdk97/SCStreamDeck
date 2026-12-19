using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Keybinding;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck.ActionKeys;

[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.robdk97.scstreamdeck.telemetryaction")]
public sealed class TelemetryActionKey : KeypadBase
{
    private readonly TelemetryService _telemetry;
    private readonly PluginLocaleService _locale;
    private readonly StateService _state;
    private readonly ThemeService _theme;
    private readonly KeybindingService _keybindings;
    private readonly InitializationService _initialization;
    private readonly TelemetryOneShotExecutor _executor = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _token;
    private TelemetryDisplaySettings _settings;
    private int _disposed;

    public TelemetryActionKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        _token = _stop.Token;
        _settings = TelemetryDisplaySettings.From(payload.Settings);
        SCActionBaseDependencies dependencies = ActionDependencies.ForSCActionBase();
        _telemetry = dependencies.TelemetryService;
        _locale = dependencies.PluginLocaleService;
        _state = dependencies.StateService;
        _theme = dependencies.ThemeService;
        _keybindings = dependencies.KeybindingService;
        _initialization = dependencies.InitializationService;
        _initialization.KeybindingsStateChanged += OnChanged;
        _telemetry.StatusChanged += OnChanged;
        _locale.LocaleChanged += OnChanged;
        Connection.OnPropertyInspectorDidAppear += OnInspector;
        Connection.OnSendToPlugin += OnMessage;
        OnChanged();
    }

    public override void KeyPressed(KeyPayload payload) => _ = ExecuteAsync();
    public override void KeyReleased(KeyPayload payload) { }
    public override void OnTick() { }
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }

    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        Volatile.Write(ref _settings, TelemetryDisplaySettings.From(payload.Settings));
        OnChanged();
    }

    private async Task ExecuteAsync()
    {
        if (_token.IsCancellationRequested) return;
        try
        {
            string? action = Volatile.Read(ref _settings).Selection;
            if (!await _executor.ExecuteAsync(true, action, _telemetry.TriggerActionAsync, _token).ConfigureAwait(false)
                && !_token.IsCancellationRequested)
                await Connection.ShowAlert().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Log.Warn($"[Telemetry] One-shot action failed: {ex.Message}");
            if (!_token.IsCancellationRequested)
            {
                try { await Connection.ShowAlert().ConfigureAwait(false); }
                catch (Exception alertError) { Log.Warn($"[Telemetry] Alert failed: {alertError.Message}"); }
            }
        }
    }

    private void OnInspector(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> args) => OnChanged();
    private void OnMessage(object? sender, SDEventReceivedEventArgs<SendToPlugin> args) => OnChanged();
    private void OnChanged() => _ = UpdateAsync();

    private async Task UpdateAsync()
    {
        if (_token.IsCancellationRequested) return;
        try
        {
            TelemetryDisplaySettings settings = Volatile.Read(ref _settings);
            await Connection.SetTitleAsync(settings.ShowLabel && !string.IsNullOrWhiteSpace(settings.Selection)
                ? TelemetryActionCatalog.Label(settings.Selection) : "").ConfigureAwait(false);
            JArray options = new(_telemetry.GetActionOptions(settings.Selection, _keybindings.GetAllActions())
                .Select(option => new JObject
                {
                    ["value"] = option.Value,
                    ["text"] = option.Text,
                    ["group"] = option.Group,
                    ["available"] = _telemetry.IsActionAvailable(option.Value) is { } available
                    ? new JValue(available) : JValue.CreateNull()
                }));
            string selectedTheme = await ThemePayloadBuilder.GetSelectedThemeAsync(_state, _theme).ConfigureAwait(false);
            var locale = await _locale.GetCurrentAsync().ConfigureAwait(false);
            if (_token.IsCancellationRequested) return;
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["options"] = options,
                ["selectedTheme"] = selectedTheme,
                ["pluginLocale"] = PropertyInspectorPayloadBuilder.BuildPluginLocalePayload(locale)
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (!_token.IsCancellationRequested)
                Log.Warn($"[Telemetry] Action inspector update failed: {ex.Message}");
        }
    }

    public override void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _initialization.KeybindingsStateChanged -= OnChanged;
        _telemetry.StatusChanged -= OnChanged;
        _locale.LocaleChanged -= OnChanged;
        Connection.OnPropertyInspectorDidAppear -= OnInspector;
        Connection.OnSendToPlugin -= OnMessage;
        _stop.Dispose();
        GC.SuppressFinalize(this);
    }
}
