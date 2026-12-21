using Newtonsoft.Json.Linq;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetryDisplaySettings(string? Selection, bool ShowLabel, bool ShowValue)
{
    public bool InstrumentStyle { get; init; } = true;
    public InstrumentDesign InstrumentDesign { get; init; }
    public bool CompactDisplay { get; init; }
    public TelemetryFieldDisplayOptions FieldDisplay { get; init; } = TelemetryFieldDisplayOptions.Default;

    public static TelemetryDisplaySettings From(JObject? settings)
    {
        string? selection = settings?["selection"] is { Type: JTokenType.String } value ? value.Value<string>() : null;
        return new(selection, ReadBoolean(settings, "showLabel"), ReadBoolean(settings, "showValue"))
        {
            InstrumentStyle = ReadBoolean(settings, "instrumentStyle"),
            InstrumentDesign = InstrumentDesignParser.Read(settings?["instrumentDesign"] is { Type: JTokenType.String } design
                ? design.Value<string>() : null),
            CompactDisplay = settings?["compactDisplay"] is { Type: JTokenType.Boolean } compact && compact.Value<bool>(),
            FieldDisplay = TelemetryFieldDisplayOptions.From(settings?["fieldDisplay"], selection)
        };
    }

    private static bool ReadBoolean(JObject? settings, string key) =>
        settings?[key] is { Type: JTokenType.Boolean } value ? value.Value<bool>() : true;
}
