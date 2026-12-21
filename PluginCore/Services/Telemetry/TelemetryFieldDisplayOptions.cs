using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetryFieldDisplayOptions
{
    public static readonly TelemetryFieldDisplayOptions Default = new();
    public int? Precision { get; init; }
    public double? Multiplier { get; init; }
    public string? Unit { get; init; }
    public TelemetryNumberFormat? NumberFormat { get; init; }
    public bool WarningColors { get; init; } = true;
    public bool HighThresholds { get; init; }
    public TelemetryLimits? Limits { get; init; }
    public double? DialMinimum { get; init; }
    public double? DialMaximum { get; init; }

    public TelemetryDisplayRules Apply(TelemetryField field, bool generic = false)
    {
        TelemetryDisplayRules defaults = generic ? new TelemetryDisplayRules()
            : TelemetryFieldCatalog.Bundled.Find(field.Id)?.Display ?? field.Display;
        return defaults with
        {
            Precision = Precision ?? defaults.Precision,
            CompactPrecision = Precision ?? defaults.CompactPrecision,
            Multiplier = Multiplier ?? defaults.Multiplier,
            Unit = Unit ?? defaults.Unit,
            NumberFormat = NumberFormat ?? defaults.NumberFormat,
            Low = Limits == null ? defaults.Low : HighThresholds ? null : Limits,
            High = Limits == null ? defaults.High : HighThresholds ? Limits : null
        };
    }

    public static TelemetryFieldDisplayOptions From(JToken? value, string? selection)
    {
        if (value is not JObject data || data["field"]?.Type != JTokenType.String ||
            data.Value<string>("field") != selection) return Default;
        double? precision = Number(data["precision"]);
        bool high = data["direction"]?.Type == JTokenType.String && data.Value<string>("direction") == "high";
        TelemetryLimits limits = new(Number(data["warning"]), Number(data["danger"]), Number(data["critical"]));
        double[] thresholds = new[] { limits.Warning, limits.Danger, limits.Critical }
            .OfType<double>().ToArray();
        bool ordered = thresholds.Zip(thresholds.Skip(1)).All(pair =>
            high ? pair.First <= pair.Second : pair.First >= pair.Second);
        double? dialMinimum = Number(data["dialMinimum"]);
        double? dialMaximum = Number(data["dialMaximum"]);
        bool validDialScale = dialMinimum.HasValue && dialMaximum.HasValue && dialMinimum < dialMaximum;
        string? unit = data["unit"]?.Type == JTokenType.String ? data.Value<string>("unit")?.Trim() : null;
        return new()
        {
            Precision = precision is >= 0 and <= 6 && precision == Math.Truncate(precision.Value) ? (int)precision.Value : null,
            Multiplier = Number(data["multiplier"]),
            Unit = unit is { Length: > 0 and <= 24 } && !unit.Any(char.IsControl) ? unit : null,
            NumberFormat = data["numberFormat"]?.Type == JTokenType.String &&
                Enum.TryParse(data.Value<string>("numberFormat"), out TelemetryNumberFormat format) && Enum.IsDefined(format)
                    ? format : null,
            WarningColors = data["warningColors"]?.Type != JTokenType.Boolean || data.Value<bool>("warningColors"),
            HighThresholds = high,
            Limits = thresholds.Length > 0 && ordered ? limits : null,
            DialMinimum = validDialScale ? dialMinimum : null,
            DialMaximum = validDialScale ? dialMaximum : null
        };
    }

    private static double? Number(JToken? value) =>
        value?.Type is JTokenType.Integer or JTokenType.Float &&
        double.TryParse(value.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
        double.IsFinite(number) ? number : null;
}
