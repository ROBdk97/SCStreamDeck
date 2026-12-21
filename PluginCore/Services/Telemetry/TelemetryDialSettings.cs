using Newtonsoft.Json.Linq;

namespace SCStreamDeck.Services.Telemetry;

internal enum DialInstrumentDesign
{
    Classic,
    Digital,
    Bar,
    Gauge,
    Vertical,
    Compass
}

internal sealed record TelemetryDialSettings(TelemetryDisplaySettings Display, string[] Pages, bool AllowActions)
{
    public DialInstrumentDesign Design { get; init; }

    public static TelemetryDialSettings From(JObject? settings)
    {
        TelemetryDisplaySettings display = TelemetryDisplaySettings.From(settings);
        string[] pages = (settings?["pages"] as JArray ?? []).Where(value => value.Type == JTokenType.String)
            .Select(value => value.Value<string>()!)
            .Where(value => value.StartsWith("field:", StringComparison.Ordinal) ||
                            TelemetryCatalog.Stats.Any(option => option.Value == value))
            .Distinct(StringComparer.Ordinal).Take(16).ToArray();
        if (pages.Length == 0)
            pages = [display.Selection ?? "field:vehicle.state.flight.instruments.speed"];
        return new(display, pages,
            settings?["allowActions"] is { Type: JTokenType.Boolean } allow && allow.Value<bool>())
        {
            Design = settings?["dialInstrumentDesign"]?.Type == JTokenType.String
                ? settings.Value<string>("dialInstrumentDesign") switch
                {
                    "digital" => DialInstrumentDesign.Digital,
                    "bar" => DialInstrumentDesign.Bar,
                    "gauge" => DialInstrumentDesign.Gauge,
                    "vertical" => DialInstrumentDesign.Vertical,
                    "compass" => DialInstrumentDesign.Compass,
                    _ => DialInstrumentDesign.Classic
                }
                : DialInstrumentDesign.Classic
        };
    }

    public static int Move(int index, int ticks, int count) =>
        count <= 0 ? 0 : (int)((((long)index + ticks) % count + count) % count);
}
