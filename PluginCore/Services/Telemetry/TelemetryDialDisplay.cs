using System.Drawing;
using System.Globalization;
using System.Security;
using System.Text;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Models;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetryDialDisplay(string Label, string Value, string Caption, TelemetryKeyFace Face)
{
    public int MaxTextLines { get; init; }
    private int ValueFontSize => Value.Length > 16 ? 16 : Value.Length > 11 ? 22 : 30;

    public static TelemetryDialDisplay Create(TelemetryDialSettings settings, TelemetrySnapshot snapshot, int index, bool details)
    {
        int page = TelemetryDialSettings.Move(index, 0, settings.Pages.Length);
        string selection = settings.Pages[page];
        TelemetryOption? option = TelemetryCatalog.Stats.FirstOrDefault(item => item.Value == selection);
        TelemetryField? field = option?.Field;
        // Per-field overrides must never leak to a different page.
        TelemetryFieldDisplayOptions rules = selection == settings.Display.Selection
            ? settings.Display.FieldDisplay : TelemetryFieldDisplayOptions.Default;
        string value = TelemetryCatalog.GetStat(selection, snapshot, rules, TelemetryDisplaySurface.Touch);
        if (details && field != null && snapshot.Fields?.GetValueOrDefault(field.Id) is Gauge gauge)
            value = field.Format(gauge.Current, TelemetryDisplaySurface.Touch, rules.Apply(field)) + " / " +
                    field.Format(gauge.Max, TelemetryDisplaySurface.Touch, rules.Apply(field));
        TelemetrySeverity severity = TelemetryCatalog.GetStatSeverity(selection, snapshot, rules);
        string context = GetCaptionContext(selection, option, snapshot, value, details, rules);
        string label = option == null ? "" : TelemetryCatalog.GetDisplayLabel(option, false);
        return new(label, value, $"< {page + 1} / {settings.Pages.Length} >  {context}",
            TelemetryKeyFace.Create(false, null, value, TelemetryCatalog.GetStatFraction(selection, snapshot), severity))
        {
            MaxTextLines = value != "--" && TelemetryCatalog.IsTextStat(selection)
                ? details ? 3 : 2 : 0
        };
    }

    private static string GetCaptionContext(string selection, TelemetryOption? option, TelemetrySnapshot snapshot,
        string value, bool details, TelemetryFieldDisplayOptions rules)
    {
        TelemetryField? field = option?.Field;
        string? unit = field == null ? null : rules.Apply(field).Unit;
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
        string bar = Face.Available && Face.Percent is { } percent
            ? $"""<rect x="12" y="93" width="{(176 * percent / 100d).ToString("0.##", CultureInfo.InvariantCulture)}" height="3" rx="1.5" fill="{accent}"/>"""
            : "";
        string svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="0 0 200 100">
              <rect width="200" height="100" rx="8" fill="#09131e"/>
              <path d="M1 22V9Q1 1 9 1H45M155 99H191Q199 99 199 91V78"
                    fill="none" stroke="{accent}" stroke-width="2"/>
              <circle cx="187" cy="12" r="2" fill="{accent}"/>
              <rect x="12" y="93" width="176" height="3" rx="1.5" fill="#253541"/>
              {bar}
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
