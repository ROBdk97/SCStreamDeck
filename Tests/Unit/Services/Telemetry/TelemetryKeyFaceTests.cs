using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryKeyFaceTests
{
    [Fact]
    public void UnknownToggleIsVisuallyDistinctFromBothKnownStatesWithoutEmbeddingTitleText()
    {
        TelemetryKeyFace on = TelemetryKeyFace.Create(true, true, "On", null);
        TelemetryKeyFace off = TelemetryKeyFace.Create(true, false, "Off", null);
        TelemetryKeyFace unknown = TelemetryKeyFace.Create(true, null, "--", null);

        on.ToSvg().Should().NotBe(off.ToSvg());
        unknown.ToSvg().Should().NotBe(on.ToSvg()).And.NotBe(off.ToSvg());
        XDocument.Parse(unknown.ToSvg()).Descendants().Should().NotContain(element => element.Name.LocalName == "text");
        unknown.Available.Should().BeFalse();
    }

    [Theory]
    [InlineData(-0.2, 0)]
    [InlineData(0d, 0)]
    [InlineData(0.75, 75)]
    [InlineData(1.2, 100)]
    [InlineData(double.NaN, null)]
    [InlineData(double.PositiveInfinity, null)]
    [InlineData(null, null)]
    public void StatBarsUseOnlyFiniteKnownFractionsAndStayInsideTheTrack(double? fraction, int? percent)
    {
        TelemetryKeyFace face = TelemetryKeyFace.Create(false, null, "75", fraction);
        face.Percent.Should().Be(percent);

        string uri = face.ToDataUrl();
        string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(uri["data:image/svg+xml;base64,".Length..]));
        XDocument.Parse(decoded).Root!.Name.LocalName.Should().Be("svg");
        decoded.Should().NotContain("NaN").And.NotContain("Infinity");
    }

    [Fact]
    public void MissingStatIsNotDrawnLikeARealZero()
    {
        TelemetryKeyFace missing = TelemetryKeyFace.Create(false, null, "--", null);
        TelemetryKeyFace zero = TelemetryKeyFace.Create(false, null, "0%", 0);

        missing.ToSvg().Should().NotBe(zero.ToSvg());
        missing.Available.Should().BeFalse();
        zero.Available.Should().BeTrue();
    }

    [Theory]
    [InlineData("automatic")]
    [InlineData("panel")]
    [InlineData("digital")]
    [InlineData("bar")]
    [InlineData("gauge")]
    public void LocalToggleStylesDistinguishStatesWithoutTelemetry(string designName)
    {
        InstrumentDesign design = InstrumentDesignParser.Read(designName);
        TelemetryKeyFace off = TelemetryKeyFace.Local(false, InstrumentPalette.Default, design);
        TelemetryKeyFace on = TelemetryKeyFace.Local(true, InstrumentPalette.Default, design);
        off.Available.Should().BeTrue();
        on.ToSvg().Should().NotBe(off.ToSvg());
        XDocument.Parse(on.ToSvg());
    }

    [Fact]
    public void GaugeUsesOnlyKnownFractionsAndLocalStyleHasNoSyntheticProgress()
    {
        TelemetryKeyFace gauge = TelemetryKeyFace.Create(false, null, "50", .5) with { Design = InstrumentDesign.Gauge };
        TelemetryKeyFace missing = TelemetryKeyFace.Create(false, null, "--", null) with { Design = InstrumentDesign.Gauge };
        TelemetryKeyFace local = TelemetryKeyFace.Local(null, InstrumentPalette.Default, InstrumentDesign.Gauge);
        gauge.ToSvg().Should().Contain("stroke-dasharray=\"63 126\"");
        missing.ToSvg().Should().NotContain("63 126");
        local.ToSvg().Should().NotContain("pathLength=\"126\"");
        local.Available.Should().BeTrue();
    }

    [Fact]
    public void InstrumentDesignDefaultsAndInvalidSettingsAreSafe()
    {
        TelemetryDisplaySettings.From(null).InstrumentDesign.Should().Be(InstrumentDesign.Automatic);
        TelemetryDisplaySettings.From(JObject.Parse("""{"instrumentDesign":{}}""")).InstrumentDesign
            .Should().Be(InstrumentDesign.Automatic);
        TelemetryDisplaySettings.From(JObject.Parse("""{"instrumentDesign":"gauge"}""")).InstrumentDesign
            .Should().Be(InstrumentDesign.Gauge);
    }
}
