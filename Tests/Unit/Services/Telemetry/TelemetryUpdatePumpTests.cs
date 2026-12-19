using System.Runtime.CompilerServices;
using System.Threading.Channels;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryUpdatePumpTests
{
    [Fact]
    public async Task WatchNotificationsAndExplicitRequestsRefreshTheDisplay()
    {
        Channel<int> changes = Channel.CreateUnbounded<int>();
        Channel<int> renders = Channel.CreateUnbounded<int>();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        int current = 0;

        async IAsyncEnumerable<int> Watch([EnumeratorCancellation] CancellationToken token)
        {
            yield return 0;
            await foreach (int value in changes.Reader.ReadAllAsync(token))
            {
                Volatile.Write(ref current, value);
                yield return value;
            }
        }

        using TelemetryUpdatePump<int> pump = new(Watch, _ =>
            renders.Writer.WriteAsync(Volatile.Read(ref current)).AsTask());
        (await renders.Reader.ReadAsync(timeout.Token)).Should().Be(0);
        await changes.Writer.WriteAsync(1, timeout.Token);
        (await renders.Reader.ReadAsync(timeout.Token)).Should().Be(1);
        pump.RequestUpdate();
        (await renders.Reader.ReadAsync(timeout.Token)).Should().Be(1);
    }

    [Fact]
    public async Task ChangeDuringRenderIsRenderedAfterTheCurrentUpdate()
    {
        Channel<int> changes = Channel.CreateUnbounded<int>();
        Channel<int> renders = Channel.CreateUnbounded<int>();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource observed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        int current = 0;
        int calls = 0;

        async IAsyncEnumerable<int> Watch([EnumeratorCancellation] CancellationToken token)
        {
            yield return 0;
            await foreach (int value in changes.Reader.ReadAllAsync(token))
            {
                Volatile.Write(ref current, value);
                yield return value;
                observed.TrySetResult();
            }
        }

        async Task Render(CancellationToken token)
        {
            int value = Volatile.Read(ref current);
            await renders.Writer.WriteAsync(value, token);
            if (Interlocked.Increment(ref calls) == 1)
            {
                await release.Task.WaitAsync(token);
            }
        }

        using TelemetryUpdatePump<int> pump = new(Watch, Render);
        (await renders.Reader.ReadAsync(timeout.Token)).Should().Be(0);
        await changes.Writer.WriteAsync(1, timeout.Token);
        await observed.Task.WaitAsync(timeout.Token);
        release.SetResult();
        (await renders.Reader.ReadAsync(timeout.Token)).Should().Be(1);
    }

    [Fact]
    public async Task DisposalCancelsTheWatcherAndInFlightRender()
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource watcherStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource renderStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));

        async IAsyncEnumerable<int> Watch([EnumeratorCancellation] CancellationToken token)
        {
            try
            {
                yield return 0;
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                watcherStopped.TrySetResult();
            }
        }

        async Task Render(CancellationToken token)
        {
            try
            {
                started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                renderStopped.TrySetResult();
            }
        }

        TelemetryUpdatePump<int> pump = new(Watch, Render);
        await started.Task.WaitAsync(timeout.Token);
        pump.Dispose();
        pump.Dispose();
        await Task.WhenAll(watcherStopped.Task, renderStopped.Task).WaitAsync(timeout.Token);
        pump.RequestUpdate();
    }

    [Fact]
    public async Task FailedRenderIsRetriedWithoutAnotherTelemetryChange()
    {
        TaskCompletionSource rendered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        int attempts = 0;

        async IAsyncEnumerable<int> Watch([EnumeratorCancellation] CancellationToken token)
        {
            yield return 0;
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }

        Task Render(CancellationToken token)
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                throw new InvalidOperationException("Temporary failure");
            }

            rendered.TrySetResult();
            return Task.CompletedTask;
        }

        using TelemetryUpdatePump<int> pump = new(Watch, Render);
        await rendered.Task.WaitAsync(timeout.Token);
        attempts.Should().Be(2);
    }
}
