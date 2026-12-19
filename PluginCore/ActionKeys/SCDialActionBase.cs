using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Payloads;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using SCStreamDeck.ActionKeys.Settings;
using SCStreamDeck.Common;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Audio;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Keybinding;
using SCStreamDeck.Services.UI;
using System.Diagnostics.CodeAnalysis;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Base class for Star Citizen Stream Deck Plus dial actions.
/// </summary>
public abstract class SCDialActionBase : EncoderBase
{
    private const string DefaultDialTitle = "Adaptive Dial";
    private const string DialLayoutNoCaption = "Layouts/adaptiveDial.json";
    private const string DialLayoutWithCaption = "Layouts/adaptiveDial.caption.json";

    private string _customDialTitle = DefaultDialTitle;
    private string? _activeDialLayout;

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

        InitializationService.KeybindingsStateChanged += OnKeybindingsStateChanged;
        PluginLocaleService.LocaleChanged += OnPluginLocaleChanged;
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
        GC.SuppressFinalize(this);
    }

    [ExcludeFromCodeCoverage]
    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if (payload.Settings is { Count: > 0 })
        {
            Settings = payload.Settings.ToObject<DialSettings>() ?? Settings;
        }

        TryMigrateFunctionSettingsIfPossible();
        SendDialTextUpdate();
    }

    private void SendPropertyInspectorUpdate() => _ = SendPropertyInspectorUpdateAsync();

    private void SendDialTextUpdate() => _ = UpdateDialTextAsync();

    private async Task UpdateDialTextAsync()
    {
        try
        {
            bool showText = Settings.ShowTouchText;
            string targetLayout = showText ? DialLayoutWithCaption : DialLayoutNoCaption;

            if (!string.Equals(_activeDialLayout, targetLayout, StringComparison.Ordinal))
            {
                await Connection.SetFeedbackLayoutAsync(targetLayout).ConfigureAwait(false);
                _activeDialLayout = targetLayout;
            }

            string caption = showText ? BuildTouchStripText() : string.Empty;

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

            await Connection.SendToPropertyInspectorAsync(
                    PropertyInspectorPayloadBuilder.BuildFunctionsPayload(true, groups, pluginLocale, selectedTheme))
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

    private void OnPropertyInspectorDidAppear(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e) =>
        SendPropertyInspectorUpdate();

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
            }
        }
        catch (Exception ex)
        {
            Log.Err($"[{GetType().Name}] PI message handling error: {ex.Message}", ex);
        }
    }
}
