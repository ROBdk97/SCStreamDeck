using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Payloads;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck.ActionKeys;

[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.robdk97.scstreamdeck.telemetrydial")]
public sealed class TelemetryDial : EncoderBase
{
    private readonly TelemetryService _telemetry;
    private readonly PluginLocaleService _locale;
    private readonly StateService _stateService;
    private readonly ThemeService _themeService;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _token;
    private readonly TelemetryToggleExecutor _toggle = new();
    private readonly TelemetryUpdatePump<TelemetryDialDisplay> _updates;
    private TelemetryDialSettings _settings;
    private TelemetryDialDisplay? _lastDisplay;
    private int _page;
    private int _details;
    private int _turnedWhilePressed;
    private int _disposed;

    public TelemetryDial(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        _token = _stop.Token;
        _settings = TelemetryDialSettings.From(payload.Settings);
        SCActionBaseDependencies dependencies = ActionDependencies.ForSCActionBase();
        _telemetry = dependencies.TelemetryService;
        _locale = dependencies.PluginLocaleService;
        _stateService = dependencies.StateService;
        _themeService = dependencies.ThemeService;
        Connection.OnPropertyInspectorDidAppear += OnInspector;
        Connection.OnSendToPlugin += OnMessage;
        _locale.LocaleChanged += OnLocale;
        _updates = new(token => _telemetry.WatchStateAsync(ReadDisplay, token), RenderAsync);
        _telemetry.StatusChanged += OnLocale;
        _stateService.ThemeChanged += OnThemeChanged;
    }

    private TelemetryDialDisplay ReadDisplay(TelemetrySnapshot snapshot) =>
        TelemetryDialDisplay.Create(Volatile.Read(ref _settings), snapshot, Volatile.Read(ref _page), Volatile.Read(ref _details) != 0);

    public override void DialRotate(DialRotatePayload payload) => _ = InteractAsync(async () =>
    {
        if (payload.Ticks == 0) return;
        TelemetryDialSettings settings = Volatile.Read(ref _settings);
        if (payload.IsDialPressed) Interlocked.Exchange(ref _turnedWhilePressed, 1);
        if (payload.IsDialPressed && settings.AllowActions)
        {
            string selection = settings.Pages[TelemetryDialSettings.Move(Volatile.Read(ref _page), 0, settings.Pages.Length)];
            if (!(await _telemetry.CycleFieldAsync(selection, payload.Ticks > 0, _token).ConfigureAwait(false)).IsSuccess)
                await Connection.ShowAlert().ConfigureAwait(false);
            return;
        }
        int previous;
        int next;
        do
        {
            previous = Volatile.Read(ref _page);
            next = TelemetryDialSettings.Move(previous, payload.Ticks, settings.Pages.Length);
        } while (Interlocked.CompareExchange(ref _page, next, previous) != previous);
        _updates.RequestUpdate();
    });

    public override void DialDown(DialPayload payload) => Interlocked.Exchange(ref _turnedWhilePressed, 0);

    public override void DialUp(DialPayload payload) => _ = InteractAsync(async () =>
    {
        if (Interlocked.Exchange(ref _turnedWhilePressed, 0) != 0) return;
        TelemetryDialSettings settings = Volatile.Read(ref _settings);
        string selection = settings.Pages[TelemetryDialSettings.Move(Volatile.Read(ref _page), 0, settings.Pages.Length)];
        if (settings.AllowActions && TelemetryCatalog.FindToggle(selection) != null)
        {
            bool success = await _toggle.ExecuteAsync(
                token => _telemetry.WatchToggleAsync(selection, token),
                async (target, token) => (await _telemetry.SetToggleAsync(selection, target, token).ConfigureAwait(false)).IsSuccess,
                _token).ConfigureAwait(false);
            if (!success) await Connection.ShowAlert().ConfigureAwait(false);
        }
        else
            ChangeView();
    });

    public override void TouchPress(TouchpadPressPayload payload) => ChangeView();
    public override void OnTick() { }
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }
    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        TelemetryDialSettings previous = Volatile.Read(ref _settings);
        string active = previous.Pages[TelemetryDialSettings.Move(Volatile.Read(ref _page), 0, previous.Pages.Length)];
        TelemetryDialSettings next = TelemetryDialSettings.From(payload.Settings);
        Volatile.Write(ref _page, Math.Max(0, Array.IndexOf(next.Pages, active)));
        Volatile.Write(ref _settings, next);
        _updates.RequestUpdate();
    }

    private void ChangeView()
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        int previous;
        do { previous = Volatile.Read(ref _details); }
        while (Interlocked.CompareExchange(ref _details, previous == 0 ? 1 : 0, previous) != previous);
        _updates.RequestUpdate();
    }

    private async Task RenderAsync(CancellationToken token)
    {
        var palette = await _themeService.GetPaletteAsync(_stateService, token).ConfigureAwait(false);
        TelemetryDialDisplay display = TelemetryDialDisplay.Create(Volatile.Read(ref _settings), _telemetry.Snapshot,
            Volatile.Read(ref _page), Volatile.Read(ref _details) != 0, palette);
        if (display == _lastDisplay) return;
        token.ThrowIfCancellationRequested();
        await Connection.SetFeedbackAsync(display.ToFeedback()).ConfigureAwait(false);
        _lastDisplay = display;
    }

    private async Task InteractAsync(Func<Task> action)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try { await action().ConfigureAwait(false); }
        catch (OperationCanceledException) when (_token.IsCancellationRequested) { }
        catch (Exception ex) { Log.Warn($"[Telemetry Dial] Interaction failed ({ex.GetType().Name})."); }
    }

    private void OnInspector(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e) => OnLocale();
    private void OnMessage(object? sender, SDEventReceivedEventArgs<SendToPlugin> e) => OnLocale();
    private void OnLocale()
    {
        _updates.RequestUpdate();
        _ = SendOptionsAsync();
    }
    private void OnThemeChanged() => _updates.RequestUpdate();
    private async Task SendOptionsAsync()
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try
        {
            string selectedTheme = await ThemePayloadBuilder.GetSelectedThemeAsync(_stateService, _themeService)
                .ConfigureAwait(false);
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
                })),
                ["selectedTheme"] = selectedTheme,
                ["pluginLocale"] = PropertyInspectorPayloadBuilder.BuildPluginLocalePayload(
                    await _locale.GetCurrentAsync().ConfigureAwait(false))
            }).ConfigureAwait(false);
        }
        catch (Exception ex) { Log.Warn($"[Telemetry Dial] Inspector update failed ({ex.GetType().Name})."); }
    }

    public override void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Connection.OnPropertyInspectorDidAppear -= OnInspector;
        Connection.OnSendToPlugin -= OnMessage;
        _locale.LocaleChanged -= OnLocale;
        _telemetry.StatusChanged -= OnLocale;
        _stateService.ThemeChanged -= OnThemeChanged;
        _updates.Dispose();
        _stop.Cancel();
        _stop.Dispose();
        GC.SuppressFinalize(this);
    }
}
