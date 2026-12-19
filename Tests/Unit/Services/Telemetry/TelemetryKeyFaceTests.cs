using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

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
}
