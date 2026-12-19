using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using BarRaider.SdTools.Wrappers;

namespace SCStreamDeck.Services.Telemetry;

internal static class TelemetryTitleFormatter
{
    private const float AvailableWidth = 64;
    private const float AvailableHeight = 66;

    public static string Format(string label, string value, TitleParameters? parameters)
    {
        using Bitmap bitmap = new(72, 72);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        using Font font = CreateFont(parameters);
        int lines = Math.Clamp((int)(AvailableHeight / font.GetHeight(graphics)), 1, 4);
        return Format(label, value,
            text => graphics.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic).Width,
            AvailableWidth, lines);
    }

    private static Font CreateFont(TitleParameters? parameters)
    {
        // Stream Deck title layout uses the configured font size as pixels on a 72px key.
        float size = parameters == null ? 12 : (float)parameters.FontSizeInPoints;
        if (!float.IsFinite(size) || size <= 0)
        {
            size = 12;
        }

        try
        {
            return new Font(parameters?.FontFamilyName ?? "Verdana", size, parameters?.FontStyle ?? FontStyle.Bold, GraphicsUnit.Pixel);
        }
        catch (ArgumentException)
        {
            return new Font(FontFamily.GenericSansSerif, size, FontStyle.Regular, GraphicsUnit.Pixel);
        }
    }

    internal static string Format(string label, string value, Func<string, float> measure, float width, int maxLines)
    {
        string normalizedLabel = Normalize(label);
        string normalizedValue = Normalize(value);
        string? groupSeparator = decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out _)
            ? CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator
            : null;
        if (!string.IsNullOrEmpty(groupSeparator) && groupSeparator.All(char.IsWhiteSpace))
        {
            groupSeparator = " ";
        }

        int valueLineLimit = normalizedLabel.Length == 0 ? maxLines : maxLines > 1 ? maxLines - 1 : 1;
        List<string> valueLines = Wrap(normalizedValue, measure, width, valueLineLimit, groupSeparator);
        int labelLineLimit = Math.Max(0, maxLines - valueLines.Count);
        List<string> lines = Wrap(normalizedLabel, measure, width, labelLineLimit);
        lines.AddRange(valueLines);
        return string.Join("\n", lines);
    }

    private static List<string> Wrap(string remaining, Func<string, float> measure, float width, int maxLines, string? groupSeparator = null)
    {
        List<string> lines = [];
        for (int i = 0; i < maxLines && remaining.Length > 0; i++)
        {
            int length = FittingLength(remaining, measure, width);
            if (length == remaining.Length)
            {
                lines.Add(remaining);
                break;
            }

            if (i == maxLines - 1 || length == 0)
            {
                lines.Add(TrimToFit(remaining, measure, width));
                break;
            }

            int wordEnd = remaining.LastIndexOf(' ', length - 1, length);
            int identifierEnd = remaining.LastIndexOf('_', length - 1, length);
            int groupEnd = !string.IsNullOrEmpty(groupSeparator)
                ? remaining.LastIndexOf(groupSeparator, length - 1, length, StringComparison.Ordinal)
                : -1;
            int take = Math.Max(wordEnd, Math.Max(identifierEnd > 0 ? identifierEnd + 1 : 0,
                groupEnd > 0 ? groupEnd + groupSeparator!.Length : 0));
            if (take == 0)
            {
                take = length;
            }
            lines.Add(remaining[..take].TrimEnd());
            remaining = remaining[take..].TrimStart();
        }

        return lines.Where(line => line.Length > 0).ToList();
    }

    private static string TrimToFit(string text, Func<string, float> measure, float width)
    {
        if (measure(text) <= width)
        {
            return text;
        }

        const string ellipsis = "…";
        if (measure(ellipsis) > width)
        {
            return "";
        }

        int length = FittingLength(text, candidate => measure(candidate + ellipsis), width);
        return text[..length].TrimEnd() + ellipsis;
    }

    private static int FittingLength(string text, Func<string, float> measure, float width)
    {
        int length = 0;
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            int end = elements.ElementIndex + elements.GetTextElement().Length;
            if (measure(text[..end]) > width)
            {
                break;
            }
            length = end;
        }
        return length;
    }

    private static string Normalize(string text) => Regex.Replace(text ?? "", @"\s+", " ").Trim();
}
