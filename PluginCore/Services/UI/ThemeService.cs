using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Installation;

namespace SCStreamDeck.Services.UI;

public sealed record ThemeInfo(string File, string Name);

internal sealed record InstrumentPalette(string Accent, string Warning, string Danger, string Critical)
{
    public static readonly InstrumentPalette Default = new("#5ec3ca", "#f3ce67", "#ff925c", "#ff5d70");
}

public sealed class ThemeService(PathProviderService pathProvider)
{
    private readonly PathProviderService _pathProvider =
        pathProvider ?? throw new ArgumentNullException(nameof(pathProvider));
    private readonly ConcurrentDictionary<string, (DateTime Modified, InstrumentPalette Palette)> _palettes = new();

    public string ThemesDirectory => Path.Combine(_pathProvider.BaseDirectory, "PropertyInspector", "css", "themes");

    internal async Task<InstrumentPalette> GetPaletteAsync(StateService state, CancellationToken token)
    {
        string? theme = await state.GetSelectedThemeAsync(token).ConfigureAwait(false);
        if (!IsValidThemeFile(theme)) theme = "default.css";
        try
        {
            string path = Path.Combine(ThemesDirectory, theme!);
            DateTime modified = File.GetLastWriteTimeUtc(path);
            if (_palettes.TryGetValue(path, out var cached) && cached.Modified == modified) return cached.Palette;
            string css = await File.ReadAllTextAsync(path, token).ConfigureAwait(false);
            InstrumentPalette palette = ParsePalette(css);
            _palettes[path] = (modified, palette);
            return palette;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return InstrumentPalette.Default;
        }
    }

    internal static InstrumentPalette ParsePalette(string css)
    {
        string source = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        string accent = ParseColor(source, "theme-accent-rgb") ?? InstrumentPalette.Default.Accent;
        return new InstrumentPalette(accent,
            ParseColor(source, "instrument-warning-rgb") ?? Blend(InstrumentPalette.Default.Warning, accent),
            ParseColor(source, "instrument-danger-rgb") ?? Blend(InstrumentPalette.Default.Danger, accent),
            ParseColor(source, "instrument-critical-rgb") ?? Blend(InstrumentPalette.Default.Critical, accent));
    }

    private static string? ParseColor(string source, string variable)
    {
        MatchCollection matches = Regex.Matches(source,
            $@"--{Regex.Escape(variable)}\s*:\s*(\d{{1,3}})\s*,\s*(\d{{1,3}})\s*,\s*(\d{{1,3}})\s*;",
            RegexOptions.CultureInvariant);
        if (matches.Count == 0) return null;
        Match match = matches[^1];
        int[] rgb = Enumerable.Range(1, 3).Select(i => int.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
        return rgb.All(component => component <= 255)
            ? $"#{rgb[0]:x2}{rgb[1]:x2}{rgb[2]:x2}" : null;
    }

    private static string Blend(string semantic, string accent)
    {
        int[] rgb = Enumerable.Range(0, 3).Select(i =>
            (int)Math.Round(Convert.ToInt32(semantic.Substring(1 + i * 2, 2), 16) * 0.85 +
                            Convert.ToInt32(accent.Substring(1 + i * 2, 2), 16) * 0.15)).ToArray();
        return $"#{rgb[0]:x2}{rgb[1]:x2}{rgb[2]:x2}";
    }

    public IReadOnlyList<ThemeInfo> GetAvailableThemes()
    {
        try
        {
            string dir = ThemesDirectory;
            if (!Directory.Exists(dir))
            {
                return [];
            }

            string[] files = Directory.GetFiles(dir, "*.css", SearchOption.TopDirectoryOnly);

            List<ThemeInfo> themes = [];
            themes.AddRange(from fullPath in files
                            select Path.GetFileName(fullPath)
                into fileName
                            where !fileName.StartsWith('_')
                            select new ThemeInfo(fileName, ToDisplayName(fileName)));

            return themes
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Err($"[{nameof(ThemeService)}] Failed to enumerate themes: {ex.Message}", ex);
            return [];
        }
    }

    public bool IsValidThemeFile(string? themeFile)
    {
        if (string.IsNullOrWhiteSpace(themeFile))
        {
            return false;
        }

        // No subdirectories, no path traversal.
        if (!string.Equals(Path.GetFileName(themeFile), themeFile, StringComparison.Ordinal))
        {
            return false;
        }

        if (!themeFile.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string fullPath = Path.Combine(ThemesDirectory, themeFile);
        return File.Exists(fullPath);
    }

    private static string ToDisplayName(string fileName)
    {
        string name = Path.GetFileNameWithoutExtension(fileName);
        name = name.Replace('_', ' ').Replace('-', ' ').Trim();
        if (name.Length == 0)
        {
            return fileName;
        }

        TextInfo textInfo = CultureInfo.InvariantCulture.TextInfo;
        return textInfo.ToTitleCase(name);
    }
}
