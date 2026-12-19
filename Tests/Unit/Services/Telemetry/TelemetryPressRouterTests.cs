using FluentAssertions;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryPressRouterTests
{
    [Theory]
    [InlineData(ActivationMode.hold)]
    [InlineData(ActivationMode.delayed_hold)]
    [InlineData(ActivationMode.delayed_press)]
    [InlineData(ActivationMode.double_tap)]
    public async Task TimedBindingsKeepTheirActivationBehaviorEvenWhenTelemetrySupportsTheAction(ActivationMode mode)
    {
        TelemetryPressRouter router = new();
        KeybindingAction action = new() { ActionName = "supported_action", MapName = "ship", ActivationMode = mode };
        List<bool> bindingEvents = [];
        Task<bool> Telemetry() => throw new InvalidOperationException("The activation mode must be preserved.");
        Task<bool> Binding(bool pressed) { bindingEvents.Add(pressed); return Task.FromResult(true); }

        await router.ExecuteAsync(true, true, () => TelemetryPressRouter.SupportsOneShot(action), Telemetry, Binding);
        await router.ExecuteAsync(false, true, () => true, Telemetry, Binding);

        bindingEvents.Should().Equal(true, false);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public async Task UnavailableTelemetryFallsBackAndReleasesTheBindingAfterReconnection(bool? available)
    {
        TelemetryPressRouter router = new();
        List<bool> bindingEvents = [];
        int telemetryCalls = 0;
        Task<bool> Telemetry() { telemetryCalls++; return Task.FromResult(true); }
        Task<bool> Binding(bool pressed) { bindingEvents.Add(pressed); return Task.FromResult(true); }

        (await router.ExecuteAsync(true, true, () => available, Telemetry, Binding)).Should().BeTrue();
        available = true;
        (await router.ExecuteAsync(false, true, () => available, Telemetry, Binding)).Should().BeTrue();

        bindingEvents.Should().Equal(true, false);
        telemetryCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AttemptedTelemetryNeverFallsBackEvenIfItFailsOrDisconnects(bool success)
    {
        TelemetryPressRouter router = new();
        TaskCompletionSource<bool> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<bool> bindingEvents = [];
        int telemetryCalls = 0;
        Task<bool> Telemetry() { telemetryCalls++; return response.Task; }
        Task<bool> Binding(bool pressed) { bindingEvents.Add(pressed); return Task.FromResult(true); }

        Task<bool> press = router.ExecuteAsync(true, true, () => true, Telemetry, Binding);
        await router.ExecuteAsync(false, false, () => null, Telemetry, Binding);
        response.SetResult(success);

        (await press).Should().Be(success);
        bindingEvents.Should().BeEmpty();
        telemetryCalls.Should().Be(1);
    }

    [Fact]
    public async Task DisabledPreferenceKeepsKeybindingsEvenWhenEnabledBeforeRelease()
    {
        TelemetryPressRouter router = new();
        List<bool> bindingEvents = [];
        Task<bool> Telemetry() => throw new InvalidOperationException("Telemetry must not run.");
        Task<bool> Binding(bool pressed) { bindingEvents.Add(pressed); return Task.FromResult(true); }

        await router.ExecuteAsync(true, false, () => throw new InvalidOperationException("Discovery must not be queried."),
            Telemetry, Binding);
        await router.ExecuteAsync(true, true, () => true, Telemetry, Binding);
        await router.ExecuteAsync(false, true, () => true, Telemetry, Binding);

        bindingEvents.Should().Equal(true, false);
    }

    [Theory]
    [InlineData(ActivationMode.press)]
    [InlineData(ActivationMode.tap)]
    [InlineData(ActivationMode.tap_quicker)]
    public async Task NewPressReevaluatesAvailabilityAfterAFallback(ActivationMode mode)
    {
        TelemetryPressRouter router = new();
        KeybindingAction action = new() { ActionName = "supported_action", MapName = "ship", ActivationMode = mode };
        List<bool> bindingEvents = [];
        int telemetryCalls = 0;
        Task<bool> Telemetry() { telemetryCalls++; return Task.FromResult(true); }
        Task<bool> Binding(bool pressed) { bindingEvents.Add(pressed); return Task.FromResult(false); }

        (await router.ExecuteAsync(true, true, () => false, Telemetry, Binding)).Should().BeFalse();
        await router.ExecuteAsync(false, true, () => false, Telemetry, Binding);
        (await router.ExecuteAsync(true, true, () => TelemetryPressRouter.SupportsOneShot(action), Telemetry, Binding))
            .Should().BeTrue();
        await router.ExecuteAsync(false, true, () => true, Telemetry, Binding);

        bindingEvents.Should().Equal(true, false);
        telemetryCalls.Should().Be(1);
    }
}
