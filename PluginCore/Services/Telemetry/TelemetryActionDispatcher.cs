using ROBdk97.ScLocalTelemetry.Actions;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryActionDispatcher
{
    private static readonly TimeSpan s_defaultWindow = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_rateLimitedWindow = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Request> _requests = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;

    public TelemetryActionDispatcher(TimeProvider? timeProvider = null) =>
        _timeProvider = timeProvider ?? TimeProvider.System;

    public Task<ActionResult> ExecuteAsync(
        string action,
        Func<CancellationToken, Task<ActionResult>> send,
        CancellationToken callerToken,
        CancellationToken sessionToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(send);

        if (callerToken.IsCancellationRequested)
        {
            return Task.FromCanceled<ActionResult>(callerToken);
        }

        Request request;
        bool start = false;
        lock (_gate)
        {
            long now = _timeProvider.GetTimestamp();
            if (!_requests.TryGetValue(action, out Request? existing) ||
                (existing.Completion.Task.IsCompleted &&
                 _timeProvider.GetElapsedTime(existing.Started, now) >= existing.Window))
            {
                TimeSpan window = existing?.Window ?? s_defaultWindow;
                request = new Request(now, window);
                _requests[action] = request;
                start = true;
            }
            else
            {
                request = existing;
            }
        }

        if (start)
        {
            _ = SendAsync(action, request, send, sessionToken);
        }

        return request.Completion.Task.WaitAsync(callerToken);
    }

    public void Reset()
    {
        lock (_gate)
        {
            _requests.Clear();
        }
    }

    private async Task SendAsync(
        string action,
        Request request,
        Func<CancellationToken, Task<ActionResult>> send,
        CancellationToken sessionToken)
    {
        try
        {
            using CancellationTokenSource timeout = new(s_timeout, _timeProvider);
            using CancellationTokenSource cancellation =
                CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, sessionToken);
            cancellation.Token.ThrowIfCancellationRequested();
            ActionResult result = await send(cancellation.Token).WaitAsync(cancellation.Token).ConfigureAwait(false);
            lock (_gate)
            {
                if (_requests.TryGetValue(action, out Request? current) && ReferenceEquals(current, request))
                {
                    if (result.Status == ActionStatus.RateLimited)
                    {
                        request.Window = s_rateLimitedWindow;
                    }
                    else if (result.IsSuccess)
                    {
                        request.Window = s_defaultWindow;
                    }
                }

                request.Completion.TrySetResult(result);
            }
        }
        catch (OperationCanceledException exception)
        {
            request.Completion.TrySetCanceled(exception.CancellationToken);
        }
        catch (Exception exception)
        {
            request.Completion.TrySetException(exception);
        }
    }

    private sealed class Request(long started, TimeSpan window)
    {
        public long Started { get; } = started;
        public TimeSpan Window { get; set; } = window;
        public TaskCompletionSource<ActionResult> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
