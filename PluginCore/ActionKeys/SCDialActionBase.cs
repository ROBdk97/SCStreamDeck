using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Payloads;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.ActionKeys.Settings;
using SCStreamDeck.Common;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Audio;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Keybinding;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Base class for Star Citizen Stream Deck Plus dial actions.
/// </summary>
public abstract class SCDialActionBase : EncoderBase
{
    private const string DefaultDialTitle = "Adaptive Dial";
    private const string DialLayoutNoCaption = "Layouts/adaptiveDial.json";
    private const string DialLayoutWithCaption = "Layouts/adaptiveDial.caption.json";
    private const string DialLayoutTelemetryCaption = "Layouts/adaptiveDial.telemetry.json";
    private const string DialLayoutTelemetry = "Layouts/telemetryDial.json";

    private string _customDialTitle = DefaultDialTitle;
    private string? _activeDialLayout;
    private readonly TelemetryService _telemetry;
    private readonly TelemetryUpdatePump<object?> _telemetryUpdates;
    private TelemetryDisplaySettings _telemetryDisplay;
    private TelemetryDialSettings _telemetryDialSettings;
    private readonly TelemetryToggleExecutor _telemetryToggle = new();
    private readonly CancellationTokenSource _telemetryStop = new();
    private readonly CancellationToken _telemetryToken;
    private int _telemetryPage;
    private int _telemetryDetails;
    private int _telemetryTurnedWhilePressed;

    [ExcludeFromCodeCoverage]
    protected SCDialActionBase(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        Settings = payload.Settings is { Count: > 0 }
            ? payload.Settings.ToObject<DialSettings>() ?? new DialSettings()
            : new DialSettings();

        SCActionBaseDependencies deps = ActionDependencies.ForSCActionBase();
        InitializationService = deps.InitializationService;
        KeybindingService = deps.KeybindingService;
        AudioPlayerService = deps.AudioPlayerService;
        PluginLocaleService = deps.PluginLocaleService;
        StateService = deps.StateService;
        ThemeService = deps.ThemeService;
        _telemetry = deps.TelemetryService;
        _telemetryToken = _telemetryStop.Token;
        _telemetryDisplay = TelemetryDisplaySettings.From(payload.Settings);
        _telemetryDialSettings = TelemetryDialSettings.From(payload.Settings);
        _telemetryUpdates = new(WatchTelemetryCaptionAsync, _ => UpdateDialTextAsync());

        InitializationService.KeybindingsStateChanged += OnKeybindingsStateChanged;
        PluginLocaleService.LocaleChanged += OnPluginLocaleChanged;
        _telemetry.StatusChanged += OnTelemetryStatusChanged;
        StateService.ThemeChanged += OnThemeChanged;
        Connection.OnPropertyInspectorDidAppear += OnPropertyInspectorDidAppear;
        Connection.OnTitleParametersDidChange += OnTitleParametersDidChange;
        Connection.OnSendToPlugin += OnSendToPlugin;

        TryMigrateFunctionSettingsIfPossible();

        if (CanExecuteBindings)
        {
            SendPropertyInspectorUpdate();
        }

        SendDialTextUpdate();
    }

    private InitializationService InitializationService { get; }
    private AudioPlayerService AudioPlayerService { get; }
    private PluginLocaleService PluginLocaleService { get; }
    private StateService StateService { get; }
    private ThemeService ThemeService { get; }
    protected KeybindingService KeybindingService { get; }

    protected bool CanExecuteBindings =>
        InitializationService.IsInitialized &&
        KeybindingService.IsLoaded &&
        InitializationService.KeybindingsJsonExists();

    protected DialSettings Settings { get; private set; }

    protected void PlayClickSoundIfConfigured()
    {
        if (string.IsNullOrWhiteSpace(Settings.ClickSoundPath))
        {
            return;
        }

        if (!File.Exists(Settings.ClickSoundPath))
        {
            Settings.ClickSoundPath = null;
            return;
        }

        try
        {
            AudioPlayerService.Play(Settings.ClickSoundPath);
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}] Audio playback error: {ex.Message}", ex);
        }
    }

    public override void TouchPress(TouchpadPressPayload payload)
    {
    }

    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload)
    {
    }

    public override void OnTick()
    {
    }

    public override void Dispose()
    {
        Connection.OnPropertyInspectorDidAppear -= OnPropertyInspectorDidAppear;
        Connection.OnTitleParametersDidChange -= OnTitleParametersDidChange;
        Connection.OnSendToPlugin -= OnSendToPlugin;
        InitializationService.KeybindingsStateChanged -= OnKeybindingsStateChanged;
        PluginLocaleService.LocaleChanged -= OnPluginLocaleChanged;
        _telemetry.StatusChanged -= OnTelemetryStatusChanged;
        StateService.ThemeChanged -= OnThemeChanged;
        _telemetryUpdates.Dispose();
        _telemetryStop.Cancel();
        _telemetryStop.Dispose();
        GC.SuppressFinalize(this);
    }

    [ExcludeFromCodeCoverage]
    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if (payload.Settings is { Count: > 0 })
        {
            TelemetryDialSettings previous = Volatile.Read(ref _telemetryDialSettings);
            string active = previous.Pages[TelemetryDialSettings.Move(Volatile.Read(ref _telemetryPage), 0, previous.Pages.Length)];
            TelemetryDialSettings next = TelemetryDialSettings.From(payload.Settings);
            Volatile.Write(ref _telemetryPage, Math.Max(0, Array.IndexOf(next.Pages, active)));
            Volatile.Write(ref _telemetryDialSettings, next);
            Settings = payload.Settings.ToObject<DialSettings>() ?? Settings;
            Volatile.Write(ref _telemetryDisplay, TelemetryDisplaySettings.From(payload.Settings));
        }

        TryMigrateFunctionSettingsIfPossible();
        SendDialTextUpdate();
    }

    private void SendPropertyInspectorUpdate() => _ = SendPropertyInspectorUpdateAsync();

    private void SendDialTextUpdate() => _telemetryUpdates.RequestUpdate();

    private void OnThemeChanged() => SendDialTextUpdate();

    private IAsyncEnumerable<object?> WatchTelemetryCaptionAsync(CancellationToken token) =>
        _telemetry.WatchStateAsync(snapshot =>
            Settings.TelemetryDialMode
                ? (object)TelemetryDialDisplay.Create(Volatile.Read(ref _telemetryDialSettings), snapshot,
                    Volatile.Read(ref _telemetryPage), Volatile.Read(ref _telemetryDetails) != 0)
                : Settings.TelemetryDisplayEnabled
                    ? Volatile.Read(ref _telemetryDialSettings).Design == DialInstrumentDesign.Classic
                        ? BuildTelemetryCaption(Volatile.Read(ref _telemetryDisplay), snapshot)
                        : CreateCaptionInstrument(Volatile.Read(ref _telemetryDialSettings), snapshot)
                    : null,
            token);

    internal static TelemetryDialDisplay CreateCaptionInstrument(TelemetryDialSettings settings, TelemetrySnapshot snapshot,
        InstrumentPalette? palette = null)
    {
        TelemetryDialDisplay display = TelemetryDialDisplay.Create(
            settings with { Pages = [settings.Display.Selection ?? ""] }, snapshot, 0, false, palette);
        return display with { Label = settings.Display.ShowLabel ? display.Label : "", Caption = "" };
    }

    internal static string BuildTelemetryCaption(TelemetryDisplaySettings settings, TelemetrySnapshot snapshot)
    {
        TelemetryOption? option = TelemetryCatalog.GetStats(snapshot.Catalog)
            .FirstOrDefault(item => item.Value == settings.Selection);
        string value = TelemetryCatalog.GetStat(settings.Selection, snapshot, settings.FieldDisplay,
            TelemetryDisplaySurface.Compact);
        string label = settings.ShowLabel && option != null ? TelemetryCatalog.GetDisplayLabel(option, false) : "";
        return label.Length == 0 ? value : $"{label}: {value}";
    }

    private void OnTelemetryStatusChanged()
    {
        SendDialTextUpdate();
        _ = SendTelemetryOptionsAsync();
    }

    private async Task SendTelemetryOptionsAsync()
    {
        try
        {
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["options"] = new JArray(_telemetry.StatOptions.Select(option => new JObject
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
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Warn($"[Telemetry] Dial inspector update failed: {ex.Message}");
        }
    }

    private async Task UpdateDialTextAsync()
    {
        try
        {
            TelemetryDialSettings dialSettings = Volatile.Read(ref _telemetryDialSettings);
            if (Settings.TelemetryDialMode ||
                Settings.TelemetryDisplayEnabled && dialSettings.Design != DialInstrumentDesign.Classic)
            {
                if (!string.Equals(_activeDialLayout, DialLayoutTelemetry, StringComparison.Ordinal))
                {
                    await Connection.SetFeedbackLayoutAsync(DialLayoutTelemetry).ConfigureAwait(false);
                    _activeDialLayout = DialLayoutTelemetry;
                }
                var palette = await ThemeService.GetPaletteAsync(StateService, _telemetryToken).ConfigureAwait(false);
                TelemetryDialDisplay display = Settings.TelemetryDialMode
                    ? TelemetryDialDisplay.Create(dialSettings, _telemetry.Snapshot, Volatile.Read(ref _telemetryPage),
                        Volatile.Read(ref _telemetryDetails) != 0, palette)
                    : CreateCaptionInstrument(dialSettings, _telemetry.Snapshot, palette);
                await Connection.SetFeedbackAsync(display.ToFeedback()).ConfigureAwait(false);
                return;
            }
            bool showText = Settings.ShowTouchText || Settings.TelemetryDisplayEnabled;
            string targetLayout = ResolveCaptionLayout(Settings.TelemetryDisplayEnabled, showText);

            if (!string.Equals(_activeDialLayout, targetLayout, StringComparison.Ordinal))
            {
                await Connection.SetFeedbackLayoutAsync(targetLayout).ConfigureAwait(false);
                _activeDialLayout = targetLayout;
            }

            string caption = Settings.TelemetryDisplayEnabled
                ? BuildTelemetryCaption(Volatile.Read(ref _telemetryDisplay), _telemetry.Snapshot)
                : showText ? BuildTouchStripText() : string.Empty;

            await Connection.SetFeedbackAsync(new JObject
            {
                ["caption"] = caption
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}] Failed to update dial text: {ex.Message}", ex);
        }
    }

    internal static string ResolveCaptionLayout(bool telemetryDisplay, bool showText) =>
        telemetryDisplay ? DialLayoutTelemetryCaption : showText ? DialLayoutWithCaption : DialLayoutNoCaption;

    protected async Task TelemetryDialRotateAsync(int ticks, bool pressed)
    {
        if (ticks == 0) return;
        TelemetryDialSettings settings = Volatile.Read(ref _telemetryDialSettings);
        if (pressed) Interlocked.Exchange(ref _telemetryTurnedWhilePressed, 1);
        if (pressed && settings.AllowActions)
        {
            string selection = settings.Pages[TelemetryDialSettings.Move(Volatile.Read(ref _telemetryPage), 0, settings.Pages.Length)];
            if (!(await _telemetry.CycleFieldAsync(selection, ticks > 0, _telemetryToken).ConfigureAwait(false)).IsSuccess)
                await Connection.ShowAlert().ConfigureAwait(false);
            return;
        }
        int previous;
        int next;
        do
        {
            previous = Volatile.Read(ref _telemetryPage);
            next = TelemetryDialSettings.Move(previous, ticks, settings.Pages.Length);
        } while (Interlocked.CompareExchange(ref _telemetryPage, next, previous) != previous);
        SendDialTextUpdate();
    }

    protected void TelemetryDialDown() => Interlocked.Exchange(ref _telemetryTurnedWhilePressed, 0);

    protected async Task TelemetryDialUpAsync()
    {
        if (Interlocked.Exchange(ref _telemetryTurnedWhilePressed, 0) != 0) return;
        TelemetryDialSettings settings = Volatile.Read(ref _telemetryDialSettings);
        string selection = settings.Pages[TelemetryDialSettings.Move(Volatile.Read(ref _telemetryPage), 0, settings.Pages.Length)];
        if (settings.AllowActions && TelemetryCatalog.FindToggle(selection) != null)
        {
            bool success = await _telemetryToggle.ExecuteAsync(
                token => _telemetry.WatchToggleAsync(selection, token),
                async (target, token) => (await _telemetry.SetToggleAsync(selection, target, token).ConfigureAwait(false)).IsSuccess,
                _telemetryToken).ConfigureAwait(false);
            if (!success && !_telemetryToken.IsCancellationRequested)
                await Connection.ShowAlert().ConfigureAwait(false);
        }
        else
            TelemetryDialChangeView();
    }

    protected void TelemetryDialChangeView()
    {
        int previous;
        do { previous = Volatile.Read(ref _telemetryDetails); }
        while (Interlocked.CompareExchange(ref _telemetryDetails, previous == 0 ? 1 : 0, previous) != previous);
        SendDialTextUpdate();
    }

    private string BuildTouchStripText()
    {
        return string.IsNullOrWhiteSpace(_customDialTitle) ? DefaultDialTitle : _customDialTitle;
    }

    private async Task SendPropertyInspectorUpdateAsync()
    {
        PluginLocaleResolution pluginLocale = await GetPluginLocaleResolutionAsync().ConfigureAwait(false);
        string selectedTheme = "default.css";

        try
        {
            selectedTheme = await ThemePayloadBuilder.GetSelectedThemeAsync(StateService, ThemeService)
                .ConfigureAwait(false);
            if (!InitializationService.KeybindingsJsonExists() || !KeybindingService.IsLoaded)
            {
                await Connection.SendToPropertyInspectorAsync(
                        PropertyInspectorPayloadBuilder.BuildFunctionsPayload(false, [], pluginLocale, selectedTheme))
                    .ConfigureAwait(false);

                return;
            }

            IReadOnlyList<KeybindingAction> allActions = KeybindingService.GetAllActions();
            IntPtr hkl = KeyboardLayoutDetector.DetectCurrent().Hkl;
            JArray groups = FunctionsPayloadBuilder.BuildGroupedFunctionsPayload(allActions, hkl);
            JObject inspectorPayload = PropertyInspectorPayloadBuilder.BuildFunctionsPayload(true, groups, pluginLocale, selectedTheme);
            inspectorPayload["axisFunctions"] = FunctionsPayloadBuilder.BuildAxisFunctionsPayload(allActions, hkl);

            await Connection.SendToPropertyInspectorAsync(
                    inspectorPayload)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}]: {ex.Message}", ex);
            await Connection.SendToPropertyInspectorAsync(
                    PropertyInspectorPayloadBuilder.BuildFunctionsPayload(
                        false,
                        [],
                        PluginLocaleResolution.Default,
                        selectedTheme))
                .ConfigureAwait(false);
        }
    }

    private async Task<PluginLocaleResolution> GetPluginLocaleResolutionAsync()
    {
        try
        {
            return await PluginLocaleService.GetCurrentAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}] Failed to resolve plugin locale: {ex.Message}", ex);
            return PluginLocaleResolution.Default;
        }
    }

    private void OnPropertyInspectorDidAppear(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e)
    {
        SendPropertyInspectorUpdate();
        _ = SendTelemetryOptionsAsync();
    }

    private void OnTitleParametersDidChange(object? sender, SDEventReceivedEventArgs<TitleParametersDidChange> e)
    {
        try
        {
            string? incomingTitle = e.Event?.Payload?.Title;
            _customDialTitle = string.IsNullOrWhiteSpace(incomingTitle)
                ? DefaultDialTitle
                : incomingTitle.Trim();

            SendDialTextUpdate();
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}] Failed to process title update: {ex.Message}", ex);
        }
    }

    private void OnKeybindingsStateChanged()
    {
        TryMigrateFunctionSettingsIfPossible();
        SendPropertyInspectorUpdate();
        SendDialTextUpdate();
    }

    private void OnPluginLocaleChanged() => SendPropertyInspectorUpdate();

    private void TryMigrateFunctionSettingsIfPossible()
    {
        if (!CanExecuteBindings)
        {
            return;
        }

        bool changed = false;
        changed |= TryNormalizeFunctionSetting(Settings.RotateLeftFunction, value => Settings.RotateLeftFunction = value);
        changed |= TryNormalizeFunctionSetting(Settings.RotateRightFunction, value => Settings.RotateRightFunction = value);
        changed |= TryNormalizeFunctionSetting(Settings.PressFunction, value => Settings.PressFunction = value);
        changed |= TryNormalizeFunctionSetting(Settings.TouchLeftFunction, value => Settings.TouchLeftFunction = value);
        changed |= TryNormalizeFunctionSetting(Settings.TouchMiddleFunction, value => Settings.TouchMiddleFunction = value);
        changed |= TryNormalizeFunctionSetting(Settings.TouchRightFunction, value => Settings.TouchRightFunction = value);

        if (!changed)
        {
            return;
        }

        try
        {
            _ = Connection.SetSettingsAsync(JObject.FromObject(Settings));
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}] Failed to persist migrated dial function ids: {ex.Message}", ex);
        }
    }

    private bool TryNormalizeFunctionSetting(string? currentValue, Action<string?> setValue)
    {
        if (string.IsNullOrWhiteSpace(currentValue))
        {
            return false;
        }

        if (!KeybindingService.TryNormalizeActionId(currentValue, out string normalizedId) ||
            string.IsNullOrWhiteSpace(normalizedId) ||
            string.Equals(currentValue, normalizedId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        setValue(normalizedId);
        return true;
    }

    [ExcludeFromCodeCoverage]
    private void OnSendToPlugin(object? sender, SDEventReceivedEventArgs<SendToPlugin> e)
    {
        try
        {
            if (e.Event?.Payload == null)
            {
                return;
            }

            string? piEvent = null;
            if (e.Event.Payload.TryGetValue("event", out JToken? eventToken))
            {
                piEvent = eventToken.ToString();
            }
            else if (e.Event.Payload.TryGetValue("property_inspector", out JToken? legacyToken))
            {
                piEvent = legacyToken.ToString();
            }

            if (piEvent == "propertyInspectorConnected")
            {
                SendPropertyInspectorUpdate();
                _ = SendTelemetryOptionsAsync();
            }
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}] PI message handling error: {ex.Message}", ex);
        }
    }
}
