using FluentAssertions;
using ROBdk97.ScLocalTelemetry.Actions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryActionDispatcherTests
{
    private static readonly ActionResult s_ok = new(ActionStatus.Ok, "ok");
    private static readonly ActionResult s_limited = new(ActionStatus.RateLimited, "slow down");
    private static readonly CancellationToken s_none = CancellationToken.None;

    [Fact]
    public async Task DuplicateRequestsShareInFlightAndRecentResultsButOtherActionsAreIndependent()
    {
        TestClock clock = new();
        TelemetryActionDispatcher dispatcher = new(clock);
        TaskCompletionSource<ActionResult> response = NewResponse();
        int sends = 0;
        Task<ActionResult> Send(CancellationToken _) { sends++; return response.Task; }

        Task<ActionResult> first = dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        clock.Advance(TimeSpan.FromMilliseconds(250));
        Task<ActionResult> joined = dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        (await dispatcher.ExecuteAsync("b", _ => Task.FromResult(s_ok), s_none, s_none)).Should().BeSameAs(s_ok);
        sends.Should().Be(1);
        response.SetResult(s_ok);
        (await first).Should().BeSameAs(s_ok);
        (await joined).Should().BeSameAs(s_ok);

        Task<ActionResult> second = dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        (await second).Should().BeSameAs(s_ok);
        sends.Should().Be(2);
        clock.Advance(TimeSpan.FromMilliseconds(199));
        (await dispatcher.ExecuteAsync("a", Send, s_none, s_none)).Should().BeSameAs(s_ok);
        sends.Should().Be(2);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        sends.Should().Be(3);
    }

    [Fact]
    public async Task CallerCancellationDoesNotCancelSharedSend()
    {
        TelemetryActionDispatcher dispatcher = new();
        TaskCompletionSource<ActionResult> response = NewResponse();
        using CancellationTokenSource caller = new();
        CancellationToken sendToken = default;
        int sends = 0;
        Task<ActionResult> Send(CancellationToken token) { sends++; sendToken = token; return response.Task; }

        Task<ActionResult> first = dispatcher.ExecuteAsync("a", Send, caller.Token, s_none);
        Task<ActionResult> joined = dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        caller.Cancel();

        await FluentActions.Awaiting(() => first).Should().ThrowAsync<OperationCanceledException>();
        sendToken.IsCancellationRequested.Should().BeFalse();
        response.SetResult(s_ok);
        (await joined).Should().BeSameAs(s_ok);
        sends.Should().Be(1);
    }

    [Fact]
    public async Task ConcurrentCallersStartOnlyOneSend()
    {
        TelemetryActionDispatcher dispatcher = new(new TestClock());
        TaskCompletionSource<ActionResult> response = NewResponse();
        using ManualResetEventSlim start = new(false);
        int sends = 0;
        Task<ActionResult>[] callers = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            start.Wait();
            return await dispatcher.ExecuteAsync("a", _ =>
            {
                Interlocked.Increment(ref sends);
                return response.Task;
            }, s_none, s_none);
        })).ToArray();

        start.Set();
        response.SetResult(s_ok);
        ActionResult[] results = await Task.WhenAll(callers);

        sends.Should().Be(1);
        results.Should().OnlyContain(result => ReferenceEquals(result, s_ok));
    }

    [Fact]
    public async Task ExceptionsAreSharedAndNotRetriedWithinTheWindow()
    {
        TestClock clock = new();
        TelemetryActionDispatcher dispatcher = new(clock);
        TaskCompletionSource<ActionResult> response = NewResponse();
        int sends = 0;
        Task<ActionResult> Send(CancellationToken _) { sends++; return response.Task; }
        Task<ActionResult> first = dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        Task<ActionResult> joined = dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        InvalidOperationException failure = new("failure");
        response.SetException(failure);

        (await FluentActions.Awaiting(() => first).Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
        (await FluentActions.Awaiting(() => joined).Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
        Task<ActionResult> recent = dispatcher.ExecuteAsync("a", Send, s_none, s_none);
        (await FluentActions.Awaiting(() => recent).Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
        sends.Should().Be(1);
        clock.Advance(TimeSpan.FromMilliseconds(200));
        await dispatcher.ExecuteAsync("a", _ => { sends++; return Task.FromResult(s_ok); }, s_none, s_none);
        sends.Should().Be(2);
    }

    [Fact]
    public async Task RateLimitWidensOnlyThatActionsWindowUntilASuccessfulRequest()
    {
        TestClock clock = new();
        TelemetryActionDispatcher dispatcher = new(clock);
        int sends = 0;
        Task<ActionResult> Limited(CancellationToken _) { sends++; return Task.FromResult(s_limited); }
        Task<ActionResult> Success(CancellationToken _) { sends++; return Task.FromResult(s_ok); }

        await dispatcher.ExecuteAsync("a", Limited, s_none, s_none);
        await dispatcher.ExecuteAsync("b", Success, s_none, s_none);
        clock.Advance(TimeSpan.FromMilliseconds(200));
        (await dispatcher.ExecuteAsync("a", Success, s_none, s_none)).Should().BeSameAs(s_limited);
        await dispatcher.ExecuteAsync("b", Success, s_none, s_none);
        sends.Should().Be(3);
        clock.Advance(TimeSpan.FromMilliseconds(1799));
        (await dispatcher.ExecuteAsync("a", Success, s_none, s_none)).Should().BeSameAs(s_limited);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        ActionResult failed = new(ActionStatus.Failed, "failed");
        (await dispatcher.ExecuteAsync("a", _ => { sends++; return Task.FromResult(failed); }, s_none, s_none))
            .Should().BeSameAs(failed);
        clock.Advance(TimeSpan.FromMilliseconds(200));
        (await dispatcher.ExecuteAsync("a", Success, s_none, s_none)).Should().BeSameAs(failed);
        clock.Advance(TimeSpan.FromMilliseconds(1800));
        (await dispatcher.ExecuteAsync("a", Success, s_none, s_none)).Should().BeSameAs(s_ok);
        clock.Advance(TimeSpan.FromMilliseconds(200));
        await dispatcher.ExecuteAsync("a", Success, s_none, s_none);
        sends.Should().Be(6);
    }

    [Fact]
    public async Task ResetIsolatesOldInFlightResultsAndRateLimitWindows()
    {
        TestClock clock = new();
        TelemetryActionDispatcher dispatcher = new(clock);
        TaskCompletionSource<ActionResult> oldResponse = NewResponse();
        TaskCompletionSource<ActionResult> newResponse = NewResponse();
        int sends = 0;
        Task<ActionResult> old = dispatcher.ExecuteAsync("a", _ => oldResponse.Task, s_none, s_none);
        dispatcher.Reset();
        Task<ActionResult> current = dispatcher.ExecuteAsync("a", _ => { sends++; return newResponse.Task; }, s_none, s_none);
        oldResponse.SetResult(s_limited);
        (await old).Should().BeSameAs(s_limited);
        newResponse.SetResult(s_ok);
        (await current).Should().BeSameAs(s_ok);
        clock.Advance(TimeSpan.FromMilliseconds(200));
        await dispatcher.ExecuteAsync("a", _ => { sends++; return Task.FromResult(s_ok); }, s_none, s_none);
        sends.Should().Be(2);

        dispatcher.Reset();
        await dispatcher.ExecuteAsync("a", _ => { sends++; return Task.FromResult(s_ok); }, s_none, s_none);
        sends.Should().Be(3);
    }

    [Fact]
    public async Task SessionCancellationCancelsSharedSendEvenAfterReset()
    {
        TelemetryActionDispatcher dispatcher = new();
        using CancellationTokenSource session = new();
        TaskCompletionSource<ActionResult> response = NewResponse();
        CancellationToken sendToken = default;
        Task<ActionResult> first = dispatcher.ExecuteAsync("a", token => { sendToken = token; return response.Task; }, s_none, session.Token);
        Task<ActionResult> joined = dispatcher.ExecuteAsync("a", _ => response.Task, s_none, session.Token);
        dispatcher.Reset();
        session.Cancel();

        await FluentActions.Awaiting(() => first).Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => joined).Should().ThrowAsync<OperationCanceledException>();
        sendToken.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task TimeoutBoundsAnUncooperativeSend()
    {
        TestClock clock = new();
        TelemetryActionDispatcher dispatcher = new(clock);
        TaskCompletionSource<ActionResult> response = NewResponse();
        CancellationToken sendToken = default;
        Task<ActionResult> pending = dispatcher.ExecuteAsync("a", token => { sendToken = token; return response.Task; }, s_none, s_none);

        clock.Advance(TimeSpan.FromSeconds(5));

        await FluentActions.Awaiting(() => pending).Should().ThrowAsync<OperationCanceledException>();
        sendToken.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task AlreadyCancelledCallerDoesNotStartASend()
    {
        TelemetryActionDispatcher dispatcher = new();
        using CancellationTokenSource caller = new();
        caller.Cancel();
        int sends = 0;
        Task<ActionResult> result = dispatcher.ExecuteAsync("a", _ => { sends++; return Task.FromResult(s_ok); }, caller.Token, s_none);

        await FluentActions.Awaiting(() => result).Should().ThrowAsync<OperationCanceledException>();
        sends.Should().Be(0);
    }

    private static TaskCompletionSource<ActionResult> NewResponse() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class TestClock : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<TestTimer> _timers = [];
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() { lock (_gate) { return _ticks; } }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            TestTimer timer = new(this, callback, state);
            lock (_gate)
            {
                _timers.Add(timer);
                timer.Change(dueTime, period);
            }
            return timer;
        }

        public void Advance(TimeSpan amount)
        {
            List<TestTimer> due;
            lock (_gate)
            {
                _ticks += amount.Ticks;
                due = _timers.Where(timer => timer.Due <= _ticks).ToList();
                foreach (TestTimer timer in due)
                {
                    timer.Due = long.MaxValue;
                }
            }
            foreach (TestTimer timer in due)
            {
                timer.Fire();
            }
        }

        private sealed class TestTimer(TestClock clock, TimerCallback callback, object? state) : ITimer
        {
            public long Due { get; set; } = long.MaxValue;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (clock._gate)
                {
                    Due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : clock._ticks + dueTime.Ticks;
                    return true;
                }
            }

            public void Fire() => callback(state);

            public void Dispose()
            {
                lock (clock._gate)
                {
                    Due = long.MaxValue;
                    clock._timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
