using FluentAssertions;
using SCStreamDeck.Common;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Installation;
using SCStreamDeck.Services.UI;

namespace Tests.Unit.Services.UI;

public sealed class ThemeServiceTests
{
    [Theory]
    [InlineData("origin-starlight.css", "#ffffff")]
    [InlineData("terra-verdant.css", "#00ff00")]
    [InlineData("crimson-corsair.css", "#ff0000")]
    [InlineData("banu-amethyst.css", "#7f00ff")]
    [InlineData("pyro-ember.css", "#ff7f00")]
    [InlineData("concierge-gold.css", "#ffff00")]
    [InlineData("default.css", "#00ffff")]
    public void BuiltInThemeProvidesRequestedInstrumentAccent(string file, string expected)
    {
        string css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PropertyInspector", "css", "themes", file));
        ThemeService.ParsePalette(css).Accent.Should().Be(expected);
    }

    [Theory]
    [InlineData(":root { --theme-accent-rgb: 220, 38, 55; }", "#dc2637")]
    [InlineData(":root { --theme-accent-rgb: 78, 156, 255; }", "#4e9cff")]
    [InlineData("/* --theme-accent-rgb: 0, 0, 0; */ :root { --theme-accent-rgb: 1, 2, 3; --theme-accent-rgb: 4, 5, 6; }", "#040506")]
    [InlineData(":root { --theme-accent-rgb: 999, 0, 0; }", "#5ec3ca")]
    [InlineData(":root { --theme-accent-rgb: invalid; }", "#5ec3ca")]
    public void InstrumentAccentUsesTheThemePaletteOrSafeDefault(string css, string expected) =>
        ThemeService.ParsePalette(css).Accent.Should().Be(expected);

    [Fact]
    public void CustomAndExplicitStatusColorsFollowTheTheme()
    {
        InstrumentPalette blue = ThemeService.ParsePalette(":root { --theme-accent-rgb: 78, 156, 255; }");
        InstrumentPalette red = ThemeService.ParsePalette(":root { --theme-accent-rgb: 220, 38, 55; }");
        blue.Warning.Should().NotBe(red.Warning);
        blue.Danger.Should().NotBe(red.Danger);
        blue.Critical.Should().NotBe(red.Critical);
        InstrumentPalette explicitColors = ThemeService.ParsePalette("""
            :root { --theme-accent-rgb: 1, 2, 3; --instrument-warning-rgb: 10, 20, 30;
                    --instrument-danger-rgb: 20, 30, 40; --instrument-critical-rgb: 30, 40, 50; }
            """);
        explicitColors.Should().Be(new InstrumentPalette("#010203", "#0a141e", "#141e28", "#1e2832"));
    }

    [Fact]
    public async Task InstrumentAccentFollowsPersistedThemeAndFallsBackForMissingThemes()
    {
        using TempDir temp = new();
        TestPathProviderService paths = new(temp.Path);
        ThemeService themes = new(paths);
        Directory.CreateDirectory(themes.ThemesDirectory);
        await File.WriteAllTextAsync(Path.Combine(themes.ThemesDirectory, "default.css"),
            ":root { --theme-accent-rgb: 94, 195, 202; }");
        await File.WriteAllTextAsync(Path.Combine(themes.ThemesDirectory, "red.css"),
            ":root { --theme-accent-rgb: 220, 38, 55; }");
        StateService state = new(paths, new SystemFileSystem());

        (await themes.GetPaletteAsync(state, CancellationToken.None)).Accent.Should().Be("#5ec3ca");
        await state.UpdateSelectedThemeAsync("red.css");
        (await themes.GetPaletteAsync(state, CancellationToken.None)).Accent.Should().Be("#dc2637");
        await state.UpdateSelectedThemeAsync("missing.css");
        (await themes.GetPaletteAsync(state, CancellationToken.None)).Accent.Should().Be("#5ec3ca");
    }

    [Fact]
    public void GetAvailableThemes_ReturnsEmpty_WhenThemesDirectoryMissing()
    {
        using TempDir temp = new();
        TestPathProviderService pathProvider = new(temp.Path);
        pathProvider.EnsureCacheDirExists();
        ThemeService service = new(pathProvider);

        IReadOnlyList<ThemeInfo> themes = service.GetAvailableThemes();

        themes.Should().BeEmpty();
    }

    [Fact]
    public void GetAvailableThemes_FiltersUnderscore_AndSortsByDisplayName()
    {
        using TempDir temp = new();
        TestPathProviderService pathProvider = new(temp.Path);
        pathProvider.EnsureCacheDirExists();
        ThemeService service = new(pathProvider);

        Directory.CreateDirectory(service.ThemesDirectory);
        File.WriteAllText(Path.Combine(service.ThemesDirectory, "_template.css"), "/* ignored */");
        File.WriteAllText(Path.Combine(service.ThemesDirectory, "zulu-theme.css"), "/* ok */");
        File.WriteAllText(Path.Combine(service.ThemesDirectory, "bravo_theme.css"), "/* ok */");
        File.WriteAllText(Path.Combine(service.ThemesDirectory, "alpha.css"), "/* ok */");

        IReadOnlyList<ThemeInfo> themes = service.GetAvailableThemes();

        themes.Select(t => t.File).Should().Equal("alpha.css", "bravo_theme.css", "zulu-theme.css");
        themes.Select(t => t.Name).Should().Equal("Alpha", "Bravo Theme", "Zulu Theme");
    }

    [Fact]
    public void IsValidThemeFile_RejectsSubdirectoriesAndNonCss_AndRequiresFileExists()
    {
        using TempDir temp = new();
        TestPathProviderService pathProvider = new(temp.Path);
        pathProvider.EnsureCacheDirExists();
        ThemeService service = new(pathProvider);
        Directory.CreateDirectory(service.ThemesDirectory);
        File.WriteAllText(Path.Combine(service.ThemesDirectory, "alpha.css"), "/* ok */");

        service.IsValidThemeFile(null).Should().BeFalse();
        service.IsValidThemeFile(string.Empty).Should().BeFalse();
        service.IsValidThemeFile("sub\\alpha.css").Should().BeFalse();
        service.IsValidThemeFile("..\\alpha.css").Should().BeFalse();
        service.IsValidThemeFile("alpha.txt").Should().BeFalse();
        service.IsValidThemeFile("missing.css").Should().BeFalse();
        service.IsValidThemeFile("alpha.css").Should().BeTrue();
    }

    private sealed class TestPathProviderService(string baseDir) : PathProviderService(baseDir, Path.Combine(baseDir, "cache"))
    {
        public void EnsureCacheDirExists() => Directory.CreateDirectory(CacheDirectory);
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SCStreamDeck.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, true);
                }
            }
            catch
            {
                // Best-effort cleanup.
            }
        }
    }
}
