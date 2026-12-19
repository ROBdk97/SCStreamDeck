using System.Globalization;
using SCStreamDeck.Models;

namespace SCStreamDeck.Services.Core;

public sealed class PluginLocaleService(StateService stateService)
{
    private readonly StateService _stateService = stateService ?? throw new ArgumentNullException(nameof(stateService));

    public event Action? LocaleChanged;

    public static PluginLocaleResolution Resolve(PluginLocaleSettings? settings, string? detectedLocale)
    {
        PluginLocaleSettings normalizedSettings = (settings ?? PluginLocaleSettings.Default).Normalize();
        string? normalizedDetectedLocale = PluginLocaleSettings.NormalizeLocale(detectedLocale);
        string effectiveLocale = ResolveEffectiveLocale(normalizedSettings, normalizedDetectedLocale);

        return new PluginLocaleResolution(
            normalizedSettings.Mode,
            normalizedSettings.Override,
            normalizedDetectedLocale,
            effectiveLocale);
    }

    public async Task<PluginLocaleResolution> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        string? detectedLocale = DetectCurrentLocale();
        PluginState? state = await _stateService.MutateStateAsync(
            currentState =>
            {
                PluginLocaleSettings settings =
                    (currentState.PluginLocale ?? PluginLocaleSettings.Default).Normalize();
                if (detectedLocale == null ||
                    string.Equals(settings.LastDetected, detectedLocale, StringComparison.Ordinal))
                {
                    return currentState;
                }

                return currentState.WithPluginLocale(settings with { LastDetected = detectedLocale });
            },
            false,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        PluginLocaleSettings settings =
            (state?.PluginLocale ?? PluginLocaleSettings.Default).Normalize();

        return Resolve(settings, detectedLocale);
    }

    public async Task UpdateSettingsAsync(
        string? mode,
        string? overrideLocale,
        CancellationToken cancellationToken = default)
    {
        bool changed = false;
        await _stateService.MutateStateAsync(
            currentState =>
            {
                PluginLocaleSettings currentSettings =
                    (currentState.PluginLocale ?? PluginLocaleSettings.Default).Normalize();
                PluginLocaleSettings updatedSettings = new(
                    mode ?? PluginLocaleSettings.AutoMode,
                    overrideLocale,
                    currentSettings.LastDetected);
                updatedSettings = updatedSettings.Normalize();
                changed = updatedSettings != currentSettings;
                return changed ? currentState.WithPluginLocale(updatedSettings) : currentState;
            },
            true,
            saveUnchangedIfMissing: false,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!changed)
        {
            return;
        }

        LocaleChanged?.Invoke();
    }

    public static string? DetectCurrentLocale()
    {
        string? locale = TryNormalizeCulture(CultureInfo.CurrentUICulture);
        return locale ?? TryNormalizeCulture(CultureInfo.CurrentCulture);
    }

    public static string ResolveEffectiveLocale(PluginLocaleSettings? settings, string? detectedLocale)
    {
        PluginLocaleSettings normalizedSettings = (settings ?? PluginLocaleSettings.Default).Normalize();
        string? normalizedDetectedLocale = PluginLocaleSettings.NormalizeLocale(detectedLocale);

        if (string.Equals(normalizedSettings.Mode, PluginLocaleSettings.OverrideMode, StringComparison.Ordinal) &&
            normalizedSettings.Override != null)
        {
            return normalizedSettings.Override;
        }

        return normalizedDetectedLocale ?? normalizedSettings.LastDetected ?? PluginLocaleSettings.DefaultLocale;
    }

    private static string? TryNormalizeCulture(CultureInfo cultureInfo)
    {
        ArgumentNullException.ThrowIfNull(cultureInfo);

        return PluginLocaleSettings.NormalizeLocale(cultureInfo.Name) ??
               PluginLocaleSettings.NormalizeLocale(cultureInfo.TwoLetterISOLanguageName);
    }
}
