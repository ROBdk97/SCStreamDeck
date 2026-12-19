using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryToggleWatcherTests
{
    [Fact]
    public async Task SelectionChangesCancelPreviousWatcherAndUnknownValuesDoNotChangeState()
    {
        Channel<bool?> first = Channel.CreateUnbounded<bool?>();
        Channel<bool?> second = Channel.CreateUnbounded<bool?>();
        Channel<bool> applied = Channel.CreateUnbounded<bool>();
        ConcurrentDictionary<string, TaskCompletionSource> started = new();
        ConcurrentDictionary<string, TaskCompletionSource> stopped = new();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));

        async IAsyncEnumerable<bool?> Watch(
            string selection, [EnumeratorCancellation] CancellationToken token)
        {
            started.GetOrAdd(selection, _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
            try
            {
                ChannelReader<bool?> source = selection == "first" ? first.Reader : second.Reader;
                await foreach (bool? value in source.ReadAllAsync(token))
                {
                    yield return value;
                }
            }
            finally
            {
                stopped.GetOrAdd(selection, _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
            }
        }

        using TelemetryToggleWatcher watcher = new(Watch, (value, _) => applied.Writer.WriteAsync(value).AsTask());
        watcher.SetSelection("first");
        await started.GetOrAdd("first", _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(timeout.Token);
        await first.Writer.WriteAsync(null, timeout.Token);
        await first.Writer.WriteAsync(true, timeout.Token);
        (await applied.Reader.ReadAsync(timeout.Token)).Should().BeTrue();

        watcher.SetSelection("second");
        await stopped.GetOrAdd("first", _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(timeout.Token);
        await started.GetOrAdd("second", _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(timeout.Token);
        await second.Writer.WriteAsync(false, timeout.Token);
        (await applied.Reader.ReadAsync(timeout.Token)).Should().BeFalse();
        applied.Reader.TryRead(out _).Should().BeFalse();

        watcher.SetSelection(null);
        await stopped.GetOrAdd("second", _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(timeout.Token);
        await second.Writer.WriteAsync(true, timeout.Token);
        applied.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public async Task DisposalCancelsActiveWatcher()
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));

        async IAsyncEnumerable<bool?> Watch(
            string _, [EnumeratorCancellation] CancellationToken token)
        {
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                yield return true;
            }
            finally
            {
                stopped.TrySetResult();
            }
        }

        TelemetryToggleWatcher watcher = new(Watch, (_, _) => Task.CompletedTask);
        watcher.SetSelection("lights");
        await started.Task.WaitAsync(timeout.Token);
        watcher.Dispose();
        await stopped.Task.WaitAsync(timeout.Token);
        watcher.SetSelection("other");
    }

    [Fact]
    public async Task ChangingSelectionCancelsAnInFlightUpdateBeforeApplyingTheNewState()
    {
        TaskCompletionSource applyingOldState = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> newState = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));

        async IAsyncEnumerable<bool?> Watch(
            string selection, [EnumeratorCancellation] CancellationToken token)
        {
            yield return selection == "first";
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }

        async Task Apply(bool state, CancellationToken token)
        {
            if (state)
            {
                applyingOldState.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            else
            {
                newState.TrySetResult(state);
            }
        }

        using TelemetryToggleWatcher watcher = new(Watch, Apply);
        watcher.SetSelection("first");
        await applyingOldState.Task.WaitAsync(timeout.Token);
        watcher.SetSelection("second");

        (await newState.Task.WaitAsync(timeout.Token)).Should().BeFalse();
    }
}
