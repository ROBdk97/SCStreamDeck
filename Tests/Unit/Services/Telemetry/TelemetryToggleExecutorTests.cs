using System.Runtime.CompilerServices;
using System.Threading.Channels;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryToggleExecutorTests
{
    [Fact]
    public async Task RapidPressIsRejectedUntilTelemetryConfirmsTheFirstRequest()
    {
        TelemetryToggleExecutor executor = new(TimeSpan.FromSeconds(2));
        StateFeed feed = new(false);
        List<bool> requests = [];
        Task<bool> Send(bool target, CancellationToken token)
        {
            requests.Add(target);
            return Task.FromResult(true);
        }

        Task<bool> first = executor.ExecuteAsync(feed.Watch, Send, CancellationToken.None);
        (await executor.ExecuteAsync(feed.Watch, Send, CancellationToken.None)).Should().BeFalse();
        requests.Should().Equal(true);

        feed.Publish(true);
        (await first).Should().BeTrue();
        Task<bool> second = executor.ExecuteAsync(feed.Watch, Send, CancellationToken.None);
        requests.Should().Equal(true, false);
        feed.Publish(false);
        (await second).Should().BeTrue();
    }

    [Fact]
    public async Task StateChangeDuringSendIsNotMissed()
    {
        TelemetryToggleExecutor executor = new(TimeSpan.FromSeconds(2));
        StateFeed feed = new(false);
        TaskCompletionSource<bool> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> execution = executor.ExecuteAsync(feed.Watch, (_, _) => response.Task, CancellationToken.None);

        feed.Publish(true);
        response.SetResult(true);

        (await execution).Should().BeTrue();
    }

    [Fact]
    public async Task UnconfirmedRequestsTimeOutAndDoNotPreventLaterAttempts()
    {
        TelemetryToggleExecutor executor = new(TimeSpan.FromMilliseconds(40));
        StateFeed feed = new(false);
        int requests = 0;
        Task<bool> Send(bool target, CancellationToken token)
        {
            requests++;
            return Task.FromResult(true);
        }

        (await executor.ExecuteAsync(feed.Watch, Send, CancellationToken.None)).Should().BeFalse();
        (await executor.ExecuteAsync(feed.Watch, Send, CancellationToken.None)).Should().BeFalse();
        requests.Should().Be(2);
    }

    [Fact]
    public async Task UnknownStateDoesNotSendARequest()
    {
        TelemetryToggleExecutor executor = new();
        StateFeed feed = new(null);
        bool sent = false;

        bool result = await executor.ExecuteAsync(feed.Watch, (target, token) =>
        {
            sent = true;
            return Task.FromResult(true);
        }, CancellationToken.None);

        result.Should().BeFalse();
        sent.Should().BeFalse();
    }

    [Fact]
    public async Task FailedAndCancelledRequestsReleaseTheExecutor()
    {
        TelemetryToggleExecutor executor = new(TimeSpan.FromSeconds(2));
        StateFeed feed = new(false);
        (await executor.ExecuteAsync(feed.Watch, (target, token) => Task.FromResult(false), CancellationToken.None))
            .Should().BeFalse();

        using CancellationTokenSource cancellation = new();
        Task<bool> waiting = executor.ExecuteAsync(feed.Watch, (target, token) => Task.FromResult(true), cancellation.Token);
        cancellation.Cancel();
        (await waiting).Should().BeFalse();

        Task<bool> next = executor.ExecuteAsync(feed.Watch, (target, token) => Task.FromResult(true), CancellationToken.None);
        feed.Publish(true);
        (await next).Should().BeTrue();
    }

    private sealed class StateFeed(bool? initial)
    {
        private readonly Channel<bool?> _changes = Channel.CreateUnbounded<bool?>();
        private bool? _current = initial;

        public void Publish(bool? state)
        {
            _current = state;
            _changes.Writer.TryWrite(state);
        }

        public async IAsyncEnumerable<bool?> Watch([EnumeratorCancellation] CancellationToken token)
        {
            yield return _current;
            await foreach (bool? state in _changes.Reader.ReadAllAsync(token))
            {
                yield return state;
            }
        }
    }
}
