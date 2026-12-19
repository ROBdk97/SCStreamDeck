using System.Globalization;
using System.Text;
using ROBdk97.ScLocalTelemetry.Fields;

namespace SCStreamDeck.Services.Telemetry;

internal readonly record struct TelemetryKeyFace(bool Toggle, bool? State, bool Available, int? Percent,
    TelemetrySeverity Severity = TelemetrySeverity.Normal)
{
    public static TelemetryKeyFace Create(bool toggle, bool? state, string value, double? fraction,
        TelemetrySeverity severity = TelemetrySeverity.Normal)
    {
        int? percent = fraction is { } number && double.IsFinite(number)
            ? (int)Math.Round(Math.Clamp(number, 0, 1) * 100)
            : null;
        return new(toggle, state, toggle ? state.HasValue :
            !string.IsNullOrWhiteSpace(value) && value != "--" && severity != TelemetrySeverity.Unavailable, percent, severity);
    }

    public string Accent => !Available ? "#d7a65a" : Toggle ? State == true ? "#65e6be" : "#7f99ac" : Severity switch
    {
        TelemetrySeverity.Warning => "#f3ce67",
        TelemetrySeverity.Danger => "#ff925c",
        TelemetrySeverity.Critical => "#ff5d70",
        _ => "#58c9ed"
    };

    public string ToSvg()
    {
        string accent = Accent;
        string footer;
        if (!Available)
        {
            footer = $"""<path d="M25 135H119" stroke="{accent}" stroke-width="2" stroke-dasharray="4 5" opacity=".55"/>""";
        }
        else if (Toggle)
        {
            footer = $"""
                <rect x="44" y="130" width="56" height="10" rx="5" fill="#101b25" stroke="#304758"/>
                <rect x="{(State == true ? 76 : 48)}" y="133" width="20" height="4" rx="2" fill="{accent}"/>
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
