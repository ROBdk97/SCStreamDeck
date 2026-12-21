using FluentAssertions;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryPressRouterTests
{
    [Fact]
    public async Task RunningSequenceBlocksOtherPressesWithoutBindingEventsAndAllowsTheNextGesture()
    {
        TelemetryPressRouter router = new();
        TelemetryRuleSequenceExecutor executor = new();
        TaskCompletionSource<bool> step = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<bool> bindings = [];
        Task<bool> SendBinding(bool pressed) { bindings.Add(pressed); return Task.FromResult(true); }
        TelemetryRuleSequence sequence = new([new("function", "first", 0)], true);
        Task<bool> first = router.PressAsync(new TelemetryPressSelection(null, "sequence", false),
            () => Task.FromResult(false), () => false,
            () => executor.ExecuteAsync(sequence, (_, _) => step.Task, CancellationToken.None),
            SendBinding, () => !executor.IsRunning);
        await router.ReleaseAsync();
        (await router.PressAsync(new TelemetryPressSelection("binding", null, false),
            () => Task.FromResult(false), () => false, () => Task.FromResult(false),
            SendBinding, () => !executor.IsRunning)).Should().BeFalse();
        await router.ReleaseAsync();
        bindings.Should().BeEmpty();
        step.SetResult(true);
        (await first).Should().BeTrue();
        (await router.PressAsync(new TelemetryPressSelection("binding", null, false),
            () => Task.FromResult(false), () => false, () => Task.FromResult(false),
            SendBinding, () => !executor.IsRunning)).Should().BeTrue();
        await router.ReleaseAsync();
        bindings.Should().Equal(true, false);
    }

    [Fact]
    public async Task RejectedBusyPressNeverSendsBindingDownOrUp()
    {
        TelemetryPressRouter router = new();
        List<bool> events = [];
        bool result = await router.PressAsync(new TelemetryPressSelection("binding", null, false),
            () => Task.FromResult(false), () => false, () => Task.FromResult(true),
            pressed => { events.Add(pressed); return Task.FromResult(true); }, () => false);
        result.Should().BeFalse();
        (await router.ReleaseAsync()).Should().BeTrue();
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task DirectActionDoesNotFallBackAndReleasesCorrectlyAfterSettingsChange()
    {
        TelemetryPressRouter router = new();
        int directCalls = 0;
        List<bool> bindingEvents = [];
        Task<bool> Direct() { directCalls++; return Task.FromResult(false); }
        Task<bool> Binding(bool pressed) { bindingEvents.Add(pressed); return Task.FromResult(true); }

        (await DirectPress(router, Direct, Binding)).Should().BeFalse();
        (await DirectPress(router, Direct, Binding)).Should().BeTrue();
        await router.ReleaseAsync();
        directCalls.Should().Be(1);
        bindingEvents.Should().BeEmpty();

        await Press(router, false, () => false, Direct, Binding);
        await DirectPress(router, Direct, Binding);
        await router.ReleaseAsync();
        bindingEvents.Should().Equal(true, false);
        directCalls.Should().Be(1);
    }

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

        await Press(router, true, () => TelemetryPressRouter.SupportsOneShot(action), Telemetry, Binding);
        await router.ReleaseAsync();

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

        (await Press(router, true, () => available, Telemetry, Binding)).Should().BeTrue();
        available = true;
        (await router.ReleaseAsync()).Should().BeTrue();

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

        Task<bool> press = Press(router, true, () => true, Telemetry, Binding);
        await router.ReleaseAsync();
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

        await Press(router, false, () => throw new InvalidOperationException("Discovery must not be queried."),
            Telemetry, Binding);
        await Press(router, true, () => true, Telemetry, Binding);
        await router.ReleaseAsync();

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

        (await Press(router, true, () => false, Telemetry, Binding)).Should().BeFalse();
        await router.ReleaseAsync();
        (await Press(router, true, () => TelemetryPressRouter.SupportsOneShot(action), Telemetry, Binding))
            .Should().BeTrue();
        await router.ReleaseAsync();

        bindingEvents.Should().Equal(true, false);
        telemetryCalls.Should().Be(1);
    }

    [Fact]
    public async Task ExplicitRuleFunctionOverridesDefaultDirectActionAndNeverConsultsTelemetryPreference()
    {
        TelemetryPressRouter router = new();
        TelemetryPressSelection selection = TelemetryPressRouter.Select(
            new TelemetryRulePressAction("function", "rule-function"), "default-function", "default-direct");
        List<string> events = [];
        Task<bool> Binding(bool pressed)
        {
            events.Add($"{selection.Function}:{pressed}");
            return Task.FromResult(true);
        }

        await router.PressAsync(selection,
            () => throw new InvalidOperationException("The global telemetry preference must not be queried."),
            () => throw new InvalidOperationException("Telemetry availability must not be queried."),
            () => throw new InvalidOperationException("A keyboard/mouse rule must not send telemetry."), Binding);
        await router.ReleaseAsync();

        events.Should().Equal("rule-function:True", "rule-function:False");
    }

    [Theory]
    [InlineData(false, "default-direct")]
    [InlineData(true, "rule-direct")]
    public async Task DefaultOrRuleDirectSelectionNeverFallsBackToBinding(bool useRule, string expectedAction)
    {
        TelemetryPressRouter router = new();
        TelemetryRulePressAction? rule = useRule ? new TelemetryRulePressAction("telemetry", "rule-direct") : null;
        TelemetryPressSelection selection = TelemetryPressRouter.Select(rule, "default-function", "default-direct");
        List<string?> sent = [];
        Task<bool> Send() { sent.Add(selection.DirectAction); return Task.FromResult(false); }

        (await router.PressAsync(selection,
            () => throw new InvalidOperationException("Direct actions do not use the preference."),
            () => throw new InvalidOperationException("Direct actions do not use availability for fallback."),
            Send, _ => throw new InvalidOperationException("Direct actions must not fall back."))).Should().BeFalse();
        await router.ReleaseAsync();
        sent.Should().Equal(expectedAction);
    }

    [Fact]
    public async Task DuplicatePressAndEarlyReleasePreserveSelectionDuringPendingPreferenceAndOrderNextGesture()
    {
        TelemetryPressRouter router = new();
        TaskCompletionSource<bool> preference = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> events = [];
        Task<bool> Telemetry() => throw new InvalidOperationException("Telemetry is unavailable.");
        Func<bool, Task<bool>> Binding(string name) => pressed =>
        {
            events.Add($"{name}:{pressed}");
            return Task.FromResult(true);
        };
        TelemetryPressSelection first = TelemetryPressRouter.Select(null, "old-default", null);
        Task<bool> firstDown = router.PressAsync(first, () => preference.Task, () => false,
            Telemetry, Binding(first.Function!));
        TelemetryPressSelection changedRule = TelemetryPressRouter.Select(
            new TelemetryRulePressAction("function", "new-rule"), "new-default", "new-direct");
        (await router.PressAsync(changedRule, () => Task.FromResult(true), () => true,
            Telemetry, Binding(changedRule.Function!))).Should().BeTrue();
        Task<bool> firstUp = router.ReleaseAsync();
        Task<bool> nextDown = router.PressAsync(changedRule, () => Task.FromResult(true), () => true,
            Telemetry, Binding(changedRule.Function!));
        Task<bool> nextUp = router.ReleaseAsync();

        events.Should().BeEmpty();
        preference.SetResult(true);
        await Task.WhenAll(firstDown, firstUp, nextDown, nextUp).WaitAsync(TimeSpan.FromSeconds(5));

        events.Should().Equal("old-default:True", "old-default:False", "new-rule:True", "new-rule:False");
    }

    [Fact]
    public async Task ReleaseWaitsForBindingDownAndDuplicatePressCannotReplaceItsRelease()
    {
        TelemetryPressRouter router = new();
        TaskCompletionSource<bool> down = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> events = [];
        Task<bool> Binding(bool pressed)
        {
            events.Add(pressed ? "first down" : "first up");
            return pressed ? down.Task : Task.FromResult(true);
        }
        TelemetryPressSelection first = TelemetryPressRouter.Select(
            new TelemetryRulePressAction("function", "first"), null, null);
        TelemetryPressSelection duplicate = TelemetryPressRouter.Select(
            new TelemetryRulePressAction("telemetry", "wave"), null, null);

        Task<bool> press = router.PressAsync(first, () => Task.FromResult(true), () => true,
            () => throw new InvalidOperationException(), Binding);
        await router.PressAsync(duplicate, () => Task.FromResult(true), () => true,
            () => throw new InvalidOperationException(), _ => throw new InvalidOperationException());
        Task<bool> release = router.ReleaseAsync();
        events.Should().Equal("first down");
        release.IsCompleted.Should().BeFalse();
        down.SetResult(true);
        await Task.WhenAll(press, release).WaitAsync(TimeSpan.FromSeconds(5));
        events.Should().Equal("first down", "first up");
    }

    [Fact]
    public async Task FailedPreferenceLookupDoesNotLeaveReleaseOrNextPressBlocked()
    {
        TelemetryPressRouter router = new();
        TaskCompletionSource<bool> preference = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> press = router.PressAsync(new TelemetryPressSelection("first", null, false),
            () => preference.Task, () => true, () => Task.FromResult(true), _ => Task.FromResult(true));
        Task<bool> release = router.ReleaseAsync();
        preference.SetException(new InvalidOperationException("preference unavailable"));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await press);
        (await release.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
        (await Press(router, false, () => false, () => Task.FromResult(true), _ => Task.FromResult(true)))
            .Should().BeTrue();
        await router.ReleaseAsync();
    }

    private static Task<bool> Press(TelemetryPressRouter router, bool preferTelemetry, Func<bool?> availability,
        Func<Task<bool>> telemetry, Func<bool, Task<bool>> binding) =>
        router.PressAsync(new TelemetryPressSelection("function", null, false),
            () => Task.FromResult(preferTelemetry), availability, telemetry, binding);

    private static Task<bool> DirectPress(TelemetryPressRouter router, Func<Task<bool>> telemetry,
        Func<bool, Task<bool>> binding) =>
        router.PressAsync(new TelemetryPressSelection(null, "direct", false),
            () => throw new InvalidOperationException(), () => true, telemetry, binding);
}
