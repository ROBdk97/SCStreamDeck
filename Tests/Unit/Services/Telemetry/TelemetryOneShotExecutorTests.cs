using FluentAssertions;
using ROBdk97.ScLocalTelemetry.Actions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryOneShotExecutorTests
{
    [Fact]
    public async Task SendsOnlyOnPressAndSuppressesAnotherPressWhilePending()
    {
        TelemetryOneShotExecutor executor = new();
        TaskCompletionSource<ActionResult> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string?> requests = [];
        Task<ActionResult> Send(string? action, CancellationToken _)
        {
            requests.Add(action);
            return response.Task;
        }

        Task<bool> first = executor.ExecuteAsync(true, "emote_wave", Send, default);
        await executor.ExecuteAsync(true, "emote_wave", Send, default);
        await executor.ExecuteAsync(false, "emote_wave", Send, default);
        requests.Should().Equal("emote_wave");

        response.SetResult(new ActionResult(ActionStatus.Ok, ""));
        (await first).Should().BeTrue();
        await executor.ExecuteAsync(false, "emote_wave", Send, default);
        requests.Should().Equal("emote_wave");
    }

    [Fact]
    public async Task FailedRequestIsNotRetriedAndAllowsTheNextDeliberatePress()
    {
        TelemetryOneShotExecutor executor = new();
        List<string?> requests = [];
        Task<ActionResult> Send(string? action, CancellationToken _)
        {
            requests.Add(action);
            return Task.FromResult(new ActionResult(ActionStatus.Filtered, ""));
        }

        (await executor.ExecuteAsync(true, "emote_wave", Send, default)).Should().BeFalse();
        requests.Should().Equal("emote_wave");
        (await executor.ExecuteAsync(true, "emote_salute", Send, default)).Should().BeFalse();
        requests.Should().Equal("emote_wave", "emote_salute");
    }

    [Fact]
    public async Task CancellationReleasesTheGateWithoutRetryingTheCanceledRequest()
    {
        TelemetryOneShotExecutor executor = new();
        int calls = 0;
        using CancellationTokenSource stop = new();
        stop.Cancel();
        Task<ActionResult> Send(string? _, CancellationToken token)
        {
            calls++;
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new ActionResult(ActionStatus.Ok, ""));
        }

        Func<Task> canceled = () => executor.ExecuteAsync(true, "emote_wave", Send, stop.Token);
        await canceled.Should().ThrowAsync<OperationCanceledException>();
        calls.Should().Be(1);
        (await executor.ExecuteAsync(true, "emote_wave", Send, default)).Should().BeTrue();
        calls.Should().Be(2);
    }
}
