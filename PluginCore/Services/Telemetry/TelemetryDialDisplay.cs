using System.Drawing;
using System.Globalization;
using System.Security;
using System.Text;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Models;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetryDialDisplay(string Label, string Value, string Caption, TelemetryKeyFace Face)
{
    public int MaxTextLines { get; init; }
    public DialInstrumentDesign Design { get; init; }
    public double? Heading { get; init; }
    private int ValueFontSize => Value.Length > 16 ? 16 : Value.Length > 11 ? 22 : 30;

    public static TelemetryDialDisplay Create(TelemetryDialSettings settings, TelemetrySnapshot snapshot, int index, bool details,
        InstrumentPalette? palette = null)
    {
        int page = TelemetryDialSettings.Move(index, 0, settings.Pages.Length);
        string selection = settings.Pages[page];
        TelemetryOption? option = TelemetryCatalog.GetStats(snapshot.Catalog).FirstOrDefault(item => item.Value == selection);
        TelemetryField? field = option?.Field;
        // Per-field overrides must never leak to a different page.
        TelemetryFieldDisplayOptions rules = selection == settings.Display.Selection
            ? settings.Display.FieldDisplay : TelemetryFieldDisplayOptions.Default;
        string value = TelemetryCatalog.GetStat(selection, snapshot, rules, TelemetryDisplaySurface.Touch);
        if (details && field != null && snapshot.Fields?.GetValueOrDefault(field.Id) is Gauge gauge)
            value = field.Format(gauge.Current, TelemetryDisplaySurface.Touch, TelemetryCatalog.DisplayRules(field, rules)) + " / " +
                    field.Format(gauge.Max, TelemetryDisplaySurface.Touch, TelemetryCatalog.DisplayRules(field, rules));
        TelemetrySeverity severity = TelemetryCatalog.GetStatSeverity(selection, snapshot, rules);
        string context = GetCaptionContext(selection, option, snapshot, value, details, rules);
        string label = option == null ? "" : TelemetryCatalog.GetDisplayLabel(option, false);
        return new(label, value, $"< {page + 1} / {settings.Pages.Length} >  {context}",
            TelemetryKeyFace.Create(false, null, value, GetFraction(selection, snapshot, rules), severity, palette))
        {
            Design = settings.Design,
            Heading = selection == "field:vehicle.state.flight.instruments.heading" &&
                      snapshot.Fields?.GetValueOrDefault("vehicle.state.flight.instruments.heading") is { } raw
                ? ReadHeading(raw) : null,
            MaxTextLines = value != "--" && TelemetryCatalog.IsTextStat(selection, snapshot)
                ? details ? 3 : 2 : 0
        };
    }

    private static double? GetFraction(string selection, TelemetrySnapshot snapshot, TelemetryFieldDisplayOptions rules)
    {
        if (rules.DialMinimum is { } min && rules.DialMaximum is { } max &&
            selection.StartsWith("field:", StringComparison.Ordinal) &&
            snapshot.Fields?.GetValueOrDefault(selection["field:".Length..]) is { } value)
        {
            double number = value switch
            {
                Gauge gauge => gauge.Current,
                float n => n,
                double n => n,
                decimal n => (double)n,
                int n => n,
                long n => n,
                _ => double.NaN
            };
            double fraction = (number - min) / (max - min);
            if (double.IsFinite(fraction)) return Math.Clamp(fraction, 0, 1);
        }
        return TelemetryCatalog.GetStatFraction(selection, snapshot);
    }

    private static double? ReadHeading(object value)
    {
        double result = value switch
        {
            float number => number,
            double number => number,
            decimal number => (double)number,
            int number => number,
            long number => number,
            _ => double.NaN
        };
        return double.IsFinite(result) ? ((result % 360) + 360) % 360 : null;
    }

    private static string GetCaptionContext(string selection, TelemetryOption? option, TelemetrySnapshot snapshot,
        string value, bool details, TelemetryFieldDisplayOptions rules)
    {
        TelemetryField? field = option?.Field;
        string? unit = field == null ? null : TelemetryCatalog.DisplayRules(field, rules).Unit;
        bool contract = selection.StartsWith("field:actor.state.tracked_contract.details.", StringComparison.Ordinal) ||
                        selection.StartsWith("Actor.State.TrackedContract.Details.", StringComparison.Ordinal);
        if (!contract)
        {
            return value == "--" ? "Unavailable"
                : details && !string.IsNullOrWhiteSpace(unit) ? unit
                : option == null ? "Unavailable" : TelemetryCatalog.GetDisplayContext(option);
        }
        TrackedContractTelemetry? tracked = snapshot.Actor?.State?.TrackedContract;
        return snapshot.Actor?.State == null ? "Contract unavailable" : tracked switch
        {
            null or { Revision: 0 } => "No tracked contract",
            { IsPending: true } => "Loading contract",
            { Details: { } current } when details && !string.IsNullOrWhiteSpace(current.GiverName) => current.GiverName,
            { Details: { ObjectivesTotal: > 0 } current } =>
                $"{current.ObjectivesCompleted} / {current.ObjectivesTotal} objectives",
            _ => "Tracked contract"
        };
    }

    public JObject ToFeedback()
    {
        string accent = Face.Accent;
        string text = RenderText(accent);
        string decoration = RenderInstrument(accent);
        string svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="0 0 200 100">
              <rect width="200" height="100" rx="8" fill="#09131e"/>
              <path d="M1 22V9Q1 1 9 1H45M155 99H191Q199 99 199 91V78"
                    fill="none" stroke="{accent}" stroke-width="2"/>
              <circle cx="187" cy="12" r="2" fill="{accent}"/>
              {decoration}
              {text}
            </svg>
            """;
        return new()
        {
            ["background"] = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg)),
            ["label"] = Label,
            ["value"] = new JObject
            {
                ["enabled"] = text.Length == 0,
                ["value"] = Value,
                ["color"] = accent,
                ["font"] = new JObject { ["size"] = ValueFontSize }
            },
            ["caption"] = Caption
        };
    }

    private string RenderInstrument(string accent)
    {
        int? percent = Face.Available ? Face.Percent : null;
        string width = (176 * (percent ?? 0) / 100d).ToString("0.##", CultureInfo.InvariantCulture);
        string amount = (percent ?? 0).ToString(CultureInfo.InvariantCulture);
        return Design switch
        {
            DialInstrumentDesign.Digital =>
                $"""<path d="M8 30V24H24M176 24H192V30M8 70V76H24M176 76H192V70" fill="none" stroke="{accent}" opacity=".65" stroke-width="2"/>""",
            DialInstrumentDesign.Gauge when percent != null =>
                $"""<path d="M8 96 Q100 85 192 96" fill="none" stroke="#253541" stroke-width="3" pathLength="100"/><path d="M8 96 Q100 85 192 96" fill="none" stroke="{accent}" stroke-width="3" pathLength="100" stroke-dasharray="{amount} 100"/>""",
            DialInstrumentDesign.Vertical when percent != null =>
                $"""<rect x="3" y="30" width="3" height="40" rx="1.5" fill="#253541"/><rect x="3" y="{(70 - 40 * percent.Value / 100d).ToString("0.##", CultureInfo.InvariantCulture)}" width="3" height="{(40 * percent.Value / 100d).ToString("0.##", CultureInfo.InvariantCulture)}" rx="1.5" fill="{accent}"/>""",
            DialInstrumentDesign.Compass when Face.Available && Heading is { } heading => RenderCompass(heading, accent),
            DialInstrumentDesign.Classic =>
                $"""<rect x="12" y="93" width="176" height="3" rx="1.5" fill="#253541"/>{(percent != null ? $"""<rect x="12" y="93" width="{width}" height="3" rx="1.5" fill="{accent}"/>""" : "")}""",
            DialInstrumentDesign.Bar when percent != null =>
                $"""<rect x="12" y="92" width="176" height="5" rx="2.5" fill="#253541"/><rect x="12" y="92" width="{width}" height="5" rx="2.5" fill="{accent}"/>""",
            _ => ""
        };
    }

    private static string RenderCompass(double heading, string accent)
    {
        string[] labels = ["N", "E", "S", "W"];
        StringBuilder ticks = new();
        for (int bearing = 0; bearing < 360; bearing += 45)
        {
            double delta = ((bearing - heading + 540) % 360) - 180;
            if (Math.Abs(delta) > 90) continue;
            string x = (100 + delta).ToString("0.##", CultureInfo.InvariantCulture);
            ticks.Append(CultureInfo.InvariantCulture,
                $"""<path d="M{x} 90v{(bearing % 90 == 0 ? 3 : 2)}" stroke="{accent}" opacity=".8"/>""");
            if (bearing % 90 == 0)
                ticks.Append(CultureInfo.InvariantCulture,
                    $"""<text x="{x}" y="98" text-anchor="middle" font-family="Arial,sans-serif" font-size="7" fill="{accent}">{labels[bearing / 90]}</text>""");
        }
        return $"""<path d="M100 90v3" stroke="{accent}" stroke-width="2"/>{ticks}""";
    }

    private string RenderText(string accent)
    {
        if (MaxTextLines == 0)
            return "";
        int size = MaxTextLines == 3 ? 12 : 14;
        int spacing = MaxTextLines == 3 ? 15 : 18;
        using Bitmap bitmap = new(200, 100);
        using Graphics graphics = Graphics.FromImage(bitmap);
        using Font nativeFont = new(FontFamily.GenericSansSerif, ValueFontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        if (!Value.Contains('\n') && !Value.Contains('\r') &&
            graphics.MeasureString(Value, nativeFont, int.MaxValue, StringFormat.GenericTypographic).Width <= 176)
            return "";
        using Font font = new(FontFamily.GenericSansSerif, size, FontStyle.Bold, GraphicsUnit.Pixel);
        string[] lines = TelemetryTitleFormatter.Format("", Value,
            text => graphics.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic).Width,
            176, MaxTextLines).Split('\n');
        return string.Join("\n", lines.Select((line, index) =>
            $"""<text x="100" y="{53 - (lines.Length - 1) * spacing / 2 + index * spacing}" text-anchor="middle" font-family="Arial,sans-serif" font-size="{size}" font-weight="700" fill="{accent}">{SecurityElement.Escape(line)}</text>"""));
    }
}
