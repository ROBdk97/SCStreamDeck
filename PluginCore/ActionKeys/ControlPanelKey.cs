using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Keybinding;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Control Panel action.
///     Intended as a "settings" UI entrypoint (no-op on press).
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.robdk97.scstreamdeck.controlpanel")]
public sealed class ControlPanelKey : KeypadBase
{
    private const string PiEventConnected = "propertyInspectorConnected";
    private const string PiEventSetTheme = "setTheme";
    private const string PiEventSetChannel = "setChannel";
    private const string PiEventForceRedetection = "forceRedetection";
    private const string PiEventFactoryReset = "factoryReset";
    private const string PiEventSetDataP4KOverride = "setDataP4KOverride";
    private const string PiEventSetPluginLocale = "setPluginLocale";
    private const string PiEventTelemetryStatus = "getTelemetryStatus";
    private const string PiEventTelemetryPassphrase = "setTelemetryPassphrase";
    private const string PiEventScanProfileActions = "scanProfileActions";
    private const string PiEventUpdateProfileActions = "updateProfileActions";
    private const string LegacyPiEventScanTelemetryStats = "scanTelemetryStatProfiles";
    private const string LegacyPiEventMigrateTelemetryStats = "migrateTelemetryStatProfiles";
    private readonly SemaphoreSlim _telemetryUpdateGate = new(1, 1);
    private readonly SemaphoreSlim _exportGate = new(1, 1);
    private SCChannel? _legacyScannedChannel;
    private bool _profileActionsScanned;

    [ExcludeFromCodeCoverage]
    public ControlPanelKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        ControlPanelKeyDependencies deps = ActionDependencies.ForControlPanelKey();
        InitializationService = deps.InitializationService;
        StateService = deps.StateService;
        ThemeService = deps.ThemeService;
        PluginLocaleService = deps.PluginLocaleService;
        KeybindingsJsonCache = deps.KeybindingsJsonCache;
        KeybindingService = deps.KeybindingService;
        TelemetryService = deps.TelemetryService;
        TelemetryService.StatusChanged += OnTelemetryStatusChanged;
        StateService.TelemetryPreferenceChanged += OnTelemetryStatusChanged;
        InitializationService.KeybindingsStateChanged += SendPropertyInspectorUpdate;

        Connection.OnPropertyInspectorDidAppear += OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin += OnSendToPlugin;

        SendPropertyInspectorUpdate();
    }

    private InitializationService InitializationService { get; }
    private StateService StateService { get; }
    private ThemeService ThemeService { get; }
    private PluginLocaleService PluginLocaleService { get; }
    private IKeybindingsJsonCache KeybindingsJsonCache { get; }
    private KeybindingService KeybindingService { get; }
    private TelemetryService TelemetryService { get; }

    public override void KeyPressed(KeyPayload payload)
    {
    }

    public override void KeyReleased(KeyPayload payload)
    {
    }

    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload)
    {
    }

    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
    }

    public override void OnTick()
    {
    }

    public override void Dispose()
    {
        TelemetryService.StatusChanged -= OnTelemetryStatusChanged;
        StateService.TelemetryPreferenceChanged -= OnTelemetryStatusChanged;
        InitializationService.KeybindingsStateChanged -= SendPropertyInspectorUpdate;
        Connection.OnPropertyInspectorDidAppear -= OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin -= OnSendToPlugin;
    }

    private void OnPropertyInspectorDidAppear(object? sender,
        SDEventReceivedEventArgs<PropertyInspectorDidAppear> e) =>
        SendPropertyInspectorUpdate();

    [ExcludeFromCodeCoverage]
    private void OnSendToPlugin(object? sender, SDEventReceivedEventArgs<SendToPlugin> e)
    {
        ArgumentNullException.ThrowIfNull(e);

        try
        {
            if (e.Event?.Payload == null)
            {
                return;
            }

            string? piEvent = GetPiEventName(e.Event.Payload);

            if (string.IsNullOrWhiteSpace(piEvent))
            {
                return;
            }

            switch (piEvent)
            {
                case PiEventConnected:
                    SendPropertyInspectorUpdate();
                    return;
                case PiEventSetTheme:
                    HandleSetTheme(e.Event.Payload);
                    return;
                case PiEventSetChannel:
                    HandleSetChannel(e.Event.Payload);
                    return;
                case PiEventFactoryReset:
                    HandleFactoryReset();
                    return;
                case PiEventForceRedetection:
                    HandleForceRedetection();
                    return;
                case PiEventSetDataP4KOverride:
                    HandleSetDataP4KOverride(e.Event.Payload);
                    return;
                case PiEventSetPluginLocale:
                    HandleSetPluginLocale(e.Event.Payload);
                    return;
                case PiEventTelemetryStatus:
                    _ = SendTelemetryUpdateAsync();
                    return;
                case "setPreferTelemetry":
                    if (e.Event.Payload["enabled"]?.Type == JTokenType.Boolean)
                        RunBackground(async () =>
                        {
                            try
                            {
                                await StateService.UpdatePreferTelemetryAsync(e.Event.Payload.Value<bool>("enabled"))
                                    .ConfigureAwait(false);
                            }
                            finally
                            {
                                await SendTelemetryUpdateAsync().ConfigureAwait(false);
                            }
                        });
                    return;
                case "retryTelemetry":
                    if (Enum.TryParse(e.Event.Payload.Value<string>("channel"), true, out SCChannel retryChannel) &&
                        Enum.IsDefined(retryChannel))
                        RunBackground(async () => await TelemetryService.RefreshPassphraseAsync(retryChannel).ConfigureAwait(false));
                    return;
                case PiEventTelemetryPassphrase:
                    HandleTelemetryPassphrase(e.Event.Payload);
                    return;
                case "scanLegacyProfiles":
                    _ = ScanLegacyProfilesAsync();
                    return;
                case PiEventScanProfileActions:
                case LegacyPiEventScanTelemetryStats:
                    _ = ScanLegacyProfilesAsync(updateProfileActions: true, requestEvent: piEvent);
                    return;
                case "migrateLegacyProfiles":
                    _ = StartLegacyMigrationAsync(e.Event.Payload.Value<string>("locale") ?? "en");
                    return;
                case PiEventUpdateProfileActions:
                case LegacyPiEventMigrateTelemetryStats:
                    _ = StartLegacyMigrationAsync(
                        e.Event.Payload.Value<string>("locale") ?? "en",
                        updateProfileActions: true, requestEvent: piEvent);
                    return;
                case "openPluginFolder":
                    _ = OpenPluginFolderAsync();
                    return;
                case "exportAgentReference":
                    _ = ExportAgentReferenceAsync();
                    return;
                default:
                    return;
            }
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}]: {ex.Message}", ex);
        }
    }

    private static string? GetPiEventName(JObject payload) =>
        payload.Value<string>("event") ?? payload.Value<string>("property_inspector");

    private async Task ScanLegacyProfilesAsync(bool updateProfileActions = false, string? requestEvent = null)
    {
        if (updateProfileActions) _profileActionsScanned = false;
        else _legacyScannedChannel = null;
        try
        {
            SCChannel channel = updateProfileActions ? SCChannel.Live : await GetMigrationChannelAsync().ConfigureAwait(false);
            IReadOnlyDictionary<string, string> catalog = updateProfileActions
                ? new Dictionary<string, string>()
                : await LegacyActionCatalog.LoadVerifiedAsync(
                    Path.Combine(AppContext.BaseDirectory, "cache"), channel).ConfigureAwait(false);
            LegacyProfileMigrator.ScanResult scan = await Task.Run(() =>
                LegacyProfileMigrator.Scan(
                    LegacyProfileMigrator.ProfilesPath, catalog, updateControls: updateProfileActions)).ConfigureAwait(false);
            if (updateProfileActions) _profileActionsScanned = true;
            else _legacyScannedChannel = channel;
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["migrationStatus"] = new JObject
                {
                    ["phase"] = "scanned",
                    ["kind"] = GetMigrationStatusKind(updateProfileActions, requestEvent),
                    ["count"] = scan.Profiles,
                    ["converted"] = scan.Converted,
                    ["skipped"] = scan.Skipped
                }
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Profile scan failed: {ex.Message}", ex);
            await SendUtilityErrorAsync("scanFailed", updateProfileActions, requestEvent).ConfigureAwait(false);
        }
    }

    private async Task StartLegacyMigrationAsync(
        string locale, bool updateProfileActions = false, string? requestEvent = null)
    {
        try
        {
            string executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("The plugin executable could not be located.");
            SCChannel channel = updateProfileActions ? SCChannel.Live : await GetMigrationChannelAsync().ConfigureAwait(false);
            if (updateProfileActions ? !_profileActionsScanned : _legacyScannedChannel != channel)
            {
                throw new InvalidOperationException("The selected game channel changed; scan the profiles again.");
            }
            await Task.Run(() => LegacyMigrationHelper.Start(
                locale, executable, channel, updateControls: updateProfileActions)).ConfigureAwait(false);
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["migrationStatus"] = new JObject
                {
                    ["phase"] = "started",
                    ["kind"] = GetMigrationStatusKind(updateProfileActions, requestEvent)
                }
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Could not start profile conversion: {ex.Message}", ex);
            await SendUtilityErrorAsync("startFailed", updateProfileActions, requestEvent).ConfigureAwait(false);
        }
    }

    private async Task<SCChannel> GetMigrationChannelAsync()
    {
        SCChannel preferred = (await StateService.LoadStateAsync().ConfigureAwait(false))?.SelectedChannel ?? SCChannel.Live;
        return SelectMigrationChannel(InitializationService.IsInitialized, InitializationService.CurrentChannel, preferred);
    }

    internal static SCChannel SelectMigrationChannel(bool initialized, SCChannel current, SCChannel preferred) =>
        initialized ? current : preferred;

    internal static string GetMigrationStatusKind(bool updateProfileActions, string? requestEvent) =>
        !updateProfileActions ? "legacy"
        : requestEvent is LegacyPiEventScanTelemetryStats or LegacyPiEventMigrateTelemetryStats
            ? "telemetryStats"
            : "profileActions";

    private async Task OpenPluginFolderAsync()
    {
        try
        {
            Process.Start(new ProcessStartInfo(AppContext.BaseDirectory) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Could not open plugin folder: {ex.Message}", ex);
            await SendUtilityErrorAsync("folderFailed").ConfigureAwait(false);
        }
    }

    private async Task ExportAgentReferenceAsync()
    {
        await _exportGate.WaitAsync().ConfigureAwait(false);
        try
        {
            PluginLocaleResolution locale = await PluginLocaleService.GetCurrentAsync().ConfigureAwait(false);
            string dialogTitle = SaveReferenceDialog.LoadDialogTitle(locale.Effective);
            string? requestedPath = await SaveReferenceDialog.ChooseAsync(dialogTitle).ConfigureAwait(false);
            if (requestedPath == null)
            {
                await Connection.SendToPropertyInspectorAsync(new JObject
                {
                    ["agentReferenceExport"] = new JObject { ["cancelled"] = true }
                }).ConfigureAwait(false);
                return;
            }
            IReadOnlyList<KeybindingAction> actions = KeybindingService.GetAllActions();
            TelemetryOption[] options = TelemetryService.GetActionOptions(null, actions);
            string content = ReferenceExporter.Build(
                TelemetryService.Channel, KeybindingService.IsLoaded, actions, TelemetryService.StatOptions,
                options.Select(option => (option, TelemetryService.IsActionAvailable(option.Value))), DateTimeOffset.UtcNow);
            string path = await ReferenceExporter.SaveAsync(content, requestedPath).ConfigureAwait(false);
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["agentReferenceExport"] = new JObject { ["success"] = true, ["path"] = path }
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Reference export failed: {ex.Message}", ex);
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["agentReferenceExport"] = new JObject { ["success"] = false }
            }).ConfigureAwait(false);
        }
        finally
        {
            _exportGate.Release();
        }
    }

    private async Task SendUtilityErrorAsync(
        string phase, bool updateProfileActions = false, string? requestEvent = null)
    {
        try
        {
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["migrationStatus"] = new JObject
                {
                    ["phase"] = phase,
                    ["kind"] = GetMigrationStatusKind(updateProfileActions, requestEvent)
                }
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Could not send utility status: {ex.Message}", ex);
        }
    }

    private void HandleSetTheme(JObject payload)
    {
        string? themeFile = payload.Value<string>("themeFile");
        if (!ThemeService.IsValidThemeFile(themeFile))
        {
            return;
        }

        RunBackground(async () => await StateService.UpdateSelectedThemeAsync(themeFile).ConfigureAwait(false));
    }

    private void HandleSetChannel(JObject payload)
    {
        string? channelStr = payload.Value<string>("channel");
        if (!Enum.TryParse(channelStr, true, out SCChannel channel))
        {
            SendPropertyInspectorUpdate();
            return;
        }

        RunBackground(async () =>
        {
            await StateService.UpdateSelectedChannelAsync(channel).ConfigureAwait(false);

            bool switched = await InitializationService.SwitchChannelAsync(channel).ConfigureAwait(false);
            if (!switched)
            {
                _ = await InitializationService.ForceRedetectionAsync().ConfigureAwait(false);
            }
        });
    }

    private void HandleFactoryReset() =>
        RunBackground(async () => await InitializationService.FactoryResetAsync().ConfigureAwait(false));

    private void HandleForceRedetection() =>
        RunBackground(async () => _ = await InitializationService.ForceRedetectionAsync().ConfigureAwait(false));

    private void HandleSetDataP4KOverride(JObject payload)
    {
        string? channelStr = payload.Value<string>("channel");
        string? dataP4KPath = payload.Value<string>("dataP4KPath");
        if (!Enum.TryParse(channelStr, true, out SCChannel channel))
        {
            SendPropertyInspectorUpdate();
            return;
        }

        RunBackground(async () =>
        {
            await InitializationService.ApplyCustomDataP4KOverrideAsync(channel, dataP4KPath)
                .ConfigureAwait(false);
        });
    }

    private void HandleSetPluginLocale(JObject payload)
    {
        string? mode = payload.Value<string>("mode");
        string? overrideLocale = payload.Value<string>("override");

        RunBackground(async () =>
        {
            await PluginLocaleService.UpdateSettingsAsync(mode, overrideLocale).ConfigureAwait(false);
        });
    }

    private void HandleTelemetryPassphrase(JObject payload)
    {
        if (!Enum.TryParse(payload.Value<string>("channel"), true, out SCChannel channel) || !Enum.IsDefined(channel))
        {
            _ = SendTelemetryUpdateAsync(new JObject { ["success"] = false });
            return;
        }
        string? passphrase;
        try
        {
            passphrase = ROBdk97.ScLocalTelemetry.Client.TelemetryPassphrase.Parse(payload.Value<string>("passphrase"))?.Value;
        }
        catch (ArgumentException)
        {
            _ = SendTelemetryUpdateAsync(new JObject
            {
                ["success"] = false,
                ["channel"] = channel.ToString(),
                ["error"] = "InvalidPassphrase"
            });
            return;
        }

        _ = Task.Run(async () =>
        {
            JObject result;
            try
            {
                await TelemetryService.SetPassphraseAsync(channel, passphrase).ConfigureAwait(false);
                result = new JObject
                {
                    ["success"] = true,
                    ["channel"] = channel.ToString(),
                    ["passphraseConfigured"] = passphrase != null
                };
            }
            catch (Exception ex)
            {
                Log.Err($"[{nameof(ControlPanelKey)}] Telemetry passphrase update failed: {ex.Message}", ex);
                result = new JObject { ["success"] = false, ["channel"] = channel.ToString() };
            }

            await SendTelemetryUpdateAsync(result).ConfigureAwait(false);
        });
    }

    private void OnTelemetryStatusChanged() => _ = SendTelemetryUpdateAsync();

    private async Task SendTelemetryUpdateAsync(JObject? operation = null)
    {
        await _telemetryUpdateGate.WaitAsync().ConfigureAwait(false);
        try
        {
            SCChannel channel = TelemetryService.Channel;
            bool? actionsAvailable = TelemetryService.ActionsAvailable;
            TelemetryConnectionState connection = TelemetryService.ConnectionState;
            if (channel != TelemetryService.Channel)
            {
                channel = TelemetryService.Channel;
                actionsAvailable = null;
            }
            if (connection != TelemetryConnectionState.Connected)
            {
                actionsAvailable = null;
            }
            JObject payload = new()
            {
                ["telemetryStatus"] = new JObject
                {
                    ["channel"] = channel.ToString(),
                    ["connection"] = connection.ToString(),
                    ["actionsAvailable"] = actionsAvailable == null ? JValue.CreateNull() : new JValue(actionsAvailable.Value),
                    ["lastActionStatus"] = TelemetryService.LastActionStatus?.ToString(),
                    ["passphraseConfigured"] = TelemetryService.PassphraseConfigured,
                    ["passphraseSource"] = TelemetryService.PassphraseSource.ToString(),
                    ["preferTelemetry"] = await StateService.GetPreferTelemetryAsync().ConfigureAwait(false)
                }
            };
            if (operation != null)
            {
                payload["telemetryOperation"] = operation;
            }

            await Connection.SendToPropertyInspectorAsync(payload).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Telemetry status update failed: {ex.Message}", ex);
        }
        finally
        {
            _telemetryUpdateGate.Release();
        }
    }

    private void RunBackground(Func<Task> work) =>
        _ = Task.Run(async () =>
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Err($"[{nameof(ControlPanelKey)}] Background operation failed: {ex.Message}", ex);
            }
            finally
            {
                await SendPropertyInspectorUpdateAsync().ConfigureAwait(false);
            }
        });

    private void SendPropertyInspectorUpdate() => _ = SendPropertyInspectorUpdateAsync();

    private async Task SendPropertyInspectorUpdateAsync()
    {
        try
        {
            JObject controlPanel = await BuildControlPanelPayloadAsync().ConfigureAwait(false);

            JArray themePayload = [];
            string selectedTheme = string.Empty;

            try
            {
                IReadOnlyList<ThemeInfo> themes = ThemeService.GetAvailableThemes();
                string? selectedThemeFile = await StateService.GetSelectedThemeAsync().ConfigureAwait(false);
                (themePayload, selectedTheme) = ThemePayloadBuilder.Build(
                    themes,
                    selectedThemeFile,
                    ThemeService.IsValidThemeFile);
            }
            catch (Exception ex)
            {
                Log.Err($"[{nameof(ControlPanelKey)}]: {ex.Message}", ex);
            }

            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["themesLoaded"] = true,
                ["themes"] = themePayload,
                ["selectedTheme"] = selectedTheme,
                ["controlPanelLoaded"] = true,
                ["controlPanel"] = controlPanel
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Property inspector update failed: {ex.Message}", ex);
        }
    }

    private async Task<JObject> BuildControlPanelPayloadAsync()
    {
        try
        {
            PluginState? state = await StateService.LoadStateAsync().ConfigureAwait(false);
            PluginLocaleResolution pluginLocale = await PluginLocaleService.GetCurrentAsync().ConfigureAwait(false);

            bool initialized = InitializationService.IsInitialized;
            JObject result = ControlPanelPayloadBuilder.Build(
                state,
                pluginLocale,
                initialized,
                InitializationService.CurrentChannel,
                ch => KeybindingsJsonCache.Exists(ch),
                i => i.Validate());
            result["bindingStatus"] = ControlPanelPayloadBuilder.BuildBindingStatus(
                initialized ? KeybindingService.GetBindingStatus() : null);
            return result;
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ControlPanelKey)}] Failed to build control panel payload: {ex.Message}", ex);
            return ControlPanelPayloadBuilder.BuildFailurePayload();
        }
    }
}
