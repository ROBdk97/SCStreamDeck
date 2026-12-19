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

    public TelemetryDisplayRules Apply(TelemetryField field) => field.Display with
    {
        Precision = Precision ?? field.Display.Precision,
        CompactPrecision = Precision ?? field.Display.CompactPrecision,
        Multiplier = Multiplier ?? field.Display.Multiplier,
        Unit = Unit ?? field.Display.Unit,
        NumberFormat = NumberFormat ?? field.Display.NumberFormat,
        Low = Limits == null ? field.Display.Low : HighThresholds ? null : Limits,
        High = Limits == null ? field.Display.High : HighThresholds ? Limits : null
    };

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
            Limits = thresholds.Length > 0 && ordered ? limits : null
        };
    }

    private static double? Number(JToken? value) =>
        value?.Type is JTokenType.Integer or JTokenType.Float &&
        double.TryParse(value.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
        double.IsFinite(number) ? number : null;
}
