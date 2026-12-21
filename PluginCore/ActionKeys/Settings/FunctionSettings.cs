using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SCStreamDeck.ActionKeys.Settings;

/// <summary>
///     Shared settings schema for buttons that execute a single Star Citizen function.
/// </summary>
public sealed class FunctionSettings
{
    /// <summary>
    ///     Star Citizen action name, as used in defaultProfile.xml (e.g. "v_vehicle_enter").
    /// </summary>
    [JsonProperty(PropertyName = "function")]
    public string? Function { get; set; }

    [JsonProperty(PropertyName = "clickSoundPath")]
    public string? ClickSoundPath { get; set; }

    [JsonProperty(PropertyName = "resetHoldSeconds")]
    public double? ResetHoldSeconds { get; set; }

    [JsonProperty(PropertyName = "telemetrySelection")]
    public string? TelemetrySelection { get; set; }

    [JsonProperty(PropertyName = "directTelemetryToggle")]
    public bool DirectTelemetryToggle { get; set; }

    [JsonProperty(PropertyName = "directTelemetryAction")]
    public string? DirectTelemetryAction { get; set; }

    [JsonProperty(PropertyName = "directTelemetryShowLabel")]
    public bool? DirectTelemetryShowLabel { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? AdditionalSettings { get; set; }
}
