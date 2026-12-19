using System.Drawing;
using System.Globalization;
using BarRaider.SdTools.Wrappers;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryTitleFormatterTests
{
    [Fact]
    public void Format_WrapsAndTruncatesWithinWidthWhileKeepingTheValue()
    {
        string title = TelemetryTitleFormatter.Format("Flight Instruments Speed", "1234.56", text => text.Length, 8, 3);

        string[] lines = title.Split('\n');
        lines.Should().HaveCount(3);
        lines.Should().OnlyContain(line => line.Length <= 8);
        lines.Last().Should().Be("1234.56");
    }

    [Fact]
    public void Format_TruncatesLongValuesWithoutSplittingTextElements()
    {
        string title = TelemetryTitleFormatter.Format("Health", "123456789🚀", text =>
            new StringInfo(text).LengthInTextElements, 6, 2);

        title.Should().Be("Health\n12345…");
    }

    [Fact]
    public void Format_FitsDefaultFontUsingActualMeasurements()
    {
        string title = TelemetryTitleFormatter.Format("Atmospheric Density", "123456789", null);
        using Bitmap bitmap = new(72, 72);
        using Graphics graphics = Graphics.FromImage(bitmap);
        using Font font = new("Verdana", 12, FontStyle.Bold, GraphicsUnit.Pixel);

        title.Split('\n').Should().OnlyContain(line =>
            graphics.MeasureString(line, font, int.MaxValue, StringFormat.GenericTypographic).Width <= 64);
    }

    [Theory]
    [InlineData("Speed", "1500")]
    [InlineData("Health", "100")]
    [InlineData("Name", "--")]
    public void Format_DoesNotTruncateShortLabelsOrValues(string label, string value)
    {
        TitleParameters parameters = new("Verdana", 12, "bold", false, true, "middle", "#ffffff");
        TelemetryTitleFormatter.Format(label, value, parameters).Should().Be($"{label}\n{value}");
    }

    [Fact]
    public void Format_WrapsLongValuesRatherThanTruncatingThem()
    {
        string title = TelemetryTitleFormatter.Format("Speed", "1234567890", text => text.Length, 6, 3);

        title.Should().Be("Speed\n123456\n7890");
    }

    [Fact]
    public void Format_UsesAllLinesWhenOnlyOneTextPartIsVisible()
    {
        TelemetryTitleFormatter.Format("", "123456789012345", text => text.Length, 6, 3)
            .Should().Be("123456\n789012\n345");
        TelemetryTitleFormatter.Format("123456789012345", "", text => text.Length, 6, 3)
            .Should().Be("123456\n789012\n345");
        TelemetryTitleFormatter.Format("", "", text => text.Length, 6, 3).Should().BeEmpty();
    }

    [Fact]
    public void Format_WrapsVehicleIdentifiersAtUnderscores()
    {
        TitleParameters parameters = new("Verdana", 12, "bold", false, true, "middle", "#ffffff");

        TelemetryTitleFormatter.Format("Vehicle", "ANVL_Liberator", parameters)
            .Should().Be("Vehicle\nANVL_\nLiberator");
    }

    [Fact]
    public void Format_WrapsLargeNumbersAtGroupBoundariesWithoutLosingDigits()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            string title = TelemetryTitleFormatter.Format("aUEC", "15.001.986", text => text.Length, 7, 3);

            title.Should().Be("aUEC\n15.001.\n986");
            TitleParameters parameters = new("Verdana", 12, "bold", false, true, "middle", "#ffffff");
            TelemetryTitleFormatter.Format("aUEC", "15.001.986", parameters)
                .Should().Be("aUEC\n15.001.\n986");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Format_PreservesDecimalSeparatorWhenWrappingGroupedValues()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            TelemetryTitleFormatter.Format("Value", "1,234,567.89", text => text.Length, 6, 4)
                .Should().Be("Value\n1,234,\n567.89");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
