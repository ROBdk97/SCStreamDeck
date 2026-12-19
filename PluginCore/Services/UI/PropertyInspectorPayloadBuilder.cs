using Newtonsoft.Json.Linq;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.Services.UI;

internal static class PropertyInspectorPayloadBuilder
{
    public static JObject BuildFunctionsPayload(
        bool functionsLoaded,
        JArray functions,
        PluginLocaleResolution? pluginLocale,
        string selectedTheme)
    {
        ArgumentNullException.ThrowIfNull(functions);

        return new JObject
        {
            ["functionsLoaded"] = functionsLoaded,
            ["functions"] = functions,
            ["selectedTheme"] = selectedTheme,
            ["telemetryToggles"] = new JArray(TelemetryCatalog.Toggles.Select(toggle =>
                new JObject
                {
                    ["value"] = toggle.Value,
                    ["text"] = toggle.Text,
                    ["group"] = toggle.Group
                })),
            ["pluginLocale"] = BuildPluginLocalePayload(pluginLocale ?? PluginLocaleResolution.Default)
        };
    }

    internal static JObject BuildPluginLocalePayload(PluginLocaleResolution pluginLocale) =>
        new()
        {
            ["mode"] = pluginLocale.Mode,
            ["override"] = pluginLocale.Override == null ? JValue.CreateNull() : pluginLocale.Override,
            ["detected"] = pluginLocale.Detected == null ? JValue.CreateNull() : pluginLocale.Detected,
            ["effective"] = pluginLocale.Effective,
            ["supported"] = new JArray(PluginLocaleSettings.SupportedLocales)
        };
}
