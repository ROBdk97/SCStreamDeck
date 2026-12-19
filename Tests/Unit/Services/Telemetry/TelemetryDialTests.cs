using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Models;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryDialTests
{
    [Theory]
    [InlineData(0, -1, 4, 3)]
    [InlineData(3, 1, 4, 0)]
    [InlineData(0, int.MinValue, 3, 1)]
    [InlineData(int.MaxValue, int.MaxValue, 3, 2)]
    public void DisplayNavigationWrapsSafelyEvenForLargeOrNegativeTicks(int index, int ticks, int count, int expected)
    {
        TelemetryDialSettings.Move(index, ticks, count).Should().Be(expected);
    }

    [Fact]
    public void DialRestoresValidOrderedPagesWithoutEnablingGameActions()
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(JObject.Parse("""
            {"pages":["field:vehicle.state.health","invalid","field:vehicle.state.health","Actor.Vitals.HeartRate"],"allowActions":"true"}
            """));

        settings.Pages.Should().Equal("field:vehicle.state.health", "Actor.Vitals.HeartRate");
        settings.AllowActions.Should().BeFalse();
        TelemetryDialSettings.From(null).Pages.Should().ContainSingle();
    }

    [Fact]
    public void DialShowsTouchUnitsGaugeDetailsAndTheActivePage()
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(JObject.Parse("""
            {"pages":["field:actor.vitals.health","field:actor.vitals.heart_rate"]}
            """));
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?>
            {
                ["actor.vitals.health"] = new Gauge(50, 100),
                ["actor.vitals.heart_rate"] = 90f
            }
        };

        TelemetryDialDisplay overview = TelemetryDialDisplay.Create(settings, snapshot, 0, false);
        TelemetryDialDisplay details = TelemetryDialDisplay.Create(settings, snapshot, 0, true);
        TelemetryDialDisplay next = TelemetryDialDisplay.Create(settings, snapshot, 1, false);

        overview.Value.Should().Be("50.0");
        overview.Face.Percent.Should().Be(50);
        details.Value.Should().Be("50.0 / 100.0");
        next.Value.Should().Be("90.0 BPM");
        next.Caption.Should().Contain("2 / 2");
        next.Caption.Should().EndWith("Actor / Vitals");
        TelemetryDialDisplay.Create(settings, snapshot, 1, true).Caption.Should().EndWith("BPM");
        next.ToFeedback()["value"]!["value"]!.Value<string>().Should().Be("90.0 BPM");
        next.ToFeedback()["value"]!["enabled"]!.Value<bool>().Should().BeTrue();
        next.ToFeedback()["background"]!.Value<string>().Should().StartWith("data:image/svg+xml;base64,");
    }

    [Fact]
    public void ScaleAndWarningOverridesCannotLeakIntoOtherDialPages()
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(JObject.Parse("""
            {"selection":"field:vehicle.state.health",
             "pages":["field:vehicle.state.health","field:actor.vitals.heart_rate"],
             "fieldDisplay":{"field":"field:vehicle.state.health","multiplier":1,"unit":"raw","direction":"low","critical":1}}
            """));
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?>
            {
                ["vehicle.state.health"] = 0.25f,
                ["actor.vitals.heart_rate"] = 90f
            }
        };

        TelemetryDialDisplay health = TelemetryDialDisplay.Create(settings, snapshot, 0, false);
        TelemetryDialDisplay heartRate = TelemetryDialDisplay.Create(settings, snapshot, 1, false);

        health.Value.Should().EndWith(" raw");
        health.Face.Severity.Should().Be(ROBdk97.ScLocalTelemetry.Fields.TelemetrySeverity.Critical);
        heartRate.Value.Should().Be("90.0 BPM");
        heartRate.Face.Severity.Should().Be(ROBdk97.ScLocalTelemetry.Fields.TelemetrySeverity.Normal);
        heartRate.Face.Accent.Should().NotBe(health.Face.Accent);
        TelemetryDialDisplay.Create(settings, snapshot, 0, true).Caption.Should().EndWith("raw");
    }

    [Fact]
    public void DisplayOnlyChangesStillUpdateTheRenderedDial()
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(
            JObject.Parse("""{"pages":["field:actor.vitals.heart_rate"]}"""));
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?> { ["actor.vitals.heart_rate"] = 90f }
        };

        TelemetryDialDisplay.Create(settings, snapshot, 0, true)
            .Should().NotBe(TelemetryDialDisplay.Create(settings, snapshot, 0, false));
        TelemetryDialDisplay.Create(settings, TelemetrySnapshot.Empty, 0, false).Value.Should().Be("--");
    }

    [Fact]
    public void ContractPagesShowReadableLabelsWrappedTextAndUsefulContext()
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(JObject.Parse("""
            {"pages":["field:actor.state.tracked_contract.details.title",
                      "field:actor.state.tracked_contract.details.current_objective.text"]}
            """));
        ContractTelemetry contract = new("id", "Deliver <medical> supplies & equipment", "Covalex",
            "Deliver the medical supplies to the orbital station and return to the depot.", 1, 3, null);
        TelemetrySnapshot snapshot = ContractSnapshot(new(1, contract));

        TelemetryDialDisplay title = TelemetryDialDisplay.Create(settings, snapshot, 0, false);
        TelemetryDialDisplay objective = TelemetryDialDisplay.Create(settings, snapshot, 1, false);
        TelemetryDialDisplay details = TelemetryDialDisplay.Create(settings, snapshot, 1, true);

        title.Label.Should().Be("Contract");
        title.Value.Should().Be(contract.Title);
        title.Caption.Should().Be("< 1 / 2 >  1 / 3 objectives");
        objective.Label.Should().Be("Objective");
        objective.Value.Should().Be(contract.CurrentObjective);
        details.Caption.Should().Be("< 2 / 2 >  Covalex");
        title.MaxTextLines.Should().Be(2);
        details.MaxTextLines.Should().Be(3);
        TelemetryDialDisplay.Create(settings, snapshot, 0, false).Should().Be(title);

        JObject feedback = title.ToFeedback();
        feedback["value"]!["enabled"]!.Value<bool>().Should().BeFalse();
        string[] lines = ReadText(title);
        lines.Length.Should().BeInRange(1, 2);
        string.Join(" ", lines).Should().Be(contract.Title);

        string[] detailedLines = ReadText(details);
        detailedLines.Should().HaveCount(3);
        string.Join(" ", detailedLines).Should().Be(contract.CurrentObjective);
    }

    [Theory]
    [InlineData(-1, "Contract unavailable")]
    [InlineData(-2, "No tracked contract")]
    [InlineData(0, "No tracked contract")]
    [InlineData(2, "Loading contract")]
    public void ContractCaptionsDistinguishMissingEmptyAndPendingDetailsWithoutLeakingStaleData(int revision, string expected)
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(JObject.Parse("""
            {"pages":["field:actor.state.tracked_contract.details.title"]}
            """));
        TrackedContractTelemetry? tracked = revision < 0 ? null : new((uint)revision,
            new("old", "Previous contract", "Previous giver", null, 6, 9, null))
        { DetailsRevision = 1 };
        TelemetrySnapshot snapshot = revision == -1 ? TelemetrySnapshot.Empty : ContractSnapshot(tracked);
        TelemetryDialDisplay display = TelemetryDialDisplay.Create(settings, snapshot, 0, true);

        display.Caption.Should().Be("< 1 / 1 >  " + expected);
        display.Value.Should().Be("--");
        display.Face.Available.Should().BeFalse();
    }

    [Theory]
    [InlineData("field:weapons.preset_name", "Preset")]
    [InlineData("field:actor.state.location.jurisdiction.display_name", "Jurisdiction")]
    [InlineData("Actor.State.SeatName", "Seat")]
    public void AnyLongTextReadingWrapsUsingItsMetadataRatherThanItsControlName(string selection, string label)
    {
        const string reading = "Port Tressler cargo operations and logistics terminal";
        TelemetryDialSettings settings = TelemetryDialSettings.From(
            new JObject { ["pages"] = new JArray(selection) });
        TelemetrySnapshot snapshot = new(null, new ActorTelemetry(null,
            new ActorStatus(default, default, reading, 0), null), null)
        {
            Fields = new Dictionary<string, object?>
            {
                ["weapons.preset_name"] = reading,
                ["actor.state.location.jurisdiction.display_name"] = reading
            }
        };

        TelemetryDialDisplay overview = TelemetryDialDisplay.Create(settings, snapshot, 0, false);
        TelemetryDialDisplay details = TelemetryDialDisplay.Create(settings, snapshot, 0, true);

        overview.Label.Should().Be(label);
        overview.Value.Should().Be(reading);
        overview.MaxTextLines.Should().Be(2);
        details.MaxTextLines.Should().Be(3);
        overview.ToFeedback()["value"]!["enabled"]!.Value<bool>().Should().BeFalse();
        ReadText(overview).Should().HaveCount(2);
        string.Join(" ", ReadText(overview)).Should().StartWith("Port Tressler").And.EndWith("\u2026");
        string.Join(" ", ReadText(details)).Should().Be(reading);
        overview.Caption.Should().NotContain("Fields").And.NotContain("Text");
        details.Caption.Should().Be(overview.Caption);
    }

    [Fact]
    public void ShortTextAndNumericReadingsStayLargeWhileBothSchemaAndLegacyEnumsCanWrap()
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(JObject.Parse("""
            {"pages":["field:weapons.preset_name","field:vehicle.state.master_mode.mode",
                      "Actor.State.OperatorMode","field:actor.vitals.heart_rate"]}
            """));
        TelemetrySnapshot snapshot = new(null, new ActorTelemetry(null,
            new ActorStatus(default, default, "", 0) { OperatorMode = (OperatorMode)1 }, null), null)
        {
            Fields = new Dictionary<string, object?>
            {
                ["weapons.preset_name"] = "Solo",
                ["vehicle.state.master_mode.mode"] = 1,
                ["actor.vitals.heart_rate"] = 90f
            }
        };

        TelemetryDialDisplay text = TelemetryDialDisplay.Create(settings, snapshot, 0, false);
        text.ToFeedback()["value"]!["enabled"]!.Value<bool>().Should().BeTrue();
        text.ToFeedback()["value"]!["font"]!["size"]!.Value<int>().Should().Be(30);
        ReadText(text).Should().BeEmpty();
        TelemetryDialDisplay.Create(settings, snapshot, 1, false).MaxTextLines.Should().Be(2);
        TelemetryDialDisplay.Create(settings, snapshot, 2, false).MaxTextLines.Should().Be(2);
        TelemetryDialDisplay number = TelemetryDialDisplay.Create(settings, snapshot, 3, false);
        number.MaxTextLines.Should().Be(0);
        number.Value.Should().Be("90.0 BPM");
        number.ToFeedback()["value"]!["enabled"]!.Value<bool>().Should().BeTrue();
    }

    [Theory]
    [InlineData("field:weapons.preset_name")]
    [InlineData("Actor.State.SeatName")]
    [InlineData("field:actor.vitals.heart_rate")]
    public void AllMissingReadingsHaveAnUnavailableCaption(string selection)
    {
        TelemetryDialSettings settings = TelemetryDialSettings.From(
            new JObject { ["pages"] = new JArray(selection) });

        TelemetryDialDisplay display = TelemetryDialDisplay.Create(settings, TelemetrySnapshot.Empty, 0, false);

        display.Caption.Should().Be("< 1 / 1 >  Unavailable");
        display.Value.Should().Be("--");
        display.Face.Available.Should().BeFalse();
        display.MaxTextLines.Should().Be(0);
    }

    private static string[] ReadText(TelemetryDialDisplay display)
    {
        string background = display.ToFeedback()["background"]!.Value<string>()!;
        XDocument svg = XDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(background.Split(',')[1])));
        return svg.Descendants(XName.Get("text", "http://www.w3.org/2000/svg"))
            .Select(element => element.Value).ToArray();
    }

    private static TelemetrySnapshot ContractSnapshot(TrackedContractTelemetry? tracked) =>
        new(null, new ActorTelemetry(null,
            new ActorStatus(default, default, "", 0) { TrackedContract = tracked }, null), null);
}
