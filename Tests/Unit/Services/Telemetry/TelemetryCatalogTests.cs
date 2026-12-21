using System.Globalization;
using FluentAssertions;
using Moq;
using ROBdk97.ScLocalTelemetry;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Models;
using ROBdk97.ScLocalTelemetry.Streaming;
using SCStreamDeck.Services.Telemetry;
using TelemetrySnapshot = SCStreamDeck.Services.Telemetry.TelemetrySnapshot;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryCatalogTests
{
    [Fact]
    public void MasterModeIsAToggleRatherThanADirectionalCycle()
    {
        var field = TelemetryCatalog.FindField("field:vehicle.state.master_mode.mode");
        field.Should().NotBeNull();
        field!.Toggle.Should().NotBeNull();
        field.Toggle!.OnAction.Should().Be("v_master_mode_set_nav");
        field.Toggle.OffAction.Should().Be("v_master_mode_set_scm");
        field.CycleForward.Should().BeNull();
        field.CycleBackward.Should().BeNull();
    }

    [Fact]
    public void SchemaFieldsAddFormattedAndDerivedReadingsWithoutReplacingSavedModelPaths()
    {
        TelemetryCatalog.Stats.Should().Contain(option => option.Value == "field:vehicle.state.health");
        TelemetryCatalog.Stats.Should().Contain(option => option.Value == "field:derived.weapons.ready");
        TelemetryCatalog.Stats.Should().Contain(option => option.Value == "Vehicle.Flight.Instruments.Speed");
        TelemetrySnapshot snapshot = new(null, null, null)
        {
            Fields = new Dictionary<string, object?>
            {
                ["vehicle.state.health"] = 0.75f,
                ["actor.vitals.heart_rate"] = 90f,
                ["derived.weapons.ready"] = 2,
                ["vehicle.state.master_mode.mode"] = 999
            }
        };

        TelemetryCatalog.GetStat("field:vehicle.state.health", snapshot).Should().Be("75%");
        TelemetryCatalog.GetStat("field:actor.vitals.heart_rate", snapshot).Should().Be("90.0 BPM");
        TelemetryCatalog.GetStat("field:derived.weapons.ready", snapshot).Should().Be("2");
        TelemetryCatalog.GetStat("field:vehicle.state.master_mode.mode", snapshot).Should().Be("Unknown (999)");
        TelemetryCatalog.GetStat("field:actor.state.operator_mode", snapshot).Should().Be("--");
    }

    [Fact]
    public void ProgressUsesRealGaugeRangesOrRatiosRatherThanInventedStatLimits()
    {
        TelemetrySnapshot snapshot = new(null, new ActorTelemetry(
            new ActorVitals(new Gauge(50, 100), null, null, null, null, 0, 0, 0, 0), null, null), null)
        {
            Fields = new Dictionary<string, object?>
            {
                ["vehicle.state.health"] = 0.75f,
                ["actor.vitals.health"] = new Gauge(50, 200),
                ["actor.vitals.heart_rate"] = 90f
            }
        };

        TelemetryCatalog.GetStatFraction("field:vehicle.state.health", snapshot).Should().Be(0.75);
        TelemetryCatalog.GetStatFraction("field:actor.vitals.health", snapshot).Should().Be(0.25);
        TelemetryCatalog.GetStatFraction("Actor.Vitals.Health.Fraction", snapshot).Should().Be(0.5);
        TelemetryCatalog.GetStatFraction("Actor.Vitals.Health.Current", snapshot).Should().Be(0.5);
        TelemetryCatalog.GetStatFraction("Actor.Vitals.Health.Max", snapshot).Should().BeNull();
        TelemetryCatalog.GetStatFraction("field:actor.vitals.heart_rate", snapshot).Should().BeNull();
        TelemetryCatalog.GetStatFraction("field:actor.vitals.health", TelemetrySnapshot.Empty).Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    public void GaugeWithoutFinitePositiveMaximumHasNoProgressBar(float maximum)
    {
        TelemetrySnapshot snapshot = new(null, new ActorTelemetry(
            new ActorVitals(new Gauge(50, maximum), null, null, null, null, 0, 0, 0, 0), null, null), null)
        {
            Fields = new Dictionary<string, object?> { ["actor.vitals.health"] = new Gauge(50, maximum) }
        };

        TelemetryCatalog.GetStatFraction("field:actor.vitals.health", snapshot).Should().BeNull();
        TelemetryCatalog.GetStatFraction("Actor.Vitals.Health.Current", snapshot).Should().BeNull();
        TelemetryCatalog.GetStatFraction("Actor.Vitals.Health.Fraction", snapshot).Should().BeNull();
    }

    [Fact]
    public void ContractDetailsRemainUnavailableUntilTheirReportedRevisionArrives()
    {
        ContractTelemetry details = new("id", "Previous contract", "giver", null, 0, 1, null);
        TrackedContractTelemetry tracked = new(2, details) { DetailsRevision = 1 };
        TelemetrySnapshot pending = new(null, new ActorTelemetry(null,
            new ActorStatus(default, default, "", 0) { TrackedContract = tracked }, null), null);

        TelemetryCatalog.GetStat("Actor.State.TrackedContract.Details.Title", pending).Should().Be("--");
        TelemetryCatalog.GetStat("field:actor.state.tracked_contract.details.title", pending).Should().Be("--");
        TelemetryCatalog.GetStat("field:actor.state.tracked_contract.revision", pending).Should().Be("2");

        TelemetrySnapshot current = pending with
        {
            Actor = pending.Actor! with
            {
                State = pending.Actor!.State! with { TrackedContract = tracked with { DetailsRevision = 2 } }
            }
        };
        TelemetryCatalog.GetStat("Actor.State.TrackedContract.Details.Title", current).Should().Be("Previous contract");
        TelemetryCatalog.GetStat("field:actor.state.tracked_contract.details.title", current).Should().Be("Previous contract");
    }

    [Fact]
    public void StatsAreDiscoveredFromTelemetryModels()
    {
        TelemetryCatalog.Stats.Should().Contain(option => option.Value == "Vehicle.Flight.Instruments.Speed");
        TelemetryCatalog.Stats.Should().Contain(option => option.Value == "Actor.Vitals.Health.Current");
        TelemetryCatalog.Stats.Should().Contain(option => option.Value == "Weapons.PresetName");
        TelemetryCatalog.Stats.Should().NotContain(option => option.Value == "Weapons.Weapons");
    }

    [Theory]
    [InlineData("Vehicle.Flight.Instruments.Speed", "Speed")]
    [InlineData("Actor.Vitals.Health.Current", "Health")]
    [InlineData("Actor.Vitals.Health.Max", "Health Max")]
    [InlineData("Vehicle.Name", "Vehicle")]
    [InlineData("Vehicle.Shields.Level", "Shields")]
    [InlineData("Actor.State.UecBalance", "aUEC")]
    [InlineData("field:game.debug.server.fps", "Server FPS")]
    [InlineData("field:actor.state.location.jurisdiction.display_name", "Jurisdiction")]
    [InlineData("field:derived.location.jurisdiction", "Jurisdiction")]
    [InlineData("field:derived.location.system", "Star System")]
    [InlineData("field:derived.weapons.ready", "Ready Weapons")]
    [InlineData("field:actor.state.tracked_contract.details.title", "Contract")]
    [InlineData("field:actor.state.tracked_contract.details.current_objective.text", "Objective")]
    [InlineData("field:actor.state.tracked_contract.details.giver_name", "Giver")]
    [InlineData("Actor.State.TrackedContract.Details.Title", "Contract")]
    [InlineData("Actor.State.TrackedContract.Details.CurrentObjective", "Objective")]
    [InlineData("field:game.debug.fps", "FPS")]
    public void StatLabelsUseTheRelevantNameInsteadOfTheWholePath(string key, string expected)
    {
        TelemetryOption option = TelemetryCatalog.Stats.Single(item => item.Value == key);
        TelemetryCatalog.GetDisplayLabel(option, false).Should().Be(expected);
    }

    [Theory]
    [InlineData("State / Organization / Display Name", "Organization")]
    [InlineData("State / Message / Text", "Message")]
    [InlineData("State / Tracked Delivery / Details / Title", "Delivery")]
    [InlineData("Flight / Master Mode / Mode", "Master Mode")]
    [InlineData("State / Target / Id", "Target ID")]
    [InlineData("State / Preset Name", "Preset")]
    [InlineData("Debug / Client / Fps", "Client FPS")]
    public void GenericLabelsWorkWithoutAnyKnownFieldIdentifier(string path, string expected)
    {
        TelemetryOption option = new("future-field", path, "Fields / Actor");

        TelemetryCatalog.GetDisplayLabel(option, false).Should().Be(expected);
        TelemetryCatalog.GetDisplayLabel(option, true).Should().Be(path);
    }

    [Fact]
    public void LargeIntegerValuesKeepEveryDigitWithLocalizedGrouping()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            ActorTelemetry actor = new(null, new ActorStatus(default, default, "", 15001986), null);
            TelemetrySnapshot snapshot = new(null, actor, null);

            TelemetryCatalog.GetStat("Actor.State.UecBalance", snapshot).Should().Be("15.001.986");
        }

        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void SmallNonzeroValuesRemainVisibleWithLocalizedDecimals()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            ActorTelemetry actor = new(null, null, new ActorEnvironment(20, 0.004f, true));

            TelemetryCatalog.GetStat("Actor.Environment.AmbientRadiationRate", new(null, actor, null))
                .Should().Be("0,004");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void ToggleOptionsComeFromLibraryCatalog()
    {
        TelemetryCatalog.Toggles.Where(option => !option.Value.StartsWith("field:", StringComparison.Ordinal))
            .Select(option => (option.Value, option.Text, option.Group))
            .Should().Equal(GameToggles.Known.Select(toggle => (toggle.Id, toggle.Name, toggle.Category)));
    }

    [Theory]
    [InlineData("mastermode", "NAV", "SCM")]
    [InlineData("lagpips", "Lag", "Lead")]
    [InlineData("singlepips", "Single", "Combined")]
    [InlineData("doors", "Open", "Closed")]
    [InlineData("lights", "On", "Off")]
    public void ToggleStateLabelsDescribeBothReportedStates(string key, string onLabel, string offLabel)
    {
        TelemetryCatalog.GetToggleStateLabel(key, true).Should().Be(onLabel);
        TelemetryCatalog.GetToggleStateLabel(key, false).Should().Be(offLabel);
    }

    [Theory]
    [InlineData("mastermode", null)]
    [InlineData("invalid", true)]
    [InlineData("invalid", false)]
    [InlineData(null, true)]
    public void MissingToggleOrUnknownStateHasNoModeLabel(string? key, bool? state)
    {
        TelemetryCatalog.GetToggleStateLabel(key, state).Should().Be("--");
    }

    [Fact]
    public void WeaponTogglesUseTheWeaponsSection()
    {
        WeaponSettings settings = new(false, false, false, false, false, false, false, true);
        WeaponsTelemetry weapons = new(
            settings,
            0,
            "",
            ValueList<Weapon>.Empty,
            ValueList<Countermeasure>.Empty);
        TelemetrySnapshot snapshot = new(null, null, null, weapons);

        TelemetryCatalog.GetToggle("gimbalslocked", snapshot).Should().BeTrue();
    }

    [Fact]
    public void PartialFramesPreserveSectionsAndLeavingSeatClearsVehicle()
    {
        VehicleTelemetry vehicle = Vehicle(lights: true);
        ActorTelemetry actor = new(new ActorVitals(new Gauge(50, 100), null, null, null, null, 0, 0, 0, 0), null, null);
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty.Apply(Frame(vehicle: vehicle));

        snapshot = snapshot.Apply(Frame(actor: actor));
        snapshot.Vehicle.Should().Be(vehicle);
        TelemetryCatalog.GetStat("Actor.Vitals.Health.Current", snapshot).Should().Be("50");
        snapshot = snapshot.Apply(Frame(events: [GameEventType.ActorLeaveSeat]));
        snapshot.Vehicle.Should().BeNull();
        snapshot.Actor.Should().Be(actor);
        TelemetryCatalog.GetToggle("lights", snapshot).Should().BeNull();
        TelemetryCatalog.GetStat("Vehicle.Flight.Instruments.Speed", snapshot).Should().Be("--");
    }

    [Fact]
    public void UnknownAndMovingStatesAreNotTreatedAsOff()
    {
        VehicleTelemetry vehicle = Vehicle(lights: true) with
        {
            Flight = new FlightTelemetry(false, DeploymentState.Deploying, null, null, null, null),
            Doors = new DoorStatus(DoorOpenState.Unknown, DoorLockState.Unknown)
        };
        TelemetrySnapshot snapshot = new(vehicle, null, null);

        TelemetryCatalog.GetToggle("lights", snapshot).Should().BeTrue();
        TelemetryCatalog.GetToggle("gear", snapshot).Should().BeNull();
        TelemetryCatalog.GetToggle("doors", snapshot).Should().BeNull();
        TelemetryCatalog.GetToggle("mastermode", snapshot).Should().BeNull();
    }

    [Fact]
    public async Task SetToggleUsesExplicitActionWithoutRetrying()
    {
        Mock<ITelemetryClient> client = new();
        client.Setup(c => c.TriggerActionAsync(GameActions.LightsController.LightsOff, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult(ActionStatus.Ok, ""));

        ActionResult result = await TelemetryCatalog.SetToggle(client.Object, "lights", false, CancellationToken.None)!;

        result.IsSuccess.Should().BeTrue();
        client.Verify(c => c.TriggerActionAsync(GameActions.LightsController.LightsOff, null, It.IsAny<CancellationToken>()), Times.Once);
        TelemetryCatalog.SetToggle(client.Object, "invalid", true, CancellationToken.None).Should().BeNull();
    }

    [Fact]
    public void DeathClearsPreviouslyReportedActorAndVehicle()
    {
        TelemetrySnapshot snapshot = new(Vehicle(true), new ActorTelemetry(null, null, null), null);
        snapshot = snapshot.Apply(Frame(events: [GameEventType.ActorDead]));
        snapshot.Should().Be(TelemetrySnapshot.Empty);
    }

    [Fact]
    public void DisconnectClearsCachedValuesBeforeReconnecting()
    {
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty.Apply(
            new TelemetryStreamEvent(TelemetryStreamEventKind.Frame, Frame(vehicle: Vehicle(true))));
        TelemetryCatalog.GetToggle("lights", snapshot).Should().BeTrue();

        snapshot = snapshot.Apply(new TelemetryStreamEvent(TelemetryStreamEventKind.Disconnected));
        TelemetryCatalog.GetToggle("lights", snapshot).Should().BeNull();
        snapshot.Apply(new TelemetryStreamEvent(TelemetryStreamEventKind.Connected)).Should().Be(TelemetrySnapshot.Empty);
    }

    private static VehicleTelemetry Vehicle(bool lights) =>
        new("Test ship", "", "", VehicleType.Spaceship, lights, null, null, null, null, null, 0, null);

    private static TelemetryFrame Frame(
        VehicleTelemetry? vehicle = null,
        ActorTelemetry? actor = null,
        GameEventType[]? events = null) =>
        new(DateTimeOffset.UtcNow, vehicle, null, new ValueList<GameEventType>(events ?? []), actor, null, null);
}
