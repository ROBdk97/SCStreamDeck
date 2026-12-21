using System.Globalization;
using System.Text;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck.Services.Telemetry;

internal enum InstrumentDesign
{
    Automatic,
    Panel,
    Digital,
    Bar,
    Gauge
}

internal static class InstrumentDesignParser
{
    public static InstrumentDesign Read(string? value) => value switch
    {
        "panel" => InstrumentDesign.Panel,
        "digital" => InstrumentDesign.Digital,
        "bar" => InstrumentDesign.Bar,
        "gauge" => InstrumentDesign.Gauge,
        _ => InstrumentDesign.Automatic
    };
}

internal readonly record struct TelemetryKeyFace(bool Toggle, bool? State, bool Available, int? Percent,
    TelemetrySeverity Severity = TelemetrySeverity.Normal)
{
    public InstrumentPalette Palette { get; init; } = InstrumentPalette.Default;
    public InstrumentDesign Design { get; init; }
    public static TelemetryKeyFace Create(bool toggle, bool? state, string value, double? fraction,
        TelemetrySeverity severity = TelemetrySeverity.Normal, InstrumentPalette? palette = null)
    {
        int? percent = fraction is { } number && double.IsFinite(number)
            ? (int)Math.Round(Math.Clamp(number, 0, 1) * 100)
            : null;
        return new(toggle, state, toggle ? state.HasValue :
            !string.IsNullOrWhiteSpace(value) && value != "--" && severity != TelemetrySeverity.Unavailable, percent, severity)
        { Palette = palette ?? InstrumentPalette.Default };
    }

    public static TelemetryKeyFace Local(bool? state, InstrumentPalette palette, InstrumentDesign design,
        TelemetrySeverity severity = TelemetrySeverity.Normal) =>
        new(state.HasValue, state, true, null, severity) { Palette = palette, Design = design };

    public string Accent => !Available ? "#d7a65a" : Toggle ? Palette.Accent : Severity switch
    {
        TelemetrySeverity.Warning => Palette.Warning,
        TelemetrySeverity.Danger => Palette.Danger,
        TelemetrySeverity.Critical => Palette.Critical,
        _ => Palette.Accent
    };

    public string ToSvg()
    {
        string accent = Accent;
        string footer;
        if (!Available)
        {
            footer = $"""<path d="M25 135H119" stroke="{accent}" stroke-width="2" stroke-dasharray="4 5" opacity=".55"/>""";
        }
        else if (Design == InstrumentDesign.Panel)
        {
            footer = Toggle
                ? $"""<circle cx="72" cy="134" r="3" fill="{accent}" opacity="{(State == true ? "1" : ".25")}"/>"""
                : "";
        }
        else if (Design == InstrumentDesign.Digital)
        {
            string opacity = Toggle && State == false ? ".25" : ".8";
            footer = $"""<path d="M20 134H47M54 134H90M97 134H124" stroke="{accent}" stroke-width="2" opacity="{opacity}"/>""";
        }
        else if (Toggle)
        {
            footer = $"""
                <rect x="44" y="130" width="56" height="10" rx="5" fill="#101b25" stroke="#304758"/>
                <rect x="{(State == true ? 76 : 48)}" y="133" width="20" height="4" rx="2" fill="{accent}"/>
                """;
        }
        else if (Percent is { } gaugePercent && Design == InstrumentDesign.Gauge)
        {
            string dash = (126 * gaugePercent / 100d).ToString("0.##", CultureInfo.InvariantCulture);
            footer = $"""
                <path d="M23 119 Q72 147 121 119" fill="none" stroke="#253541" stroke-width="4" pathLength="126"/>
                <path d="M23 119 Q72 147 121 119" fill="none" stroke="{accent}" stroke-width="4" pathLength="126" stroke-dasharray="{dash} 126"/>
                """;
        }
        else if (Percent is { } percent)
        {
            string width = (104 * percent / 100d).ToString("0.##", CultureInfo.InvariantCulture);
            footer = $"""
                <rect x="20" y="133" width="104" height="4" rx="2" fill="#253541"/>
                <rect x="20" y="133" width="{width}" height="4" rx="2" fill="{accent}"/>
                """;
        }
        else
        {
            footer = $"""
                <path d="M20 135H124" stroke="#253541" stroke-width="2"/>
                <path d="M20 135H38M106 135H124" stroke="{accent}" stroke-width="2"/>
                """;
        }

        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144">
              <defs>
                <linearGradient id="panel" x2="0" y2="1">
                  <stop stop-color="#142332"/><stop offset="1" stop-color="#080e15"/>
                </linearGradient>
              </defs>
              <rect width="144" height="144" rx="18" fill="#05090e"/>
              <rect x="5" y="5" width="134" height="134" rx="15" fill="url(#panel)" stroke="#293d4d"/>
              <path d="M8 37V20Q8 8 20 8H37M107 136H124Q136 136 136 124V107"
                    fill="none" stroke="{accent}" stroke-width="2" opacity="{(Available ? ".8" : ".4")}"/>
              <path d="M19 13V11M25 13V9M31 13V7" stroke="{accent}" stroke-width="2"/>
              <path d="M43 10H106" stroke="{accent}" opacity=".22"/>
              <circle cx="122" cy="11" r="2.5" fill="{accent}"/>
              {footer}
            </svg>
            """;
    }

    public string ToDataUrl() => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(ToSvg()));
}
