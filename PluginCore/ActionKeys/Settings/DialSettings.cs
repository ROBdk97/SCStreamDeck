using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SCStreamDeck.ActionKeys.Settings;

/// <summary>
///     Settings schema for Stream Deck Plus dial actions.
/// </summary>
public sealed class DialSettings
{
    [JsonProperty(PropertyName = "rotateLeftFunction")]
    public string? RotateLeftFunction { get; set; }

    [JsonProperty(PropertyName = "rotateRightFunction")]
    public string? RotateRightFunction { get; set; }

    [JsonProperty(PropertyName = "pressFunction")]
    public string? PressFunction { get; set; }

    [JsonProperty(PropertyName = "touchFunctionsEnabled")]
    public bool TouchFunctionsEnabled { get; set; }

    [JsonProperty(PropertyName = "touchLeftFunction")]
    public string? TouchLeftFunction { get; set; }

    [JsonProperty(PropertyName = "touchMiddleFunction")]
    public string? TouchMiddleFunction { get; set; }

    [JsonProperty(PropertyName = "touchRightFunction")]
    public string? TouchRightFunction { get; set; }

    [JsonProperty(PropertyName = "clickSoundPath")]
    public string? ClickSoundPath { get; set; }

    [JsonProperty(PropertyName = "showTouchText")]
    public bool ShowTouchText { get; set; } = false;

    [JsonProperty(PropertyName = "telemetryDisplayEnabled")]
    public bool TelemetryDisplayEnabled { get; set; }

    [JsonProperty(PropertyName = "telemetryDialMode")]
    public bool TelemetryDialMode { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? AdditionalSettings { get; set; }
}
