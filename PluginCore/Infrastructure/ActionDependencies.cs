using SCStreamDeck.Services.Audio;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Keybinding;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;
using WindowsInput;

namespace SCStreamDeck.Infrastructure;

/// <summary>
///     Central place for resolving StreamDeck action dependencies.
///     StreamDeck-Tools actions are reflection-constructed, so constructor injection is not available.
///     Keep ServiceLocator usage contained here.
/// </summary>
internal static class ActionDependencies
{
    public static AxisOutputService ForAxisDial() => new(ServiceLocator.GetService<IInputSimulator>());

    public static SCActionBaseDependencies ForSCActionBase() => new(
        ServiceLocator.GetService<InitializationService>(),
        ServiceLocator.GetService<KeybindingService>(),
        ServiceLocator.GetService<AudioPlayerService>(),
        ServiceLocator.GetService<PluginLocaleService>(),
        ServiceLocator.GetService<TelemetryService>(),
        ServiceLocator.GetService<StateService>(),
        ServiceLocator.GetService<ThemeService>());

    public static ControlPanelKeyDependencies ForControlPanelKey() => new(
        ServiceLocator.GetService<InitializationService>(),
        ServiceLocator.GetService<StateService>(),
        ServiceLocator.GetService<ThemeService>(),
        ServiceLocator.GetService<PluginLocaleService>(),
        ServiceLocator.GetService<IKeybindingsJsonCache>(),
        ServiceLocator.GetService<KeybindingService>(),
        ServiceLocator.GetService<TelemetryService>());
}

internal sealed record SCActionBaseDependencies(
    InitializationService InitializationService,
    KeybindingService KeybindingService,
    AudioPlayerService AudioPlayerService,
    PluginLocaleService PluginLocaleService,
    TelemetryService TelemetryService,
    StateService StateService,
    ThemeService ThemeService);

internal sealed class ControlPanelKeyDependencies
{
    public ControlPanelKeyDependencies(
        InitializationService initializationService,
        StateService stateService,
        ThemeService themeService,
        PluginLocaleService pluginLocaleService,
        IKeybindingsJsonCache keybindingsJsonCache,
        KeybindingService keybindingService,
        TelemetryService telemetryService)
    {
        ArgumentNullException.ThrowIfNull(initializationService);
        ArgumentNullException.ThrowIfNull(stateService);
        ArgumentNullException.ThrowIfNull(themeService);
        ArgumentNullException.ThrowIfNull(pluginLocaleService);
        ArgumentNullException.ThrowIfNull(keybindingsJsonCache);
        ArgumentNullException.ThrowIfNull(keybindingService);
        ArgumentNullException.ThrowIfNull(telemetryService);

        InitializationService = initializationService;
        StateService = stateService;
        ThemeService = themeService;
        PluginLocaleService = pluginLocaleService;
        KeybindingsJsonCache = keybindingsJsonCache;
        KeybindingService = keybindingService;
        TelemetryService = telemetryService;
    }

    public InitializationService InitializationService { get; }
    public StateService StateService { get; }
    public ThemeService ThemeService { get; }
    public PluginLocaleService PluginLocaleService { get; }
    public IKeybindingsJsonCache KeybindingsJsonCache { get; }
    public KeybindingService KeybindingService { get; }
    public TelemetryService TelemetryService { get; }
}
