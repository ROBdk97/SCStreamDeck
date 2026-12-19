using System.Globalization;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryFieldDisplayTests
{
    private const string Health = "field:vehicle.state.health";

    [Theory]
    [InlineData("""{"field":[]}""")]
    [InlineData("""{"field":{}}""")]
    [InlineData("""{"field":"field:vehicle.state.health","direction":[],"precision":2.5,"multiplier":"NaN"}""")]
    public void MalformedProfileOverridesFallBackWithoutBreakingTheAction(string json)
    {
        TelemetryFieldDisplayOptions.From(JObject.Parse(json), Health)
            .Should().Be(TelemetryFieldDisplayOptions.Default);
        TelemetryDisplaySettings.From(JObject.Parse("""{"selection":[]}""")).Selection.Should().BeNull();
    }

    [Fact]
    public void FormattingAndSeverityShareTheSameDisplayedUnits()
    {
        TelemetryDisplaySettings settings = TelemetryDisplaySettings.From(JObject.Parse("""
            {"selection":"field:vehicle.state.health","fieldDisplay":{
              "field":"field:vehicle.state.health","precision":1,"direction":"low","warning":30,"danger":15,"critical":5}}
            """));
        TelemetrySnapshot snapshot = Snapshot(0.25f);

        TelemetryCatalog.GetStat(Health, snapshot, settings.FieldDisplay).Should().Be("25.0%");
        TelemetryCatalog.GetStatSeverity(Health, snapshot, settings.FieldDisplay).Should().Be(TelemetrySeverity.Warning);
        TelemetryCatalog.GetStatSeverity(Health, Snapshot(0.1f), settings.FieldDisplay).Should().Be(TelemetrySeverity.Danger);
        TelemetryCatalog.GetStatSeverity(Health, Snapshot(0.01f), settings.FieldDisplay).Should().Be(TelemetrySeverity.Critical);
        TelemetryCatalog.GetStatSeverity(Health, TelemetrySnapshot.Empty, settings.FieldDisplay).Should().Be(TelemetrySeverity.Unavailable);
    }

    [Fact]
    public void TouchKeepsUnitsWhileCompactKeysUseTheSdkCompactSurface()
    {
        const string key = "field:actor.vitals.heart_rate";
        TelemetryFieldDisplayOptions options = TelemetryFieldDisplayOptions.From(JObject.Parse("""
            {"field":"field:actor.vitals.heart_rate","precision":0,"multiplier":2,"unit":"beats","direction":"high","warning":150}
            """), key);
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?> { ["actor.vitals.heart_rate"] = 90f }
        };

        TelemetryCatalog.GetStat(key, snapshot, options, TelemetryDisplaySurface.Touch).Should().Be("180 beats");
        TelemetryCatalog.GetStat(key, snapshot, options, TelemetryDisplaySurface.Compact).Should().Be("180");
        TelemetryCatalog.GetStatSeverity(key, snapshot, options).Should().Be(TelemetrySeverity.Warning);
    }

    [Fact]
    public void InvalidOrOtherFieldOverridesCannotChangeTheSelectedReading()
    {
        TelemetryFieldDisplayOptions.From(JObject.Parse("""{"field":"other","multiplier":0}"""), Health)
            .Should().Be(TelemetryFieldDisplayOptions.Default);
        TelemetryFieldDisplayOptions invalid = TelemetryFieldDisplayOptions.From(JObject.Parse("""
            {"field":"field:vehicle.state.health","precision":-1,"multiplier":"bad","unit":[],"numberFormat":"99",
             "direction":"low","warning":5,"critical":50}
            """), Health);

        invalid.Should().Be(TelemetryFieldDisplayOptions.Default);
        TelemetryCatalog.GetStat(Health, Snapshot(0.5f), invalid).Should().Be("50%");
    }

    [Fact]
    public void JsonNumericSettingsAreIndependentOfTheWindowsDecimalSeparator()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            TelemetryFieldDisplayOptions options = TelemetryFieldDisplayOptions.From(
                JObject.Parse("""{"field":"field:vehicle.state.health","multiplier":3.6}"""), Health);
            options.Multiplier.Should().Be(3.6);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void WarningColorsCanBeDisabledAndMissingDataDoesNotBecomeARealZero()
    {
        TelemetryFieldDisplayOptions options = new() { WarningColors = false, Limits = new(80, 50, 20) };
        TelemetryCatalog.GetStatSeverity(Health, Snapshot(0.01f), options).Should().Be(TelemetrySeverity.Normal);
        TelemetryCatalog.GetStat(Health, Snapshot(float.NaN), options).Should().Be("--");
        TelemetryKeyFace.Create(false, null, "--", null).ToSvg()
            .Should().NotBe(TelemetryKeyFace.Create(false, null, "0%", 0).ToSvg());
    }

    private static TelemetrySnapshot Snapshot(float health) => TelemetrySnapshot.Empty with
    {
        Fields = new Dictionary<string, object?> { ["vehicle.state.health"] = health }
    };
}
