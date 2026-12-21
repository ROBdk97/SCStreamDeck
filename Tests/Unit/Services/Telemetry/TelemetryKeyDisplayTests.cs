using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.ActionKeys;
using SCStreamDeck.ActionKeys.Settings;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryKeyDisplayTests
{
    [Fact]
    public void AdaptiveKeyDisplayIsOptInAndPreservesSavedSettings()
    {
        JObject saved = JObject.Parse("""
            {"function":"v2|flight|lights","selection":"field:vehicle.speed",
             "showLabel":false,"fieldDisplay":{"field":"field:vehicle.speed","precision":2},
             "telemetryDisplayEnabled":true}
            """);
        FunctionSettings settings = saved.ToObject<FunctionSettings>()!;
        settings.Function = "v2|flight|new";
        JObject persisted = JObject.FromObject(settings);

        AdaptiveKey.DisplayEnabled(null).Should().BeFalse();
        AdaptiveKey.DisplayEnabled(saved).Should().BeTrue();
        AdaptiveKey.ReadDisplaySettings(saved).InstrumentStyle.Should().BeFalse();
        AdaptiveKey.ReadDisplaySettings(JObject.Parse("""{"instrumentStyle":true}""")).InstrumentStyle.Should().BeTrue();
        persisted["selection"]!.Value<string>().Should().Be("field:vehicle.speed");
        persisted["fieldDisplay"]!["precision"]!.Value<int>().Should().Be(2);
        persisted["telemetryDisplayEnabled"]!.Value<bool>().Should().BeTrue();
    }

    [Fact]
    public void AdaptiveKeyPreservesDirectActionWhenNormalizingBinding()
    {
        JObject saved = JObject.Parse("""
            {"function":"old","directTelemetryAction":"emote_wave","directTelemetryShowLabel":false}
            """);
        FunctionSettings settings = saved.ToObject<FunctionSettings>()!;
        settings.Function = "normalized";
        JObject persisted = JObject.FromObject(settings);

        persisted["directTelemetryAction"]!.Value<string>().Should().Be("emote_wave");
        persisted["directTelemetryShowLabel"]!.Value<bool>().Should().BeFalse();
    }

    [Fact]
    public void Settings_DefaultToShowingBothTextParts()
    {
        TelemetryDisplaySettings.From(null).Should().Be(new TelemetryDisplaySettings(null, true, true));
        TelemetryDisplaySettings.From(JObject.Parse("""{"selection":"speed"}"""))
            .Should().Be(new TelemetryDisplaySettings("speed", true, true));
    }

    [Fact]
    public void Settings_ReadVisibilityIndependently()
    {
        TelemetryDisplaySettings.From(JObject.Parse("""{"selection":"speed","showLabel":false,"showValue":true}"""))
            .Should().Be(new TelemetryDisplaySettings("speed", false, true));
        TelemetryDisplaySettings.From(JObject.Parse("""{"showLabel":null,"showValue":"false"}"""))
            .Should().Be(new TelemetryDisplaySettings(null, true, true));
    }

    [Fact]
    public void InstrumentStyleCanBeDisabledWithoutChangingTextVisibility()
    {
        TelemetryDisplaySettings settings = TelemetryDisplaySettings.From(
            JObject.Parse("""{"selection":"lights","instrumentStyle":false,"showValue":false}"""));

        settings.Should().Be(new TelemetryDisplaySettings("lights", true, false) { InstrumentStyle = false });
        TelemetryKeyDisplay.Create(settings, new("lights", "Lights", "Vehicle"), true, true, "On", null)
            .Title.Should().Be("Lights");
    }

    [Theory]
    [InlineData(true, true, "Speed\n1500")]
    [InlineData(true, false, "Speed\n1500")]
    [InlineData(false, true, "1500")]
    [InlineData(false, false, "1500")]
    public void Stat_AlwaysShowsValueAndRespectsLabelVisibility(bool showLabel, bool showValue, string expected)
    {
        TelemetryDisplaySettings settings = new("speed", showLabel, showValue);
        TelemetryOption option = new("speed", "Speed", "Vehicle");

        TelemetryKeyDisplay display = TelemetryKeyDisplay.Create(settings, option, false, null, "1500", null);

        display.Title.Should().Be(expected);
        display.State.Should().BeNull();
        display.NeedsStateUpdate(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(true, true, "Lights\nON")]
    [InlineData(true, false, "Lights")]
    [InlineData(false, true, "ON")]
    [InlineData(false, false, "")]
    public void Toggle_RespectsVisibility(bool showLabel, bool showValue, string expected)
    {
        TelemetryDisplaySettings settings = new("lights", showLabel, showValue);
        TelemetryOption option = new("lights", "Lights", "Vehicle");

        TelemetryKeyDisplay display = TelemetryKeyDisplay.Create(settings, option, true, true, "ON", null);

        display.Title.Should().Be(expected);
        display.State.Should().Be(1);
    }

    [Fact]
    public void Toggle_UpdatesIconStateWhenTitleIsUnchanged()
    {
        TelemetryDisplaySettings settings = new("lights", false, false);
        TelemetryOption option = new("lights", "Lights", "Vehicle");
        TelemetryKeyDisplay off = TelemetryKeyDisplay.Create(settings, option, true, false, "OFF", null);
        TelemetryKeyDisplay on = TelemetryKeyDisplay.Create(settings, option, true, true, "ON", null);
        TelemetryKeyDisplay unavailable = TelemetryKeyDisplay.Create(settings, option, true, null, "--", null);

        off.Title.Should().BeEmpty();
        on.Title.Should().BeEmpty();
        unavailable.Title.Should().Be("--");
        off.NeedsStateUpdate(null).Should().BeTrue();
        on.NeedsStateUpdate(off).Should().BeTrue();
        unavailable.NeedsStateUpdate(on).Should().BeTrue();
        on.NeedsStateUpdate(on).Should().BeFalse();
    }

    [Fact]
    public void MissingStatSelection_ShowsUnavailableValueEvenIfPreviouslyHidden()
    {
        TelemetryKeyDisplay.Create(new(null, true, true), null, false, null, "--", null).Title.Should().Be("--");
        TelemetryKeyDisplay.Create(new(null, true, false), null, false, null, "--", null).Title.Should().Be("--");
    }
}
